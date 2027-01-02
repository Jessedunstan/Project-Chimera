using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structures;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Core.WorldGen.MacroGeometry;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The simulation worker thread: the 60 Hz tick loop that steps all Core engines and publishes the render snapshot.
/// </summary>
public partial class MainWorld
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<(int X, int Y, int Z, ushort MatId, bool IsCarve)> _pendingMultiplayerVoxelBroadcasts = new();
    private readonly List<DfCaveInEvent> _workerActiveCaveInsScratch = new(32);

    private void QueueMultiplayerVoxelEditBroadcast(int x, int y, int z, ushort matId, bool isCarve)
    {
        if (_multiplayerInitialized && _enetPeer != null)
        {
            _pendingMultiplayerVoxelBroadcasts.Enqueue((x, y, z, matId, isCarve));
        }
    }

    private void FlushMultiplayerVoxelBroadcasts()
    {
        while (_pendingMultiplayerVoxelBroadcasts.TryDequeue(out var edit))
        {
            BroadcastLocalVoxelEdit(edit.X, edit.Y, edit.Z, edit.MatId, edit.IsCarve);
        }
    }

    /// <summary>Simulation worker: the work after a streamed chunk is in the world (fog of war, streamer mark, surface flora, remesh).</summary>
    private void FinishStreamedChunkLoad(ChunkCoord loadCoord)
    {
        if (loadCoord.Y >= -1)
        {
            _fogOfWar.SeedSurfaceVisibilityForChunk(loadCoord, _stratigraphy);
        }
        else
        {
            _fogOfWar.SeedCavernVisibilityForChunk(loadCoord, _voxelWorld);
        }
        _streamer.MarkChunkLoaded(loadCoord);

        // If chunk is at surface elevation level, attempt procedural structure and flora generation.
        // The stamp scope marks the chunks that the stamp creates before their terrain (VoxelChunk.IsAwaitingTerrain).
        int columnX = (loadCoord.X * VoxelChunk.SizeX) + 8;
        int columnZ = (loadCoord.Z * VoxelChunk.SizeZ) + 8;
        int surfY = _stratigraphy.GetSurfaceElevation(columnX, columnZ);
        if (loadCoord.Y == (surfY >> 4))
        {
            using var stamp = _voxelWorld.BeginStructureStamp();
            ProceduralStructurePlacer.TryGenerateStructureAt(_voxelWorld, _stratigraphy, _config.Seed, loadCoord.X, loadCoord.Z);

            // Legacy 1m cubic surface tree stamping is disabled here because smooth Chlorophyll surface trees
            // are rendered by MicroVoxelForestPresenter (NaturalForestPlacementEngine + ProceduralTreeGenomeEngine).
            // Keep GiantRedwoodCanopyGrove macro-landmark trees (ErdtreeMegaTreeGenerator) intact.
            var biome = ContinuousBiomeBlender.GetBiomeAt(_config.Seed, columnX, columnZ);
            if (biome == BiomeId.GiantRedwoodCanopyGrove && !IsNearMerchantStore(columnX, columnZ))
            {
                ProceduralTreeGrowthEngine.TryGenerateBiomeVegetationAt(_voxelWorld, _config.Seed, columnX, surfY, columnZ, biome);
            }
            _microVoxelForestPresenter?.QueueChunkPopulate(loadCoord.X, loadCoord.Z);
        }

        RequestRemesh(RemeshWriter.ChunkStreaming);
    }

    private void StartSimulationWorker()
    {
        _simCts = new CancellationTokenSource();
        var token = _simCts.Token;

        _simTask = Task.Run(async () =>
        {
            ulong microTick = 0;
            ulong simTick = 0;
            var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16.666));
            var activeCaveIns = _workerActiveCaveInsScratch;
            activeCaveIns.Clear();
            int generationThreads = _streamingSettings.GenerationThreads;
            using var generationPool = generationThreads > 1
                ? new ChunkGenerationPool(_voxelWorld, generationThreads, capacity: generationThreads * 8,
                    chunk => VoxelWorld.PopulateChunkTerrain(chunk, _stratigraphy, _cavernGen, _macroGeometryGen, _fluvialDrainageGraph, -256, -256))
                : null;
            var caveInEvents = new DfCaveInEvent[32];

            while (!token.IsCancellationRequested && await timer.WaitForNextTickAsync(token))
            {
                try
                {
                _simWorkerThreadId = System.Environment.CurrentManagedThreadId;

                if (_isPaused)
                {
                    ServiceHeroInventoryOnWorker(); // backpack actions need no simulation time; nothing else steps while paused
                    continue;
                }

                if (IsRadialHollowEarthActive)
                {
                    microTick++;
                    _currentSimMicroTick = (uint)microTick;
                    long radialTickStart = BeginWorkerTick();
                    ServiceHeroInventoryOnWorker();
                    StepRadialHollowEarth(microTick);
                    StepPhysicalSpellsOnWorker();
                    EndWorkerTick(radialTickStart);
                    continue;
                }

                if (_teleportPrewarm.TryTake(out long prewarmRequest))
                {
                    ServiceTeleportPrewarmOnWorker(prewarmRequest);
                }

                microTick++;
                _currentSimMicroTick = (uint)microTick;
                float daylight01 = CavernAtmosphereBlender.EvaluateDayNight(microTick).Daylight01;
                var foodWeb = _ecosystemSim?.FoodWeb;
                activeCaveIns.Clear();
                _workerSeveredLimbsScratch.Clear();
                long tickStart = BeginWorkerTick(); // worker profiler (--log-frame-sections)
                long wt = tickStart;

                // 0. Thread-Safe Infinite Chunk Streaming on Simulation Worker Thread (60Hz burst after teleport, 30Hz steady-state)
                bool streamingBurst = _postTeleportBurstTicks > 0;
                if (streamingBurst) _postTeleportBurstTicks--;
                if (_streamer != null && (streamingBurst || microTick % 2 == 0))
                {
                    int heroCellX = (int)MathF.Floor(_heroKinematicBody.Position.X);
                    int heroCellZ = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                    int heroSurfY = _stratigraphy.GetSurfaceElevation(heroCellX, heroCellZ);
                    int heroSurfChunkY = (int)MathF.Floor(heroSurfY / 16.0f);
                    bool isHeroUnderground = _heroKinematicBody.Position.Y < (heroSurfY - 6.0f);

                    int minBandY;
                    int maxBandY;
                    if (isHeroUnderground)
                    {
                        int playerChunkY = (int)MathF.Floor(_heroKinematicBody.Position.Y / 16.0f);
                        minBandY = Math.Max(-6, playerChunkY - 4);
                        maxBandY = Math.Min((int)MathF.Floor((heroSurfY - 4.0f) / 16.0f) - 1, playerChunkY + 4);
                        if (maxBandY < minBandY) maxBandY = minBandY;
                    }
                    else
                    {
                        // Above ground / high-altitude flight: hug the horizontal SurfaceSpreadRadiusChunks surface band
                        // and retire deep underground cy layers below sea-level valleys.
                        int seaLevelChunkY = (int)MathF.Floor(_config.WaterSeaLevelY / 16.0f);
                        minBandY = Math.Max(-6, Math.Min(seaLevelChunkY, heroSurfChunkY) - _config.SurfaceBandBelowChunks - 2);
                        maxBandY = Math.Min(24, Math.Max(heroSurfChunkY, _streamingCenterChunkY) + _config.SurfaceBandAboveChunks + 2);
                    }

                    var previousCenter = _streamer.CurrentCenter;
                    _streamer.UpdateCenter(_streamingCenterChunkX, _streamingCenterChunkY, _streamingCenterChunkZ, minChunkY: minBandY, maxChunkY: maxBandY);
                    if (_voxelWorld.DeferredDirtyCount > 0 && !_streamer.CurrentCenter.Equals(previousCenter)) RequestRemesh(RemeshWriter.StreamingCenterMove); // a moved center can free deferred chunks

                    int unloadsThisTick = 0;
                    int maxUnloads = (streamingBurst || _streamer.PendingUnloadCount > 64) ? Math.Max(_streamingSettings.ChunkUnloadsPerTick, 64) : _streamingSettings.ChunkUnloadsPerTick;
                    while (unloadsThisTick < maxUnloads && _streamer.TryGetNextChunkToUnload(out var unloadCoord))
                    {
                        _voxelWorld.UnloadChunk(unloadCoord);
                        _fogOfWar.UnloadChunkMask(unloadCoord);
                        _streamer.MarkChunkUnloaded(unloadCoord);
                        _chunkQuadCounts.Remove(unloadCoord);
                        _chunkTriCounts.Remove(unloadCoord);
                        _retiredChunkMeshes.Enqueue(unloadCoord);
                        unloadsThisTick++;
                    }

                    int loadsThisTick = 0;
                    int maxLoads = streamingBurst ? Math.Max(_streamingSettings.ChunkLoadsPerTick, 48) : _streamingSettings.ChunkLoadsPerTick;
                    if (generationPool == null)
                    {
                        while (loadsThisTick < maxLoads && _streamer.TryGetNextChunkToLoad(out var loadCoord))
                        {
                            _voxelWorld.GenerateSingleChunk(_stratigraphy, _cavernGen, loadCoord, _macroGeometryGen, _fluvialDrainageGraph, -256, -256);
                            FinishStreamedChunkLoad(loadCoord);
                            loadsThisTick++;
                        }
                    }
                    else
                    {
                        // Generation threads fill chunks ahead; this thread inserts them in the streamer order (deterministic).
                        if (!_streamer.CurrentCenter.Equals(previousCenter)) generationPool.DropUnwanted(_streamer);
                        while (generationPool.InFlightCount < generationPool.Capacity && _streamer.TryGetNextChunkToLoad(out var requestCoord))
                        {
                            if (!generationPool.Contains(requestCoord)) generationPool.TrySubmit(requestCoord);
                        }
                        while (loadsThisTick < maxLoads && generationPool.TryTakeNext(out var generated))
                        {
                            if (_streamer.IsChunkLoaded(generated.Coord))
                            {
                                _voxelWorld.ReturnDetachedChunk(generated); // the teleport prewarm loaded it meanwhile
                                continue;
                            }
                            _voxelWorld.InsertGeneratedChunk(generated, _stratigraphy);
                            FinishStreamedChunkLoad(generated.Coord);
                            loadsThisTick++;
                        }
                    }

                    // Predictive pre-warming for registered high-relief landmark chunks during idle worker ticks
                    while (loadsThisTick < maxLoads && _streamer.TryGetNextPrewarmChunkToLoad(out var prewarmCoord))
                    {
                        _voxelWorld.GenerateSingleChunk(_stratigraphy, _cavernGen, prewarmCoord, _macroGeometryGen, _fluvialDrainageGraph, -256, -256);
                        if (prewarmCoord.Y >= -1)
                        {
                            _fogOfWar.SeedSurfaceVisibilityForChunk(prewarmCoord, _stratigraphy);
                        }
                        else
                        {
                            _fogOfWar.SeedCavernVisibilityForChunk(prewarmCoord, _voxelWorld);
                        }
                        _streamer.MarkChunkLoaded(prewarmCoord);
                        loadsThisTick++;
                    }

                    _loadedChunkCount = _streamer.LoadedCount; _pendingChunkLoadCount = _streamer.PendingLoadCount + (generationPool?.InFlightCount ?? 0);
                }

                wt = MarkWorkerSection(WorkerSection.Streaming, wt);
                // Process pending voxel edits from presentation thread in worker loop (CRIT-01 mitigation)
                while (_pendingEdits.TryDequeue(out var edit))
                {
                    if (edit.WriteExact)
                    {
                        // Compare and set on the only writer thread: a cell that changed since the main thread read it stays.
                        if (_voxelWorld.SetVoxelIfUnchanged(edit.X, edit.Y, edit.Z, edit.ExpectedVoxel, edit.ExactVoxel))
                        {
                            _needsRemesh = true;
                            _overworldGrassDirty = true;
                            _microVoxelForestPresenter?.NotifyVoxelMutated(edit.X, edit.Y, edit.Z);
                            QueueMultiplayerVoxelEditBroadcast(edit.X, edit.Y, edit.Z, (ushort)edit.ExactVoxel.Material, edit.ExactVoxel.IsAir);
                        }
                        continue;
                    }
                    if (edit.IsMine)
                    {
                        var key = (edit.X, edit.Y, edit.Z);
                        _accumulatedMiningDamage.TryGetValue(key, out float priorDamage);

                        if (edit.IsInstant)
                        {
                            var targetVoxel = _voxelWorld.GetVoxel(edit.X, edit.Y, edit.Z);
                            if (!targetVoxel.IsAir)
                            {
                                if (!targetVoxel.IsArchitectural && MaterialRegistry.IsWood(targetVoxel.Material))
                                    _treesFelledCount++;
                                _voxelWorld.SetVoxel(edit.X, edit.Y, edit.Z, Chimera.Core.Voxels.Voxel.Air);
                                QueueMultiplayerVoxelEditBroadcast(edit.X, edit.Y, edit.Z, 0, isCarve: true);
                                _detonateEngine.WakeDebrisNear(new System.Numerics.Vector3(edit.X + 0.5f, edit.Y + 0.5f, edit.Z + 0.5f), 2.5f);
                                _needsRemesh = true;
                                _overworldGrassDirty = true;
                                _microVoxelForestPresenter?.NotifyVoxelMutated(edit.X, edit.Y, edit.Z);
                                _accumulatedMiningDamage.Remove(key);
                                TriggerGranularAvalancheFromMining(edit.X, edit.Y, edit.Z, targetVoxel.Material);
                                TriggerVolumetricAcousticImpulse(edit.X, edit.Y, edit.Z, targetVoxel.Material);
                                TriggerStructuralCrackPropagation(edit.X, edit.Y, edit.Z, StrikerGeometry.CreatePickaxe());
                                EvaluateCantileverCeilingSafety(edit.X, edit.Y, edit.Z);
                                bool breachedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifyVoxelMined(_hydrologyEngine, edit.X, edit.Y, edit.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                                bool breachedPressurized = OnVoxelMinedPressurizedHydrology(edit.X, edit.Y, edit.Z, microTick, out float pressHeadKPa);
                                bool breachedLocal = SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, edit.X, edit.Y, edit.Z, out float breachKPa);
                                breachKPa = MathF.Max(breachKPa, pressHeadKPa);
                                bool breachedFluid = breachedHydrology || breachedPressurized || breachedLocal;
                                _lastMiningFeedback = breachedFluid
                                    ? $"[BREACH WARNING] Creative Fracture opened pressurized subterranean fluid ({breachKPa:F1} kPa) at ({edit.X}, {edit.Y}, {edit.Z})!"
                                    : $"Creative Instant Fracture: {targetVoxel.Material} at ({edit.X}, {edit.Y}, {edit.Z})";
                            }
                            continue;
                        }

                        var striker = edit.Striker.MassKg > 0.01f ? edit.Striker : StrikerGeometry.CreatePickaxe();

                        var targetVoxelBefore = _voxelWorld.GetVoxel(edit.X, edit.Y, edit.Z);
                        float macroModifier = GetMacroscopicExcavationModifier(targetVoxelBefore.Material, in striker);

                        if (_voxelWorld.MineVoxelWithStriker(
                            edit.X, edit.Y, edit.Z,
                            in striker,
                            out var minedMaterial,
                            out var outcome,
                            out var resultingStriker,
                            priorDamage,
                            macroWorkScale: macroModifier))
                        {
                            if (!targetVoxelBefore.IsArchitectural && MaterialRegistry.IsWood(minedMaterial))
                                _treesFelledCount++;
                            _needsRemesh = true;
                            _overworldGrassDirty = true;
                            _microVoxelForestPresenter?.NotifyVoxelMutated(edit.X, edit.Y, edit.Z);
                            QueueMultiplayerVoxelEditBroadcast(edit.X, edit.Y, edit.Z, 0, isCarve: true);
                            _accumulatedMiningDamage.Remove(key);
                            _microBrickPool.RemoveBrick(edit.X, edit.Y, edit.Z);
                            var chunkOrigin = new System.Numerics.Vector3(edit.X + 0.5f, edit.Y + 0.5f, edit.Z + 0.5f);
                            if (DetonateStructuralJointEngine.IsHardRockOreOrGemMaterial(minedMaterial))
                            {
                                var sd = edit.StrikeDir ?? System.Numerics.Vector3.Zero;
                                var strikeVel = new System.Numerics.Vector3(-sd.X * 0.8f, 1.8f - sd.Y * 0.4f, -sd.Z * 0.8f);
                                _detonateEngine.EmitMinedChunksFromStrike(
                                    chunkOrigin,
                                    strikeVel,
                                    minedMaterial,
                                    smallChunkCount: 10,
                                    spawnBigChunk: true,
                                    out _);
                            }
                            else
                            {
                                _detonateEngine.EmitTerrainMicroDebris(
                                    chunkOrigin,
                                    new System.Numerics.Vector3(0f, 1.8f, 0f),
                                    minedMaterial,
                                    16);
                            }
                            _detonateEngine.WakeDebrisNear(chunkOrigin, 2.5f);
                            bool breachedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifyVoxelMined(_hydrologyEngine, edit.X, edit.Y, edit.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                            bool breachedPressurized = OnVoxelMinedPressurizedHydrology(edit.X, edit.Y, edit.Z, microTick, out float pressHeadKPa);
                            bool breachedLocal = SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, edit.X, edit.Y, edit.Z, out float breachKPa);
                            breachKPa = MathF.Max(breachKPa, pressHeadKPa);
                            bool breachedFluid = breachedHydrology || breachedPressurized || breachedLocal;

                            float deltaSharpness = striker.SharpnessRatio - resultingStriker.SharpnessRatio;
                            if (edit.SlotIndex >= 0 && edit.SlotIndex < _hotbarSlots.Length)
                            {
                                lock (_hotbarLock)
                                {
                                    _hotbarSlots[edit.SlotIndex].CurrentGeometry = resultingStriker;
                                }
                            }

                            if (breachedFluid)
                            {
                                _lastMiningFeedback = $"[HYDROLOGY BREACH] Fractured {minedMaterial} ({breachKPa:F1} kPa head)! Pressurized 0-7 flood propagating — right-click stone to seal!";
                            }
                            else if (deltaSharpness > 0.0001f)
                            {
                                _lastMiningFeedback = $"Fractured {minedMaterial}! Newton Dulling: S={resultingStriker.SharpnessRatio:F3} (-{deltaSharpness:F4} wear)";
                            }
                            else
                            {
                                _lastMiningFeedback = $"Fractured {minedMaterial}! Applied Shear: {outcome.AppliedShearStressKpa:N0} kPa >= Fracture";
                            }
                            GD.Print($"[Chimera.Mining] {minedMaterial} shattered at ({edit.X},{edit.Y},{edit.Z})! Stress: {outcome.AppliedShearStressKpa:N0} kPa | Dulling: S={resultingStriker.SharpnessRatio:F3}");

                            int caveInCount = StonewrightIntegrityCheck.ScanAndExecuteCaveIns(_voxelWorld, edit.X, edit.Y, edit.Z, caveInEvents.AsSpan());
                            for (int i = 0; i < caveInCount; i++)
                            {
                                activeCaveIns.Add(caveInEvents[i]);
                            }
                            TriggerGranularAvalancheFromMining(edit.X, edit.Y, edit.Z, minedMaterial);
                            NotifyElvesOfBrokenVoxel(edit.X, edit.Y, edit.Z);
                            TriggerVolumetricAcousticImpulse(edit.X, edit.Y, edit.Z, minedMaterial);
                            TriggerStructuralCrackPropagation(edit.X, edit.Y, edit.Z, in striker);
                            EvaluateCantileverCeilingSafety(edit.X, edit.Y, edit.Z);
                            var dropArchetype = MapMaterialToMinedItemArchetype(minedMaterial);
                            if (dropArchetype != SimItemArchetypeId.None)
                            {
                                var minedDrop = SimItemOwnershipEngine.CreateInstance(dropArchetype, quality: SimItemQuality.Standard);
                                if (_heroBackpack != null && _heroBackpack.TryInsertItem(ref minedDrop, out _))
                                {
                                    _lastMiningFeedback = $"Fractured {minedMaterial}! Collected {dropArchetype} -> Backpack ({_heroBackpack.ItemCount}/{_heroBackpack.Capacity})";
                                }
                                else
                                {
                                    DepositMinedOverflowToStockpile(minedMaterial);
                                }
                            }
                        }
                        else
                        {
                            float deltaSharpness = striker.SharpnessRatio - resultingStriker.SharpnessRatio;
                            if (edit.SlotIndex >= 0 && edit.SlotIndex < _hotbarSlots.Length)
                            {
                                lock (_hotbarLock)
                                {
                                    _hotbarSlots[edit.SlotIndex].CurrentGeometry = resultingStriker;
                                }
                            }

                            if (outcome.StrikeType == DfStrikeResultType.Deflected)
                            {
                                if (deltaSharpness > 0.0001f)
                                {
                                    _lastMiningFeedback = $"Deflected off {minedMaterial}! Newton Dulling: S={resultingStriker.SharpnessRatio:F3} (-{deltaSharpness:F4} wear)";
                                }
                                else
                                {
                                    _lastMiningFeedback = $"Deflected off {minedMaterial}! Shear: {outcome.AppliedShearStressKpa:N0} kPa < Yield";
                                }
                                GD.Print($"[Chimera.Mining] Deflected off {minedMaterial} at ({edit.X},{edit.Y},{edit.Z}) | Dulling: S={resultingStriker.SharpnessRatio:F3}");
                            }
                            else
                            {
                                _accumulatedMiningDamage[key] = priorDamage + outcome.DamageDealt;
                                // Universal Wood Moisture & 12.5cm Micro-Voxel Carving across ALL VoxelWorld materials
                                // (trees, shelters, player-placed Oak/Pine/Redwood/TowerCap, stone, ore)
                                var worldCellCenter = new System.Numerics.Vector3(edit.X + 0.5f, edit.Y + 0.5f, edit.Z + 0.5f);
                                float worldMoisture01 = MaterialRegistry.IsWood(minedMaterial)
                                    ? DetonateStructuralJointEngine.SampleWorldMoisture01(_voxelWorld, worldCellCenter, ComputeAmbientWeatherMoisture01())
                                    : 0.0f;
                                float moistureSofteningScale = MaterialRegistry.IsWood(minedMaterial)
                                    ? (1.0f + worldMoisture01 * 0.25f)
                                    : 1.0f;
                                float carveRadius = Math.Clamp((0.18f + outcome.ExcavationProgress * 0.24f) * moistureSofteningScale, 0.18f, 0.48f);
                                _microBrickPool.CarveAtWorldHit(
                                    _voxelWorld,
                                    edit.X, edit.Y, edit.Z,
                                    localHitMeters: edit.LocalHit ?? new System.Numerics.Vector3(0.5f, 0.55f, 0.5f),
                                    strikeDirection: edit.StrikeDir ?? System.Numerics.Vector3.UnitY,
                                    radiusMeters: carveRadius,
                                    material: minedMaterial,
                                    outDetachedIslands: _detachedIslandScratch.AsSpan(),
                                    out int carvedMicroVoxels,
                                    out int detachedCount,
                                    out bool brickEmptied);

                                if (carvedMicroVoxels > 0)
                                {
                                    _detonateEngine.EmitTerrainMicroDebris(
                                        worldCellCenter,
                                        new System.Numerics.Vector3(0f, 1.4f, 0f),
                                        minedMaterial,
                                        Math.Clamp(carvedMicroVoxels / 2, 4, 18));
                                    _detonateEngine.WakeDebrisNear(worldCellCenter, 2.5f);
                                }
                                for (int isl = 0; isl < detachedCount; isl++)
                                {
                                    int islandPop = _detachedIslandScratch[isl].PopCount();
                                    if (islandPop >= 13)
                                    {
                                        _detonateEngine.SpawnDetachedMicroIslandBody(
                                            worldCellCenter,
                                            in _detachedIslandScratch[isl],
                                            new System.Numerics.Vector3((isl - 0.5f) * 1.1f, 1.8f, 0.6f),
                                            minedMaterial,
                                            worldMoisture01);
                                    }
                                    else if (islandPop > 0)
                                    {
                                        _detonateEngine.EmitTerrainMicroDebris(
                                            worldCellCenter,
                                            new System.Numerics.Vector3(0f, 1.6f, 0f),
                                            minedMaterial,
                                            islandPop);
                                    }
                                }

                                if (brickEmptied)
                                {
                                    _needsRemesh = true;
                                    _overworldGrassDirty = true;
                                    _microVoxelForestPresenter?.NotifyVoxelMutated(edit.X, edit.Y, edit.Z);
                                    QueueMultiplayerVoxelEditBroadcast(edit.X, edit.Y, edit.Z, 0, isCarve: true);
                                    _accumulatedMiningDamage.Remove(key);
                                    bool breachedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifyVoxelMined(_hydrologyEngine, edit.X, edit.Y, edit.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                                    bool breachedPressurized = OnVoxelMinedPressurizedHydrology(edit.X, edit.Y, edit.Z, microTick, out float pressHeadKPa);
                                    bool breachedLocal = SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, edit.X, edit.Y, edit.Z, out float breachKPa);
                                    breachKPa = MathF.Max(breachKPa, pressHeadKPa);
                                    int caveInCount = StonewrightIntegrityCheck.ScanAndExecuteCaveIns(_voxelWorld, edit.X, edit.Y, edit.Z, caveInEvents.AsSpan());
                                    for (int i = 0; i < caveInCount; i++)
                                    {
                                        activeCaveIns.Add(caveInEvents[i]);
                                    }
                                    TriggerGranularAvalancheFromMining(edit.X, edit.Y, edit.Z, minedMaterial);
                                    NotifyElvesOfBrokenVoxel(edit.X, edit.Y, edit.Z);
                                    TriggerVolumetricAcousticImpulse(edit.X, edit.Y, edit.Z, minedMaterial);
                                    _lastMiningFeedback = (breachedHydrology || breachedPressurized || breachedLocal)
                                        ? $"[HYDROLOGY BREACH] Carved through {minedMaterial} ({breachKPa:F1} kPa head)!"
                                        : $"Carved {minedMaterial} cleanly to Air!";
                                }
                                else if (deltaSharpness > 0.0001f)
                                {
                                    _lastMiningFeedback = $"Chipped {minedMaterial} (Stress: {outcome.AppliedShearStressKpa:N0} kPa, Progress: {outcome.ExcavationProgress * 100:F0}%, S={resultingStriker.SharpnessRatio:F3}, -{deltaSharpness:F4} wear)";
                                }
                                else
                                {
                                    _lastMiningFeedback = $"Chipped {minedMaterial} (Stress: {outcome.AppliedShearStressKpa:N0} kPa, Progress: {outcome.ExcavationProgress * 100:F0}%)";
                                }
                                TriggerStructuralCrackPropagation(edit.X, edit.Y, edit.Z, in striker);
                                EvaluateCantileverCeilingSafety(edit.X, edit.Y, edit.Z);
                                GD.Print($"[Chimera.Mining] Chipped {minedMaterial} at ({edit.X},{edit.Y},{edit.Z}) (Progress: {outcome.ExcavationProgress * 100:F0}%) | Dulling: S={resultingStriker.SharpnessRatio:F3}");
                            }
                        }
                    }
                    else
                    {
                        var heroBounds = _heroKinematicBody.Bounds;
                        if (VoxelPlacementRules.CellOverlapsBody(edit.X, edit.Y, edit.Z, heroBounds.Min, heroBounds.Max))
                        {
                            _lastMiningFeedback = $"Placement cancelled at ({edit.X}, {edit.Y}, {edit.Z}): overlaps hero body!";
                        }
                        else if (_voxelWorld.PlaceOrSealVoxel(edit.X, edit.Y, edit.Z, edit.Material, out bool displacedFluid, playerBuilt: true))
                        {
                            QueueMultiplayerVoxelEditBroadcast(edit.X, edit.Y, edit.Z, (ushort)edit.Material, isCarve: false);
                            bool sealedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifySolidVoxelPlaced(_hydrologyEngine, edit.X, edit.Y, edit.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                            bool sealedPressurized = OnSolidVoxelPlacedPressurizedHydrology(edit.X, edit.Y, edit.Z, edit.Material);
                            if (edit.Material == MaterialId.FloraPlumpHelmet)
                            {
                                _voxelWorld.SetVoxel(edit.X, edit.Y, edit.Z, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, Chimera.Core.Voxels.Voxel.StandardRoomTemperatureK, bioluminescence: 80).WithPlayerBuilt());
                                int fx = edit.X - _floraOffsetX;
                                int fy = edit.Y - _floraOffsetY;
                                int fz = edit.Z - _floraOffsetZ;
                                if (_subterraneanFlora != null && _subterraneanFlora.InBounds(fx, fy, fz))
                                {
                                    _subterraneanFlora.PlantFlora(fx, fy, fz, DfSubterraneanFloraType.PlumpHelmet);
                                }
                            }
                            else if (displacedFluid || sealedHydrology || sealedPressurized)
                            {
                                _lastMiningFeedback = $"Sealed subterranean fluid breach with {edit.Material} at ({edit.X}, {edit.Y}, {edit.Z})! [Hydrology Dam]";
                            }

                            _needsRemesh = true;
                            _overworldGrassDirty = true;
                            _detonateEngine.WakeDebrisNear(new System.Numerics.Vector3(edit.X + 0.5f, edit.Y + 0.5f, edit.Z + 0.5f), 2.0f);
                            int caveInCount = StonewrightIntegrityCheck.ScanAndExecuteCaveIns(_voxelWorld, edit.X, edit.Y, edit.Z, caveInEvents.AsSpan(), scanRadius: 4, scanHeight: 4);
                            for (int i = 0; i < caveInCount; i++)
                            {
                                activeCaveIns.Add(caveInEvents[i]);
                            }
                            if (caveInCount > 0)
                            {
                                _microVoxelForestPresenter?.NotifyVoxelMutated(edit.X, edit.Y, edit.Z, radius: 6);
                            }
                        }
                        else
                        {
                            _lastMiningFeedback = $"Placement failed at ({edit.X}, {edit.Y}, {edit.Z}): target cell occupied.";
                        }
                    }

                }
                StepTreeFelling(); // Hero chops and a falling tree (MainWorld.TreeFelling.cs)

                wt = MarkWorkerSection(WorkerSection.Edits, wt);
                int checkHeroX = (int)MathF.Floor(_heroKinematicBody.Position.X);
                int checkHeroZ = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                int checkSurfY = _stratigraphy.GetSurfaceElevation(checkHeroX, checkHeroZ);
                bool heroDeepUnderground = _heroKinematicBody.Position.Y < (checkSurfY - 6.0f);

                // 60 Hz Micro-tick continuous ecology evaluation with 3D VoxelPathfinder obstacle avoidance
                // User Mandate: When hero is deep underground, distant surface creatures step simulation without full 3D A* pathfinder
                _ecologyRealizer.StepMicroTick(_creatureAgents.AsSpan(0, 4), _hazardCycle, _evacuationController, _agentStates, microTick, _voxelWorld, heroDeepUnderground ? null : _pathfinder);

                wt = MarkWorkerSection(WorkerSection.Ecology, wt);
                // Commander Architect orders and cancel boxes, in the order the player made them
                ServicePendingDesignationCommands();
                _queuedColonistOrderCount = _colonistJobDriver.QueuedDesignationCount;
                ServiceHaulHarvestProofOnWorker();

                // Commander Building Mode: open queued blueprint sites and build each active site one voxel per tick
                StepBlueprintConstruction(microTick);
                wt = MarkWorkerSection(WorkerSection.DesignationsAndBlueprints, wt);
                StepCompanions(microTick);
                wt = MarkWorkerSection(WorkerSection.Companions, wt);
                StepElvenSettlement(microTick);
                wt = MarkWorkerSection(WorkerSection.Elves, wt);
                var castleEngine = _castleEngine;
                if (castleEngine != null) castleEngine.Daylight01 = daylight01;
                StepHumanCastle(microTick);
                wt = MarkWorkerSection(WorkerSection.Castle, wt);
                StepCrab(microTick);
                wt = MarkWorkerSection(WorkerSection.Crab, wt);
                StepSkyIsland(microTick);
                wt = MarkWorkerSection(WorkerSection.SkyIsland, wt);
                ServicePossessionRequestsOnWorker(microTick);

                // 60 Hz Micro-tick continuous RimWorld humanoid simulation (needs, jobs, 3D locomotion, & Architect designations)
                StepColonistMicroTick(microTick, simTick, activeCaveIns, caveInEvents.AsSpan());
                StepPawnMind(microTick, simTick, activeCaveIns);
                PublishColonistSpeechState(microTick);
                wt = MarkWorkerSection(WorkerSection.Colonists, wt);
                StepTroglodyteMicroTick(microTick);
                StepFaith();
                StepHeroFoodRequests();
                StepHeroTradeRequests();
                StepHeroMarketTrades();
                StepHeroEnchants();
                StepMerchantStoreConstruction(microTick);
                StepPhase4RefinedMarkets(microTick);

                wt = MarkWorkerSection(WorkerSection.TroglodytesFaithFoodTrade, wt);
                // 60 Hz Micro-tick continuous Cavern Flora & Agriculture (Plump Helmets, Tower Caps, Spore Dispersal)
                ServiceHeroFloraRequestsOnWorker();
                ServiceHeroInventoryOnWorker(); // after every backpack write of this tick (MainWorld.HeroInventory.cs)
                ServiceFlumeVoxelRequestsOnWorker(); // the sluice gate's flume voxels (MainWorld.FlumeVoxels.cs)
                _cavernFloraEngine.StepTick(_voxelWorld, microTick, 1.0f / 60.0f);

                wt = MarkWorkerSection(WorkerSection.FloraAndRequests, wt);
                // Authoritative Hero Kinematics state stepped at 60Hz in _PhysicsProcess
                KinematicBodyState currentHeroBody;
                lock (_heroInputLock)
                {
                    currentHeroBody = _heroKinematicBody;
                }

                // 10 Hz Continuous Footstep Wear on Underfoot Turf (Emergent Bare Dirt Footpaths)
                if (microTick % 6 == 0 && currentHeroBody.IsGrounded &&
                    (MathF.Abs(currentHeroBody.Velocity.X) > 0.1f || MathF.Abs(currentHeroBody.Velocity.Z) > 0.1f))
                {
                    var hPos = currentHeroBody.Position;
                    int hx = (int)MathF.Floor(hPos.X);
                    int hy = (int)MathF.Floor(hPos.Y - 0.1f);
                    int hz = (int)MathF.Floor(hPos.Z);
                    Chimera.Core.Voxels.Voxel underfoot = _voxelWorld.GetVoxel(hx, hy, hz);
                    if (underfoot.IsSolid && underfoot.Sliders.FloraTurfGrowthByte > 0)
                    {
                        float curGrowth = underfoot.Sliders.FloraTurfGrowthSlider;
                        float newGrowth = Math.Max(0.0f, curGrowth - 0.04f);
                        if (newGrowth != curGrowth)
                        {
                            _voxelWorld.SetVoxel(hx, hy, hz, underfoot.WithFloraTurfGrowth(newGrowth));
                            RequestRemesh(RemeshWriter.HeroTurfTrampling);
                        }
                    }
                    if (_fluidVfxSite != null && _fluidVfxSite.ApplyPendingVoxelWearOnSimThread(_voxelWorld))
                    {
                        RequestRemesh(RemeshWriter.HeroTurfTrampling);
                    }
                }

                // 10 Hz Subterranean Fog of War Line-of-Sight & Multi-Benefit Chunk Discovery Step
                if (microTick % 6 == 0)
                {
                    var heroPos = _heroKinematicBody.Position;
                    int sightRadius = heroDeepUnderground ? 36 : 20;
                    _fogOfWar.SetHeroSight((int)MathF.Floor(heroPos.X), (int)MathF.Floor(heroPos.Y) + 1, (int)MathF.Floor(heroPos.Z), radius: sightRadius);
                    if (_creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
                    {
                        var colPos = _creatureAgents[4].Position;
                        _fogOfWar.SetColonistSight((int)MathF.Floor(colPos.X), (int)MathF.Floor(colPos.Y) + 1, (int)MathF.Floor(colPos.Z), radius: 12);
                    }
                    _fogOfWar.UpdateLineOfSight();

                    if (_fogOfWar.DrainNewlyDiscoveredChunks(_newlyDiscoveredChunksScratch) > 0)
                    {
                        for (int c = 0; c < _newlyDiscoveredChunksScratch.Count; c++)
                        {
                            _voxelWorld.MarkChunkDirty(_newlyDiscoveredChunksScratch[c]);
                        }
                        _newlyDiscoveredChunksScratch.Clear();
                        RequestRemesh(RemeshWriter.FogOfWarDiscovery);
                    }
                }

                wt = MarkWorkerSection(WorkerSection.TurfAndFogOfWar, wt);
                // 10 Hz Subterranean Hydrology Step (gravity waterfalls, lateral 0-7 flow, Pascal hydrostatic pressure & breach sealing)
                if (microTick % 6 == 0 && _hydrologyEngine != null)
                {
                    _hydrologyEngine.Step(microTick);

                    // Screw pump mechanical fluid lifting
                    if (_mechanicalPresenter != null && !_mechanicalPresenter.IsClutchDisengaged)
                    {
                        int pumped = _mechanicalPresenter.PowerGrid.StepScrewPumps(_hydrologyEngine);
                        if (pumped > 0)
                        {
                            RequestRemesh(RemeshWriter.ScrewPumps);
                        }
                    }

                    if (SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(_hydrologyEngine, _voxelWorld, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ) > 0)
                    {
                        RequestRemesh(RemeshWriter.HydrologySync);
                    }
                }

                StepPressurizedHydrologyOnWorker(microTick, currentHeroBody.Position);
                StepFluvialHydrologyFromWorld(microTick, FluvialHydrologyEngine.DeltaTime, allowHeroFollow: true);
                StepOverworldSlurryErosionUnsafe(microTick, Chimera.Core.Common.SimulationConstants.FixedMicroDeltaTime);

                wt = MarkWorkerSection(WorkerSection.Hydrology, wt);
                // 30 Hz Cavern Layer 2 Sunken Sea Hydraulic Flow & Aquatic Predator Simulation
                if (microTick % 2 == 0)
                {
                    _sunkenSeaHydraulics.StepSimulation(1.0f / 30.0f, out _, out _);
                    var hPos = currentHeroBody.Position;
                    bool inWater = _heroSubmersion.IsSubmerged;
                    _sunkenSeaPredator.StepSimulation(_voxelWorld, _aquaticKinematics, hPos, inWater, microTick, waterSurfaceY: 56.0f);
                }

                wt = MarkWorkerSection(WorkerSection.SunkenSea, wt);
                // 1 Hz Simulation tick for weather progression & den lockdowns
                if (microTick % 60 == 0)
                {
                    simTick++;
                    StepEconomyWorker(microTick);
                    // Seismic tremors and periodic diluvian flood/downpour timers removed per owner directive;
            // creature emergency flood-evacuation instincts remain active when real water approaches dens.
                    ApplyPendingHazardRequest(simTick);
                    LogHazardPhaseChange();
                    _evacuationController.StepSimulation(_creatureAgents.AsSpan(0, 4), _hazardCycle);
                    _subterraneanFlora?.StepGrowth(_voxelWorld, offsetX: _floraOffsetX, offsetY: _floraOffsetY, offsetZ: _floraOffsetZ, growthMultiplier: 1.0f, dtSeconds: 1.0f);

                    // Step DF Atmospheric Weather Engine (Degrees Urist converted from Kelvin)
                    float uristTemp = DfMaterialTensor.KelvinToUrist(_hazardCycle.AmbientTemperatureKelvin);
                    _weatherEngine?.Step(ambientTempUrist: uristTemp, densitySliderVal: 0.5f, evilFrequencySliderVal: 0.2f, dtSeconds: 1.0f);

                    // Step Subterranean Hydrology Engine & Synchronize Mud Silt Deposition so drained water leaves permanent arable spore soil
                    if (_hydrologyEngine != null)
                    {
                        _hydrologyEngine.Step(microTick);
                        int mudSynced = _hydrologyEngine.SynchronizeMudSiltToVoxelWorld(_voxelWorld, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                        if (mudSynced > 0)
                        {
                            RequestRemesh(RemeshWriter.MudSiltSync);
                        }
                    }
                }

                // Drain Narrative Directives from the Director Event Sink (zero steady-state allocation)
                int directiveCount = _narrativeEventSink.DrainDirectivesForTick(microTick, _drainedDirectives.AsSpan());
                for (int d = 0; d < directiveCount; d++)
                {
                    ApplyNarrativeDirective(in _drainedDirectives[d]);
                }

                // Asynchronous periodic Narrative Telemetry evaluation (every 300 ticks = 5 seconds; skipped in automated proof captures)
                if (!_isAutomatedCaptureRun && microTick % 300 == 0 && (microTick - _lastDirectorEvaluationTick) >= 300)
                {
                    _lastDirectorEvaluationTick = microTick;
                    TriggerNarrativeDirectorEvaluation(microTick, simTick);
                }

                // Step Detonate x Teardown Destruction Engine exclusively on Simulation Worker Thread
                // so VoxelWorld removals are 100% thread-safe and trigger immediate chunk remeshing.
                wt = MarkWorkerSection(WorkerSection.WeatherAndNarrative, wt);
                StepPhysicalSpellsOnWorker();
                while (_pendingDebrisWakes.TryDequeue(out var wakeReq))
                {
                    _detonateEngine.WakeDebrisNear(wakeReq.Pos, wakeReq.Radius);
                }
                System.Numerics.Vector3 observerPos;
                lock (_detonateObserverLock)
                {
                    observerPos = _hasDetonateObserverPos
                        ? _detonateObserverPos
                        : new System.Numerics.Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z);
                }
                _detonateEngine.SetObserverPosition(observerPos);
                long prevDetonateWorldMut = _detonateEngine.WorldVoxelsMutatedCount;
                while (_pendingBlastShockwaves.TryDequeue(out var blast))
                {
                    _detonateEngine.ApplyBlastShockwave(blast.Origin, blast.PeakOverpressurePa, blast.FireballRadiusM, _voxelWorld);
                }
                var moistureSamplePos = _detonateEngine.IsTornadoActive
                    ? _detonateEngine.TornadoPosition
                    : new System.Numerics.Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z);
                _detonateEngine.StepMicroTick(microTick, _voxelWorld, ComputeAmbientWeatherMoisture01(moistureSamplePos));
                StepCollectorOrbOnWorker(microTick, new System.Numerics.Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z));
                bool hasCompactedChunks = false;
                while (_detonateEngine.TryDequeueCompactedChunk(out int ccx, out int ccy, out int ccz))
                {
                    _voxelWorld.MarkChunkDirty(new ChunkCoord(ccx, ccy, ccz));
                    hasCompactedChunks = true;
                }
                bool detonateMutated = _detonateEngine.WorldVoxelsMutatedCount != prevDetonateWorldMut || hasCompactedChunks;
                if (detonateMutated)
                {
                    _overworldGrassDirty = true;
                    _microVoxelForestPresenter?.NotifyVoxelMutated(
                        (int)MathF.Floor(observerPos.X),
                        (int)MathF.Floor(observerPos.Y),
                        (int)MathF.Floor(observerPos.Z),
                        radius: 28);
                    RequestRemesh(RemeshWriter.Detonate);
                }

                wt = MarkWorkerSection(WorkerSection.Detonate, wt);
                EmitWorkerCausalFlux(microTick, activeCaveIns, in currentHeroBody.Position, detonateMutated);
                EvaluateAllostaticWorkerCadence(microTick, in currentHeroBody.Position, in currentHeroBody.Velocity, _needsRemesh);

                // If user mined, placed voxels, or uncovered new subterranean chunks via Fog of War, remesh dirty chunks under allostatic budget
                if (_needsRemesh)
                {
                    _needsRemesh = false;
                    var dirtyMeshes = _workerDirtyMeshesScratch;
                    dirtyMeshes.Clear();
                    int remeshBudget = ComputeAllostaticRemeshBudget(_allostaticRemeshState.RateDivisor);
                    int count = _voxelWorld.RemeshDirty(_mesher, dirtyMeshes, _fogOfWar, _streamer, ChunkMeshDataPool.Shared, maxChunks: remeshBudget);
                    CountRemeshedChunks(count);
                    if (count > 0)
                    {
                        for (int mi = 0; mi < dirtyMeshes.Count; mi++)
                        {
                            var m = dirtyMeshes[mi];
                            _chunkQuadCounts[m.Coord] = m.QuadCount;
                            _chunkTriCounts[m.Coord] = m.TriangleCount;
                            _completedChunkMeshes.Enqueue(m);
                            _microVoxelForestPresenter?.NotifyChunkColumnMutated(m.Coord.X, m.Coord.Z);
                        }
                        dirtyMeshes.Clear();
                        int totalQ = 0;
                        int totalT = 0;
                        foreach (var q in _chunkQuadCounts.Values) totalQ += q;
                        foreach (var t in _chunkTriCounts.Values) totalT += t;
                        _totalQuads = totalQ;
                        _totalTriangles = totalT;
                    }
                    if (_voxelWorld.DeferredDirtyCount > 0 && (_streamer == null || _streamer.PendingLoadCount == 0 || _voxelWorld.BudgetDeferredCount > 0))
                    {
                        _needsRemesh = true;
                    }
                }

                wt = MarkWorkerSection(WorkerSection.Remesh, wt);
                while (_pendingEvoCommands.TryDequeue(out string? evoCmd))
                {
                    if (evoCmd == "start")
                    {
                        var hPos = _heroKinematicBody.Position;
                        _evoSpawnPos = new SVector3(hPos.X + 4.0f, hPos.Y + 0.5f, hPos.Z + 4.0f);
                        int gx = (int)MathF.Floor(hPos.X + 24.0f);
                        int gz = (int)MathF.Floor(hPos.Z + 12.0f);
                        int gy = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(gx, gz) : (int)MathF.Floor(hPos.Y);
                        _evoGoalPos = new SVector3(gx + 0.5f, gy + 1.0f, gz + 0.5f);
                        _evolutionaryTester.InitializeWorldPopulation(8, _evoSpawnPos, _voxelWorld, _stratigraphy, _config.Seed ^ microTick);
                        _evoActive = true;
                    }
                    else if (evoCmd == "stop")
                    {
                        _evoActive = false;
                    }
                }

                if (_evoActive)
                {
                    _evolutionaryTester.StepWorldSimulation(_voxelWorld, _evoGoalPos, microTick, _stratigraphy);
                    _evolutionaryTester.TryAdvanceOrRecoverGeneration(_evoSpawnPos, _config.Seed ^ microTick, _voxelWorld, _stratigraphy);
                    _evoGenSnapshot = (int)_evolutionaryTester.CurrentGeneration;
                    _evoActiveSnapshot = _evolutionaryTester.ActiveCount;
                    _evoReachedSnapshot = _evolutionaryTester.ReachedCount;
                }
                else
                {
                    _evoActiveSnapshot = 0;
                }

                // Project creature agent states + Forgotten Beasts + Necromantic Thralls + Evo Robots into pre-allocated 0B-GC buffer
                Array.Clear(_publishedPawnsScratch, 0, _publishedPawnsScratch.Length);
                CreatureRenderProjector.Project(_creatureAgents, _publishedPawnsScratch, out int written);
                _possession.ApplyOwnerView(_publishedPawnsScratch, written); // the player sees the own creature opaque
                CreatureRenderProjector.ProjectBeasts(_forgottenBeasts.AsSpan(0, _activeBeastCount), _publishedPawnsScratch, written, out int bw);
                CreatureRenderProjector.ProjectThralls(_necromanticThralls.AsSpan(0, _activeThrallCount), _publishedPawnsScratch, written + bw, out int tw);
                if (_evoActive)
                {
                    CreatureRenderProjector.ProjectEvolutionaryRobots(_evolutionaryTester.Robots, _publishedPawnsScratch, written + bw + tw, out _);
                }
                ProjectBuilderCrewPawns(_publishedPawnsScratch);
                wt = MarkWorkerSection(WorkerSection.EvolutionAndPawns, wt);

                // Multi-Rate Allostatic 60/15/4/1Hz Scheduler (dynamically promoted to 60Hz via CausalFluxBus)
                StepGraduatedCoreSimsAllostatic(microTick);
                wt = MarkWorkerSection(WorkerSection.GraduatedCoreSims, wt);

                StepPhaseEAndProvingAllostatic(microTick);
                wt = MarkWorkerSection(WorkerSection.PhaseEAndProving, wt);

                StepWorldDimensionsAndRelaysAllostatic(microTick);
                wt = MarkWorkerSection(WorkerSection.WorldDimensionsAndRelays, wt);

                _heroDiluvianCrushForceNewtons = _diluvianHazardEngine != null
                    ? _diluvianHazardEngine.CalculateHydraulicCrushForce(currentHeroBody.Position, _voxelWorld)
                    : 0.0f;
                var projectedEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle, _weatherEngine, 8, 8, _diluvianHazardEngine);
                projectedEnv = StepSpectralOceanAndEnrichEnv(microTick, in projectedEnv);

                // Step Sky Creature Ecology on 60Hz Core Worker Thread & project into DoubleBufferedSnapshot
                _skySnapshotBufIdx ^= 1;
                var skyBuf = _skyCreatureSnapshotBuffers[_skySnapshotBufIdx];
                StepAndCopySkyCreaturesWithDaylight(microTick, skyBuf, daylight01, foodWeb);

                // Wave 2 Recipe 8: Project SIMD ColonistLogisticsEngine transforms & haul states into DoubleBufferedSnapshot (0B GC)
                // The worker is the only thread that steps the logistics engine. The main thread reads the snapshot.
                if (_colonistLogistics != null) _colonistLogistics.Daylight01 = daylight01;
                _colonistLogistics?.StepMicroTick(microTick);
                StepPeerNotesAndChronicle(microTick);
                _colonistSnapshotBufIdx ^= 1;
                var colBuf = _colonistSnapshotBuffers[_colonistSnapshotBufIdx];
                _colonistLogistics?.ProjectRenderStates(colBuf, _stratigraphy);

                _siegeSnapshotBufIdx ^= 1;
                var siegeBuf = _siegeSnapshotBuffers[_siegeSnapshotBufIdx];
                CopySiegeProjectilesToSnapshot(siegeBuf);
                var marineBuf = StepMarineEcologyAndCopyWithDaylight(microTick, daylight01, foodWeb);

                // Publish preallocated ping-pong snapshot atomically (0B GC: zero ToArray / ToList / new WorldRenderSnapshot)
                _workerSnapshotIdx ^= 1;
                WorldRenderSnapshot backSlot = _workerSnapshotIdx == 0 ? _workerSnapshotA : _workerSnapshotB;
                backSlot.Update(
                    microTickIndex: microTick,
                    simulationTickIndex: simTick,
                    dirtyMeshes: null, // chunk meshes go to the main thread through _completedChunkMeshes only
                    pawns: _publishedPawnsScratch,
                    environment: projectedEnv,
                    heroKinematicState: currentHeroBody,
                    heroSubmersionState: _heroSubmersion,
                    skyCreatures: skyBuf,
                    colonists: colBuf,
                    siegeProjectiles: siegeBuf,
                    marineCreatures: marineBuf,
                    pressurizedHydrology: _workerPressurizedTelemetry,
                    colonistBrainBubble: _colonistBrainState,
                    unifiedFieldTelemetry: _unifiedPotentialField.GetTelemetrySnapshot(),
                    heroSomaticSummary: _heroUnifiedSomatic);
                backSlot.SetSeveredLimbs(CollectionsMarshal.AsSpan(_workerSeveredLimbsScratch));
                backSlot.SetActiveCaveIns(CollectionsMarshal.AsSpan(activeCaveIns));

                _snapshotBuffer.Publish(backSlot);
                MarkWorkerSection(WorkerSection.SnapshotCopyAndPublish, wt);
                EndWorkerTick(tickStart);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    GD.PrintErr($"[SimulationWorker] Unhandled tick fault at microTick={microTick}: {ex}");
                }
            }
        }, token);
    }

    private void StepAndCopySkyCreaturesWithDaylight(
        ulong microTick,
        SkyCreatureState[] dest,
        float daylight01,
        FoodWebEcosystem? foodWeb)
    {
        lock (_skyCreatureSyncLock)
        {
            _skyCreatureEngine.StepMicroTick(microTick, _skyThrottleInput, _skyTurnInput, _voxelWorld, _skyClimbInput, daylight01, foodWeb);
            var skySpan = _skyCreatureEngine.Creatures;
            int skyCount = Math.Min(skySpan.Length, dest.Length);
            for (int sc = 0; sc < skyCount; sc++) dest[sc] = skySpan[sc];
        }
    }

    private MarineCreatureRenderState[] StepMarineEcologyAndCopyWithDaylight(
        ulong microTick,
        float daylight01,
        FoodWebEcosystem? foodWeb)
    {
        float scale = _commandLineSliderBank.GetSliderValue(SliderId.CreatureAllometricScale);
        float biolum = _commandLineSliderBank.GetSliderValue(SliderId.MarineBioluminescenceDensity);
        _marineEcology.StepMicroTick(microTick, _config.WaterSeaLevelY, scale, biolum, daylight01, foodWeb);

        _marineSnapshotBufIdx ^= 1;
        var buf = _marineSnapshotBuffers[_marineSnapshotBufIdx];
        _marineEcology.ProjectRenderStates(buf, _config.WaterSeaLevelY, scale, biolum, out _);
        return buf;
    }

    private float ComputeAmbientWeatherMoisture01()
    {
        var samplePos = _detonateEngine.IsTornadoActive
            ? _detonateEngine.TornadoPosition
            : new System.Numerics.Vector3(
                _cameraController?.HeroPosition.X ?? 0f,
                _cameraController?.HeroPosition.Y ?? 0f,
                _cameraController?.HeroPosition.Z ?? 0f);
        return ComputeAmbientWeatherMoisture01(samplePos);
    }

    private float ComputeAmbientWeatherMoisture01(System.Numerics.Vector3 worldPos)
    {
        float m = 0.0f;
        if (_weatherEngine != null)
        {
            int wx = Math.Clamp((int)MathF.Floor(worldPos.X / AtmosphericWeatherEngine.CellWidthM) + (_weatherEngine.Width / 2), 0, _weatherEngine.Width - 1);
            int wz = Math.Clamp((int)MathF.Floor(worldPos.Z / AtmosphericWeatherEngine.CellWidthM) + (_weatherEngine.Length / 2), 0, _weatherEngine.Length - 1);
            ref readonly var w = ref _weatherEngine.GetCell(wx, wz);
            if (w.Precipitation != DfPrecipitationType.None)
            {
                m = MathF.Max(m, Math.Clamp(w.PrecipitationIntensity, 0.0f, 1.0f));
            }
        }
        if (_orographicWeatherEngine != null)
        {
            float oroRain01;
            float oroCloud01;
            lock (_orographicWeatherLock)
            {
                int ox = Math.Clamp((int)MathF.Floor(worldPos.X / AtmosphericWeatherEngine.CellWidthM) + (_orographicWeatherEngine.DimX / 2), 0, _orographicWeatherEngine.DimX - 1);
                int oy = Math.Clamp((int)MathF.Floor(worldPos.Y / AtmosphericWeatherEngine.CellHeightM), 0, _orographicWeatherEngine.DimY - 1);
                int oz = Math.Clamp((int)MathF.Floor(worldPos.Z / AtmosphericWeatherEngine.CellWidthM) + (_orographicWeatherEngine.DimZ / 2), 0, _orographicWeatherEngine.DimZ - 1);
                ref readonly var oro = ref _orographicWeatherEngine.GetCell(ox, oy, oz);
                oroRain01 = Math.Clamp(oro.PrecipitationRateMmHr / 25.0f, 0.0f, 1.0f);
                oroCloud01 = Math.Clamp(oro.CloudDensity * 0.35f, 0.0f, 0.35f);
            }
            m = MathF.Max(m, MathF.Max(oroRain01, oroCloud01));
        }
        if (_hazardCycle != null)
        {
            float hazardMoisture = _hazardCycle.CurrentPhase switch
            {
                RainHazardPhase.PrecycleTremor => Math.Clamp(_hazardCycle.LightDarkeningFactor * 0.25f, 0.0f, 0.25f),
                RainHazardPhase.WaterAccumulation => Math.Clamp(0.45f + _hazardCycle.FloodLevelMeters * 0.25f, 0.45f, 0.90f),
                RainHazardPhase.LethalDownpour => 0.95f,
                _ => 0.0f
            };
            m = MathF.Max(m, hazardMoisture);
        }
        return Math.Clamp(m, 0.0f, 1.0f);
    }

    private int _fluvialDefaultOriginX;
    private int _fluvialDefaultOriginY;
    private int _fluvialDefaultOriginZ;
    private int _fluvialSampleOriginX;
    private int _fluvialSampleOriginY;
    private int _fluvialSampleOriginZ;
    private bool _fluvialGridInitialized;

    /// <summary>
    /// Anchors the 16x8x16 fluvial hydrology window onto the nearest real river/fluid channel in
    /// <see cref="_fluvialDrainageGraph"/> and <see cref="_voxelWorld"/> around the shelter, registers
    /// the mechanical waterwheel on the real channel cell, and performs the initial 0B-GC sample.
    /// </summary>
    private void InitializeFluvialHydrologyFromWorld(int shelterX, int shelterY, int shelterZ)
    {
        if (_voxelWorld == null) return;

        int anchorX = shelterX - 7;
        int anchorY = shelterY + 1;
        int anchorZ = shelterZ + 4;
        bool found = false;

        // 1. Prefer an active river or lake cell in _fluvialDrainageGraph that has real fluid voxels in _voxelWorld.
        if (_fluvialDrainageGraph != null)
        {
            const int graphOriginX = -256;
            const int graphOriginZ = -256;
            int minWx = Math.Max(graphOriginX, shelterX - 96);
            int maxWx = Math.Min(graphOriginX + _fluvialDrainageGraph.Width - 1, shelterX + 96);
            int minWz = Math.Max(graphOriginZ, shelterZ - 96);
            int maxWz = Math.Min(graphOriginZ + _fluvialDrainageGraph.Length - 1, shelterZ + 96);
            int bestDistSq = int.MaxValue;

            for (int wz = minWz; wz <= maxWz; wz += 2)
            {
                int gz = wz - graphOriginZ;
                for (int wx = minWx; wx <= maxWx; wx += 2)
                {
                    int gx = wx - graphOriginX;
                    ref readonly var cell = ref _fluvialDrainageGraph.GetCell(gx, gz);
                    if (!cell.IsRiver && !cell.IsLake) continue;

                    int dx = wx - shelterX;
                    int dz = wz - shelterZ;
                    int distSq = dx * dx + dz * dz;
                    if (distSq >= bestDistSq) continue;

                    int waterY = (int)MathF.Floor(cell.WaterSurfaceElevation);
                    for (int dy = 2; dy >= -3; dy--)
                    {
                        if (_voxelWorld.GetVoxel(wx, waterY + dy, wz).IsFluid)
                        {
                            anchorX = wx;
                            anchorY = waterY + dy;
                            anchorZ = wz;
                            bestDistSq = distSq;
                            found = true;
                            break;
                        }
                    }
                }
            }
        }

        // 2. Otherwise scan loaded VoxelWorld columns around the shelter (sea level / springs / flume).
        if (!found)
        {
            int minY = Math.Max(2, shelterY - 16);
            int maxY = Math.Max(shelterY + 12, (int)MacroGeometryVolumeGenerator.SeaLevelElevation + 4);
            int bestDistSq = int.MaxValue;

            for (int dz = -32; dz <= 32; dz += 2)
            {
                int wz = shelterZ + dz;
                for (int dx = -32; dx <= 32; dx += 2)
                {
                    int distSq = dx * dx + dz * dz;
                    if (distSq >= bestDistSq) continue;

                    int wx = shelterX + dx;
                    for (int wy = maxY; wy >= minY; wy--)
                    {
                        if (_voxelWorld.GetVoxel(wx, wy, wz).IsFluid)
                        {
                            anchorX = wx;
                            anchorY = wy;
                            anchorZ = wz;
                            bestDistSq = distSq;
                            found = true;
                            break;
                        }
                    }
                }
            }
        }

        // 3. Fallback to nearest drainage channel anywhere in the 512x512 graph, else shelter flume channel.
        if (!found && _fluvialDrainageGraph != null)
        {
            const int graphOriginX = -256;
            const int graphOriginZ = -256;
            int bestDistSq = int.MaxValue;

            for (int gz = 0; gz < _fluvialDrainageGraph.Length; gz += 4)
            {
                int wz = graphOriginZ + gz;
                for (int gx = 0; gx < _fluvialDrainageGraph.Width; gx += 4)
                {
                    ref readonly var cell = ref _fluvialDrainageGraph.GetCell(gx, gz);
                    if (!cell.IsRiver && !cell.IsLake) continue;

                    int wx = graphOriginX + gx;
                    int dx = wx - shelterX;
                    int dz = wz - shelterZ;
                    int distSq = dx * dx + dz * dz;
                    if (distSq < bestDistSq)
                    {
                        anchorX = wx;
                        anchorY = (int)MathF.Floor(cell.WaterSurfaceElevation);
                        anchorZ = wz;
                        bestDistSq = distSq;
                        found = true;
                    }
                }
            }
        }

        _fluvialDefaultOriginX = anchorX - (_fluvialHydrologyEngine.DimX / 2);
        _fluvialDefaultOriginY = Math.Max(0, anchorY - 2);
        _fluvialDefaultOriginZ = anchorZ - (_fluvialHydrologyEngine.DimZ / 2);
        _fluvialSampleOriginX = _fluvialDefaultOriginX;
        _fluvialSampleOriginY = _fluvialDefaultOriginY;
        _fluvialSampleOriginZ = _fluvialDefaultOriginZ;

        SampleVoxelWorldIntoFluvialGrid(
            _fluvialSampleOriginX,
            _fluvialSampleOriginY,
            _fluvialSampleOriginZ,
            preserveDynamicState: false,
            out int wheelLx,
            out int wheelLy,
            out int wheelLz);

        if (_fluvialHydrologyEngine.WaterwheelCount == 0)
        {
            _fluvialHydrologyEngine.AddWaterwheel(
                new MechanicalWaterwheel(
                    new SVector3(wheelLx + 0.5f, wheelLy + 0.8f, wheelLz + 0.5f),
                    radius: 1.5f,
                    width: 0.8f));
        }

        _fluvialSlurryTelemetry = default;
        _fluvialGridInitialized = true;
        StepFluvialHydrologyFromWorld(microTick: 0, dtSeconds: FluvialHydrologyEngine.DeltaTime, allowHeroFollow: false);
    }

    /// <summary>
    /// Zero-allocation helper sampling real <see cref="VoxelWorld"/> terrain/fluid cells and
    /// <see cref="HydrologicalDrainageGraph"/> runoff slopes into <see cref="_fluvialHydrologyEngine"/>.
    /// </summary>
    private void SampleVoxelWorldIntoFluvialGrid(
        int originX,
        int originY,
        int originZ,
        bool preserveDynamicState,
        out int bestWheelX,
        out int bestWheelY,
        out int bestWheelZ)
    {
        int dimX = _fluvialHydrologyEngine.DimX;
        int dimY = _fluvialHydrologyEngine.DimY;
        int dimZ = _fluvialHydrologyEngine.DimZ;
        bestWheelX = dimX / 2;
        bestWheelY = 2;
        bestWheelZ = dimZ / 2;
        float bestWaterScore = -1.0f;

        bool flumeActive = _flumeEngineState.IsBladeLifted != 0;
        float flumeFlowSpeed = flumeActive && _flumeSegments.Length > 1
            ? MathF.Max(0.4f, _flumeSegments[1].FlowVelocityMetersPerSecond)
            : 0.0f;

        for (int lz = 0; lz < dimZ; lz++)
        {
            int wz = originZ + lz;
            for (int lx = 0; lx < dimX; lx++)
            {
                int wx = originX + lx;

                float colVx = 0.0f;
                float colVz = 0.0f;
                float colAccumFlow = 1.0f;
                bool isDrainageChannel = false;

                if (_fluvialDrainageGraph != null)
                {
                    int gx = wx + 256;
                    int gz = wz + 256;
                    if (gx >= 0 && gx < _fluvialDrainageGraph.Width && gz >= 0 && gz < _fluvialDrainageGraph.Length)
                    {
                        ref readonly var dCell = ref _fluvialDrainageGraph.GetCell(gx, gz);
                        colAccumFlow = dCell.AccumulatedFlow;
                        isDrainageChannel = dCell.IsRiver || dCell.IsLake;

                        if (dCell.DownhillIndex >= 0)
                        {
                            (int dx, int dz) = _fluvialDrainageGraph.FromIndex(dCell.DownhillIndex);
                            float dirX = dx - gx;
                            float dirZ = dz - gz;
                            float len = MathF.Sqrt(dirX * dirX + dirZ * dirZ);
                            if (len > 0.001f)
                            {
                                dirX /= len;
                                dirZ /= len;
                            }
                            float speed = Math.Clamp(0.45f + MathF.Sqrt(MathF.Max(1.0f, colAccumFlow)) * 0.12f + dCell.SlopeGradient * 1.4f, 0.35f, 3.2f);
                            colVx = dirX * speed;
                            colVz = dirZ * speed;
                        }
                    }
                }

                for (int ly = 0; ly < dimY; ly++)
                {
                    int wy = originY + ly;
                    var v = _voxelWorld.GetVoxel(wx, wy, wz);

                    if (v.IsFluid)
                    {
                        byte depth = v.FluidVolume > 0 ? v.FluidVolume : (byte)200;
                        float vx = colVx;
                        float vz = colVz;

                        if (MathF.Abs(vx) < 0.05f && MathF.Abs(vz) < 0.05f)
                        {
                            var east = _voxelWorld.GetVoxel(wx + 1, wy, wz);
                            var west = _voxelWorld.GetVoxel(wx - 1, wy, wz);
                            var south = _voxelWorld.GetVoxel(wx, wy, wz + 1);
                            var north = _voxelWorld.GetVoxel(wx, wy, wz - 1);
                            float eastD = east.IsFluid ? (east.FluidVolume > 0 ? east.FluidVolume : 200) / 255.0f : 0.0f;
                            float westD = west.IsFluid ? (west.FluidVolume > 0 ? west.FluidVolume : 200) / 255.0f : 0.0f;
                            float southD = south.IsFluid ? (south.FluidVolume > 0 ? south.FluidVolume : 200) / 255.0f : 0.0f;
                            float northD = north.IsFluid ? (north.FluidVolume > 0 ? north.FluidVolume : 200) / 255.0f : 0.0f;
                            vx = (westD - eastD) * 1.6f;
                            vz = (northD - southD) * 1.6f;

                            if (flumeActive &&
                                MathF.Abs(wx - (_shelterCenterPos.X - 7.0f)) <= 4.0f &&
                                MathF.Abs(wz - (_shelterCenterPos.Z + 4.0f)) <= 2.0f)
                            {
                                vx = -flumeFlowSpeed;
                                vz = MathF.Abs(vz) > 0.1f ? vz : flumeFlowSpeed * 0.35f;
                            }
                        }

                        byte silt = (byte)Math.Clamp((int)(24.0f + colAccumFlow * 0.5f), 16, 180);
                        if (preserveDynamicState)
                        {
                            ref readonly var existing = ref _fluvialHydrologyEngine.GetVoxel(lx, ly, lz);
                            if (existing.IsWater && existing.FluidDepthByte > 0)
                            {
                                silt = existing.SuspendedSiltByte;
                                vx = existing.VelocityX * 0.7f + vx * 0.3f;
                                vz = existing.VelocityZ * 0.7f + vz * 0.3f;
                            }
                        }

                        _fluvialHydrologyEngine.SetVoxel(lx, ly, lz, new FluvialVoxelState(
                            (ushort)v.Material,
                            fluidDepth: depth,
                            suspendedSilt: silt,
                            bedGravel: 0,
                            bedSilt: 0,
                            isWater: true,
                            vx: vx,
                            vz: vz));

                        float score = (depth / 255.0f) + MathF.Sqrt(vx * vx + vz * vz) * 0.5f;
                        if (score > bestWaterScore)
                        {
                            bestWaterScore = score;
                            bestWheelX = lx;
                            bestWheelY = ly;
                            bestWheelZ = lz;
                        }
                    }
                    else if (v.IsSolid)
                    {
                        bool hasFluidAbove = _voxelWorld.GetVoxel(wx, wy + 1, wz).IsFluid;
                        bool isBed = hasFluidAbove || isDrainageChannel;
                        byte gravel = v.Sliders.AggregateGravelByte;
                        byte bedSilt = (byte)Math.Clamp(v.CustomData.MudSiltLevel * 48 + (isBed ? 40 : 0), 0, 255);

                        if (preserveDynamicState)
                        {
                            ref readonly var existing = ref _fluvialHydrologyEngine.GetVoxel(lx, ly, lz);
                            if (existing.IsSolid && existing.MaterialCode == (ushort)v.Material)
                            {
                                gravel = existing.BedGravelByte;
                                bedSilt = existing.BedSiltDepositByte;
                            }
                        }

                        _fluvialHydrologyEngine.SetVoxel(lx, ly, lz, new FluvialVoxelState(
                            (ushort)v.Material,
                            fluidDepth: 0,
                            suspendedSilt: 0,
                            bedGravel: gravel,
                            bedSilt: bedSilt,
                            isSolid: true,
                            isRiverbed: isBed));
                    }
                    else
                    {
                        _fluvialHydrologyEngine.SetVoxel(lx, ly, lz, new FluvialVoxelState(
                            (ushort)MaterialId.None,
                            fluidDepth: 0));
                    }
                }
            }
        }
    }

    /// <summary>
    /// Steps the 60 Hz fluvial hydrology lattice on the simulation worker using real
    /// <see cref="VoxelWorld"/> cells around Hero (when in/near fluid) or the drainage channel,
    /// and couples hydraulic flow, silt, and <see cref="MechanicalWaterwheel"/> torque into
    /// <see cref="_fluvialSlurrySample"/> and F3 telemetry (0B steady-state GC).
    /// </summary>
    private void StepFluvialHydrologyFromWorld(ulong microTick, float dtSeconds, bool allowHeroFollow)
    {
        if (!_fluvialGridInitialized || _voxelWorld == null) return;

        int targetOriginX = _fluvialDefaultOriginX;
        int targetOriginY = _fluvialDefaultOriginY;
        int targetOriginZ = _fluvialDefaultOriginZ;

        if (allowHeroFollow)
        {
            var heroPos = _heroKinematicBody.Position;
            int hx = (int)MathF.Floor(heroPos.X);
            int hy = (int)MathF.Floor(heroPos.Y);
            int hz = (int)MathF.Floor(heroPos.Z);
            bool foundHeroFluid = false;

            for (int dy = -1; dy <= 1 && !foundHeroFluid; dy++)
            {
                for (int dz = -1; dz <= 1 && !foundHeroFluid; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (_voxelWorld.GetVoxel(hx + dx, hy + dy, hz + dz).IsFluid)
                        {
                            targetOriginX = (hx + dx) - (_fluvialHydrologyEngine.DimX / 2);
                            targetOriginY = Math.Max(0, (hy + dy) - 2);
                            targetOriginZ = (hz + dz) - (_fluvialHydrologyEngine.DimZ / 2);
                            foundHeroFluid = true;
                            break;
                        }
                    }
                }
            }
        }

        bool originMoved = targetOriginX != _fluvialSampleOriginX ||
                           targetOriginY != _fluvialSampleOriginY ||
                           targetOriginZ != _fluvialSampleOriginZ;

        if (originMoved || (microTick > 0 && microTick % 6 == 0))
        {
            _fluvialSampleOriginX = targetOriginX;
            _fluvialSampleOriginY = targetOriginY;
            _fluvialSampleOriginZ = targetOriginZ;

            SampleVoxelWorldIntoFluvialGrid(
                targetOriginX,
                targetOriginY,
                targetOriginZ,
                preserveDynamicState: !originMoved,
                out int wheelLx,
                out int wheelLy,
                out int wheelLz);

            if (_fluvialHydrologyEngine.WaterwheelCount > 0)
            {
                ref var wheel = ref _fluvialHydrologyEngine.GetWaterwheel(0);
                wheel.Position = new SVector3(wheelLx + 0.5f, wheelLy + 0.8f, wheelLz + 0.5f);
            }
        }

        _fluvialHydrologyEngine.StepSimulationTick(microTick);

        int dimX = _fluvialHydrologyEngine.DimX;
        int dimY = _fluvialHydrologyEngine.DimY;
        int dimZ = _fluvialHydrologyEngine.DimZ;
        int waterCount = 0;
        int depositionFanCells = 0;
        float sumSpeed = 0.0f;
        float sumDepth = 0.0f;
        float sumSilt = 0.0f;
        float sumBedY = 0.0f;

        for (int ly = 0; ly < dimY; ly++)
        {
            for (int lz = 0; lz < dimZ; lz++)
            {
                for (int lx = 0; lx < dimX; lx++)
                {
                    ref readonly var cell = ref _fluvialHydrologyEngine.GetVoxel(lx, ly, lz);
                    if (cell.IsWater && cell.FluidDepthByte > 0)
                    {
                        waterCount++;
                        float speed = MathF.Sqrt((cell.VelocityX * cell.VelocityX) + (cell.VelocityZ * cell.VelocityZ));
                        sumSpeed += speed;
                        sumDepth += cell.FluidDepth;
                        sumSilt += cell.SuspendedSilt;
                        sumBedY += _fluvialSampleOriginY + ly;
                    }
                    else if (cell.IsRiverbed && cell.BedSiltDepositByte > 16)
                    {
                        depositionFanCells++;
                    }
                }
            }
        }

        SlurryCellState sample = _fluvialSlurrySample;
        if (waterCount > 0)
        {
            float invCount = 1.0f / waterCount;
            sample.FluidVolumeMeters3 = sumDepth * invCount;
            sample.FlowVelocityMps = sumSpeed * invCount;
            sample.SuspendedSiltMassKg = MathF.Max(0.25f, (sumSilt * invCount) * 40.0f);
            sample.BedrockElevationMeters = sumBedY * invCount;
            sample.IsSaturated = 1;
        }
        else
        {
            sample.FluidVolumeMeters3 = 0.0f;
            sample.FlowVelocityMps = 0.0f;
            sample.IsSaturated = 0;
        }

        FluidSlurryErosionEngine.StepCellErosionDeposition(
            ref sample,
            particleRadiusMeters: 0.00003f,
            dtSeconds: dtSeconds,
            out float deltaEroded,
            out float deltaDeposited);

        _fluvialSlurrySample = sample;
        _fluvialSlurryTelemetry.TotalErodedMassKg += deltaEroded;
        _fluvialSlurryTelemetry.TotalDepositedMassKg += deltaDeposited;
        _fluvialSlurryTelemetry.MeanViscosityPaS = sample.DynamicViscosityPaS;
        _fluvialSlurryTelemetry.ActiveFlowCellCount = (ushort)Math.Min(ushort.MaxValue, waterCount);
        _fluvialSlurryTelemetry.DepositionFanCount = (ushort)Math.Min(ushort.MaxValue, depositionFanCells);
        float suspensionRatio = sample.FluidVolumeMeters3 > 0.01f
            ? sample.SuspendedSiltMassKg / (sample.FluidVolumeMeters3 * 1000.0f)
            : 0.0f;
        if (suspensionRatio > _fluvialSlurryTelemetry.PeakSuspensionRatio)
        {
            _fluvialSlurryTelemetry.PeakSuspensionRatio = suspensionRatio;
        }
    }
}
