using Godot;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structures;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The simulation worker thread: the 60 Hz tick loop that steps all Core engines and publishes the render snapshot.
/// </summary>
public partial class MainWorld
{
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
        if (loadCoord.Y == 4)
        {
            using var stamp = _voxelWorld.BeginStructureStamp();
            ProceduralStructurePlacer.TryGenerateStructureAt(_voxelWorld, _stratigraphy, _config.Seed, loadCoord.X, loadCoord.Z);

            int columnX = (loadCoord.X * VoxelChunk.SizeX) + 8;
            int columnZ = (loadCoord.Z * VoxelChunk.SizeZ) + 8;
            int surfY = _stratigraphy.GetSurfaceElevation(columnX, columnZ);
            var biome = ContinuousBiomeBlender.GetBiomeAt(_config.Seed, columnX, columnZ);
            if (!IsNearMerchantStore(columnX, columnZ)) ProceduralTreeGrowthEngine.TryGenerateBiomeVegetationAt(_voxelWorld, _config.Seed, columnX, surfY, columnZ, biome);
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
            var activeCaveIns = new List<DfCaveInEvent>();
            int generationThreads = _streamingSettings.GenerationThreads;
            using var generationPool = generationThreads > 1
                ? new ChunkGenerationPool(_voxelWorld, generationThreads, capacity: generationThreads * 8,
                    chunk => VoxelWorld.PopulateChunkTerrain(chunk, _stratigraphy, _cavernGen, _macroGeometryGen, _fluvialDrainageGraph, -256, -256))
                : null;
            var caveInEvents = new DfCaveInEvent[32];

            while (!token.IsCancellationRequested && await timer.WaitForNextTickAsync(token))
            {
                _simWorkerThreadId = System.Environment.CurrentManagedThreadId;
                if (_teleportPrewarm.TryTake(out long prewarmRequest))
                {
                    ServiceTeleportPrewarmOnWorker(prewarmRequest);
                }

                if (_isPaused)
                {
                    ServiceHeroInventoryOnWorker(); // backpack actions need no simulation time; nothing else steps while paused
                    continue;
                }

                microTick++;
                _currentSimMicroTick = (uint)microTick;
                activeCaveIns.Clear();
                long tickStart = BeginWorkerTick(); // worker profiler (--log-frame-sections)
                long wt = tickStart;

                // 0. Thread-Safe Infinite Chunk Streaming on Simulation Worker Thread (30Hz Frequency-Tiered, MED-02 mitigation)
                if (_streamer != null && microTick % 2 == 0)
                {
                    int heroCellX = (int)MathF.Floor(_heroKinematicBody.Position.X);
                    int heroCellZ = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                    int heroSurfY = _stratigraphy.GetSurfaceElevation(heroCellX, heroCellZ);
                    bool isHeroUnderground = _heroKinematicBody.Position.Y < (heroSurfY - 6.0f);

                    int minBandY = -6;
                    int maxBandY = 14;
                    if (isHeroUnderground)
                    {
                        int playerChunkY = (int)MathF.Floor(_heroKinematicBody.Position.Y / 16.0f);
                        minBandY = Math.Max(-6, playerChunkY - 4);
                        maxBandY = Math.Min((int)MathF.Floor((heroSurfY - 4.0f) / 16.0f) - 1, playerChunkY + 4);
                        if (maxBandY < minBandY) maxBandY = minBandY;
                    }

                    var previousCenter = _streamer.CurrentCenter;
                    _streamer.UpdateCenter(_streamingCenterChunkX, _streamingCenterChunkY, _streamingCenterChunkZ, minChunkY: minBandY, maxChunkY: maxBandY);
                    if (_voxelWorld.DeferredDirtyCount > 0 && !_streamer.CurrentCenter.Equals(previousCenter)) RequestRemesh(RemeshWriter.StreamingCenterMove); // a moved center can free deferred chunks

                    int unloadsThisTick = 0;
                    int maxUnloads = _streamingSettings.ChunkUnloadsPerTick;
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
                    int maxLoads = _streamingSettings.ChunkLoadsPerTick;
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
                                _needsRemesh = true;
                                _accumulatedMiningDamage.Remove(key);
                                TriggerGranularAvalancheFromMining(edit.X, edit.Y, edit.Z, targetVoxel.Material);
                                TriggerVolumetricAcousticImpulse(edit.X, edit.Y, edit.Z, targetVoxel.Material);
                                TriggerStructuralCrackPropagation(edit.X, edit.Y, edit.Z, StrikerGeometry.CreatePickaxe());
                                EvaluateCantileverCeilingSafety(edit.X, edit.Y, edit.Z);
                                bool breachedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifyVoxelMined(_hydrologyEngine, edit.X, edit.Y, edit.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                                bool breachedLocal = SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, edit.X, edit.Y, edit.Z, out float breachKPa);
                                bool breachedFluid = breachedHydrology || breachedLocal;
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
                            _accumulatedMiningDamage.Remove(key);
                            _microBrickPool.RemoveBrick(edit.X, edit.Y, edit.Z);
                            _detonateEngine.EmitTerrainMicroDebris(
                                new System.Numerics.Vector3(edit.X + 0.5f, edit.Y + 0.5f, edit.Z + 0.5f),
                                new System.Numerics.Vector3(0f, 1.8f, 0f),
                                minedMaterial,
                                16);
                            bool breachedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifyVoxelMined(_hydrologyEngine, edit.X, edit.Y, edit.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                            bool breachedLocal = SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, edit.X, edit.Y, edit.Z, out float breachKPa);
                            bool breachedFluid = breachedHydrology || breachedLocal;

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

                            int caveInCount = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, edit.X, edit.Y, edit.Z, caveInEvents.AsSpan());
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
                                    edit.X, edit.Y, edit.Z,
                                    localHitMeters: new System.Numerics.Vector3(0.5f, 0.55f, 0.5f),
                                    strikeDirection: System.Numerics.Vector3.UnitY,
                                    radiusMeters: carveRadius,
                                    material: minedMaterial,
                                    outDetachedIslands: _detachedIslandScratch.AsSpan(),
                                    out int carvedMicroVoxels,
                                    out int detachedCount,
                                    out _);

                                if (carvedMicroVoxels > 0)
                                {
                                    _detonateEngine.EmitTerrainMicroDebris(
                                        worldCellCenter,
                                        new System.Numerics.Vector3(0f, 1.4f, 0f),
                                        minedMaterial,
                                        Math.Clamp(carvedMicroVoxels / 2, 4, 18));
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

                                TriggerStructuralCrackPropagation(edit.X, edit.Y, edit.Z, in striker);
                                EvaluateCantileverCeilingSafety(edit.X, edit.Y, edit.Z);
                                if (deltaSharpness > 0.0001f)
                                {
                                    _lastMiningFeedback = $"Chipped {minedMaterial} (Stress: {outcome.AppliedShearStressKpa:N0} kPa, Progress: {outcome.ExcavationProgress * 100:F0}%, S={resultingStriker.SharpnessRatio:F3}, -{deltaSharpness:F4} wear)";
                                }
                                else
                                {
                                    _lastMiningFeedback = $"Chipped {minedMaterial} (Stress: {outcome.AppliedShearStressKpa:N0} kPa, Progress: {outcome.ExcavationProgress * 100:F0}%)";
                                }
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
                            bool sealedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifySolidVoxelPlaced(_hydrologyEngine, edit.X, edit.Y, edit.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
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
                            else if (displacedFluid || sealedHydrology)
                            {
                                _lastMiningFeedback = $"Sealed subterranean fluid breach with {edit.Material} at ({edit.X}, {edit.Y}, {edit.Z})! [Hydrology Dam]";
                            }

                            _needsRemesh = true;
                            int caveInCount = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, edit.X, edit.Y, edit.Z, caveInEvents.AsSpan(), scanRadius: 4, scanHeight: 4);
                            for (int i = 0; i < caveInCount; i++)
                            {
                                activeCaveIns.Add(caveInEvents[i]);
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
                StepHumanCastle(microTick);
                wt = MarkWorkerSection(WorkerSection.Castle, wt);
                StepCrab(microTick);
                wt = MarkWorkerSection(WorkerSection.Crab, wt);
                StepSkyIsland(microTick);
                wt = MarkWorkerSection(WorkerSection.SkyIsland, wt);
                ServicePossessionRequestsOnWorker(microTick);

                // 60 Hz Micro-tick continuous RimWorld humanoid simulation (needs, jobs, 3D locomotion, & Architect designations)
                StepColonistMicroTick(microTick, simTick, activeCaveIns, caveInEvents.AsSpan());
                PublishColonistSpeechState(microTick);
                wt = MarkWorkerSection(WorkerSection.Colonists, wt);
                StepTroglodyteMicroTick(microTick);
                StepFaith();
                StepHeroFoodRequests();
                StepHeroTradeRequests();
                StepHeroMarketTrades();
                StepHeroEnchants();
                StepMerchantStoreConstruction(microTick);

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
                    StepHazardCycleFromWeather(simTick, currentHeroBody.Position);
                    ApplyPendingHazardRequest(simTick);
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

                // Asynchronous periodic Narrative Telemetry evaluation (every 300 ticks = 5 seconds)
                if (microTick % 300 == 0 && (microTick - _lastDirectorEvaluationTick) >= 300)
                {
                    _lastDirectorEvaluationTick = microTick;
                    TriggerNarrativeDirectorEvaluation(microTick, simTick);
                }

                // Step Detonate x Teardown Destruction Engine exclusively on Simulation Worker Thread
                // so VoxelWorld removals are 100% thread-safe and trigger immediate chunk remeshing.
                wt = MarkWorkerSection(WorkerSection.WeatherAndNarrative, wt);
                long prevDetonateWorldMut = _detonateEngine.WorldVoxelsMutatedCount;
                while (_pendingBlastShockwaves.TryDequeue(out var blast))
                {
                    _detonateEngine.ApplyBlastShockwave(blast.Origin, blast.PeakOverpressurePa, blast.FireballRadiusM, _voxelWorld);
                }
                var moistureSamplePos = _detonateEngine.IsTornadoActive
                    ? _detonateEngine.TornadoPosition
                    : new System.Numerics.Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z);
                _detonateEngine.StepMicroTick(microTick, _voxelWorld, ComputeAmbientWeatherMoisture01(moistureSamplePos));
                if (_detonateEngine.WorldVoxelsMutatedCount != prevDetonateWorldMut)
                {
                    RequestRemesh(RemeshWriter.Detonate);
                }

                wt = MarkWorkerSection(WorkerSection.Detonate, wt);
                // If user mined, placed voxels, or uncovered new subterranean chunks via Fog of War, remesh dirty chunks
                List<ChunkMeshData>? dirtyMeshes = null;
                if (_needsRemesh)
                {
                    _needsRemesh = false;
                    dirtyMeshes = new List<ChunkMeshData>();
                    int count = _voxelWorld.RemeshDirty(_mesher, dirtyMeshes, _fogOfWar, _streamer);
                    CountRemeshedChunks(count);
                    if (count > 0)
                    {
                        foreach (var m in dirtyMeshes)
                        {
                            _chunkQuadCounts[m.Coord] = m.QuadCount;
                            _chunkTriCounts[m.Coord] = m.TriangleCount;
                            _completedChunkMeshes.Enqueue(m);
                        }
                        int totalQ = 0;
                        int totalT = 0;
                        foreach (var q in _chunkQuadCounts.Values) totalQ += q;
                        foreach (var t in _chunkTriCounts.Values) totalT += t;
                        _totalQuads = totalQ;
                        _totalTriangles = totalT;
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

                var projectedEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle, _weatherEngine, 8, 8);

                // Step Sky Creature Ecology on 60Hz Core Worker Thread & project into DoubleBufferedSnapshot
                _skySnapshotBufIdx ^= 1;
                var skyBuf = _skyCreatureSnapshotBuffers[_skySnapshotBufIdx];
                StepAndCopySkyCreatures(microTick, skyBuf);

                // Wave 2 Recipe 8: Project SIMD ColonistLogisticsEngine transforms & haul states into DoubleBufferedSnapshot (0B GC)
                // The worker is the only thread that steps the logistics engine. The main thread reads the snapshot.
                _colonistLogistics?.StepMicroTick(microTick);
                _colonistSnapshotBufIdx ^= 1;
                var colBuf = _colonistSnapshotBuffers[_colonistSnapshotBufIdx];
                _colonistLogistics?.ProjectRenderStates(colBuf, _stratigraphy);

                _siegeSnapshotBufIdx ^= 1;
                var siegeBuf = _siegeSnapshotBuffers[_siegeSnapshotBufIdx];
                CopySiegeProjectilesToSnapshot(siegeBuf);

                // Publish snapshot atomically
                var updated = new WorldRenderSnapshot(
                    microTickIndex: microTick,
                    simulationTickIndex: simTick,
                    dirtyMeshes: null, // chunk meshes go to the main thread through _completedChunkMeshes only: in the snapshot too, each was uploaded twice
                    pawns: _publishedPawnsScratch,
                    environment: projectedEnv,
                    heroKinematicState: currentHeroBody,
                    caveInEvents: activeCaveIns.Count > 0 ? activeCaveIns.ToArray() : null,
                    heroSubmersionState: _heroSubmersion,
                    skyCreatures: skyBuf,
                    colonists: colBuf,
                    siegeProjectiles: siegeBuf);

                _snapshotBuffer.Publish(updated);
                MarkWorkerSection(WorkerSection.EvolutionAndPublish, wt);
                EndWorkerTick(tickStart);
            }
        }, token);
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
}
