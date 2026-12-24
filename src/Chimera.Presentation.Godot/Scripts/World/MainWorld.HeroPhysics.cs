using Godot;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Micro.Physiology;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using ContinuousKinematicsModifier = Chimera.Core.Physics.ContinuousKinematicsModifier;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Hero physics on the main thread (_PhysicsProcess) and teleport with chunk prewarm.
/// </summary>
public partial class MainWorld
{
    public override void _PhysicsProcess(double delta)
    {
        long t = BeginPhysicsSections();
        if (_isRadialHollowEarthMode)
        {
            StepRadialHollowEarthHeroPhysics();
        }
        // 60 Hz Synchronous Hero Kinematics stepped on Presentation Thread (zero input latency)
        else if (_cameraController != null && _voxelWorld != null && !_isPaused && !_autoCaptureMatrixRelayProof)
        {
            var intent = ApplyProjectGodFollowBotIntent(SkyIslandProofIntent(ElvenProofStairIntent(_cameraController.GetHeroInputIntent())));
            intent = RoutePossessionIntent(intent); // while a creature is possessed, the keys drive it and the Hero steps idle (decks still carry it)
            lock (_heroInputLock)
            {
                if (_mountedSkyCreatureId >= 0 && _mountedSkyCreatureId < _skyCreatureEngine.CreatureCount)
                {
                    var anchor = _skyCreatureEngine.Creatures[_mountedSkyCreatureId].DorsalDeckAnchor;
                    _heroKinematicBody.Position = anchor;
                    _heroKinematicBody.Velocity = SVector3.Zero;
                    _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
                }
                else if (!_teleportPrewarm.IsDone)
                {
                    // The collision chunks at the teleport destination are not loaded yet: the Hero waits in place.
                    _heroKinematicBody.Velocity = SVector3.Zero;
                }
                else if (HeroWaitsForPossessionGround())
                {
                    // A possessed creature flew the chunk streaming away: the ground under the idle Hero is not loaded, it waits in place.
                    _heroKinematicBody.Velocity = SVector3.Zero;
                }
                else if (ReadFateView() is { State: Chimera.Core.Micro.Fantasy.HeroFateState.Spirit } spiritFate)
                {
                    StepSpiritBody(in intent, in spiritFate); // a spirit floats: no gravity, no collision (MainWorld.Afterlife.cs)
                }
                else
                {
                    float carriedMalachorKg = ComputeCarriedMalachorMassKg();
                    // A dying, recovering or dead body does not move; gravity still acts. A spirit in a host walks the host body.
                    var fate = ReadFateView();
                    if (!HeroBodyCanAct(in fate)) intent = default;
                    else if (_fateProofHostWalk != SVector3.Zero) intent = new KinematicInput(new System.Numerics.Vector2(_fateProofHostWalk.X, _fateProofHostWalk.Z), false, false);
                    intent = PrepareHeroTraversalStep(intent); // grapple rope and climbing (MainWorld.Grapple.cs)
                    if (!TryStepHeroOnCrabDeck(in intent) && !TryStepHeroOnSkyIsland(in intent)) AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent, _stratigraphy, carriedMalachorMassKg: carriedMalachorKg, liftMalachorMassKg: ComputeMalachorLiftKg());
                }
                bool groundedOnDetonateBody = _heroKinematicBody.IsGrounded;
                if (_detonateEngine.ResolveHeroCollision(
                        ref _heroKinematicBody.Position,
                        ref _heroKinematicBody.Velocity,
                        ref groundedOnDetonateBody,
                        heroRadius: _heroKinematicBody.HalfExtents.X,
                        heroHeight: _heroKinematicBody.HalfExtents.Y * 2.0f))
                {
                    if (groundedOnDetonateBody)
                        _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
                }
                ApplyHeroBreathingAids();
                _heroSubmersion.StepWithDepth(in _heroKinematicBody, _config.WaterSeaLevelY, _commandLineSliderBank.GetSliderValue(Chimera.Core.MathEngine.SliderId.HydrostaticCrushTolerance));
                StepHeroOceanWaveBuoyancy();

                // Continuous mud drag and emergent footpath wear (ContinuousKinematicsModifier)
                if (_heroKinematicBody.IsGrounded)
                {
                    int gx = (int)MathF.Floor(_heroKinematicBody.Position.X);
                    int gy = (int)MathF.Floor(_heroKinematicBody.Position.Y - 0.1f);
                    int gz = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                    var groundVoxel = _voxelWorld.GetVoxel(gx, gy, gz);
                    if (groundVoxel.IsSolid)
                    {
                        _heroKinematicBody.Velocity = ContinuousKinematicsModifier.ApplyMudMovementDrag(_heroKinematicBody.Velocity, in groundVoxel);
                        if (_heroKinematicBody.Velocity.LengthSquared() > 0.05f)
                        {
                            var worn = ContinuousKinematicsModifier.ApplyFootstepWear(groundVoxel, 0.10f);
                            if (worn.Sliders.FloraTurfGrowthSlider != groundVoxel.Sliders.FloraTurfGrowthSlider)
                            {
                                EnqueueExactVoxelWrite(gx, gy, gz, groundVoxel, worn); // the worker writes it
                            }
                        }
                    }
                }
            }
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);

            if (GroundVibrationPhysicsEngine.TryEvaluateFootstepImpulse(
                    _voxelWorld,
                    _heroKinematicBody.Position,
                    _heroKinematicBody.Velocity,
                    entityMassKg: 75.0f,
                    wasGrounded: _heroWasGrounded,
                    isGrounded: _heroKinematicBody.IsGrounded,
                    entityId: 1UL,
                    tickIndex: _currentSimMicroTick,
                    out var groundPulse))
            {
                _lastHeroGroundPulse = groundPulse;
                EvaluateHeroGranularFootprint(in groundPulse);
                int gx = (int)MathF.Floor(groundPulse.Origin.X) - (int)_shelterCenterPos.X + 8;
                int gy = (int)MathF.Floor(groundPulse.Origin.Y) - (int)_shelterCenterPos.Y + 8;
                int gz = (int)MathF.Floor(groundPulse.Origin.Z) - (int)_shelterCenterPos.Z + 8;
                if (_volumetricAcoustics != null &&
                    gx >= 0 && gx < _volumetricAcoustics.DimX &&
                    gy >= 0 && gy < _volumetricAcoustics.DimY &&
                    gz >= 0 && gz < _volumetricAcoustics.DimZ)
                {
                    _lastSoundSourceGridX = gx;
                    _lastSoundSourceGridY = gy;
                    _lastSoundSourceGridZ = gz;
                    _volumetricAcoustics.InjectImpulse(gx, gy, gz, groundPulse.AmplitudePa * 0.5f);
                }
                if (gx >= 0 && gx < _microSeismicEngine.DimX &&
                    gy >= 0 && gy < _microSeismicEngine.DimY &&
                    gz >= 0 && gz < _microSeismicEngine.DimZ)
                {
                    _microSeismicEngine.InjectMicroSeismicPulse(
                        gx, gy, gz,
                        groundPulse.AmplitudePa,
                        (byte)Math.Clamp((int)groundPulse.FrequencyHz, 1, 255));
                }
            }
            _heroWasGrounded = _heroKinematicBody.IsGrounded;

            // Continuous Holding-to-Mine cadence in Hero First-Person mode
            if (_isHeroMining && _cameraController.Mode == CameraMode.HeroFirstPerson && !_thirdPersonSimBotFollow)
            {
                _heroStrikeCooldownTimer -= (float)delta;
                if (_heroStrikeCooldownTimer <= 0.0f)
                {
                    TryDeliverHeroMiningStrike();
                }
            }
        }
        t = MarkFrameSection(FrameSection.PhysicsHero, t);

        if (!_isPaused)
        {
            _forgeStation.StepSimulation((float)delta);
            _blastFurnaceStation.StepTick((float)delta);
            _alembicStation.StepTick((float)delta);
            GeothermalThermocoupleEngine.StepSimulation(ref _thermocoupleState, (float)delta, 1420.0f, 285.0f);
            AquiferDrainageEngine.StepSluiceGateMechanics(ref _sluiceGateState, _sluiceTargetAperture, 0.5f, (float)delta);

            // Runic Spring Moisture Phase Transduction (Law XI & Classical Thermodynamics)
            var activeHeld = GetActiveHeldSimItemArchetype();
            if (activeHeld == SimItemArchetypeId.RunicSpringBucket && !_heroWaterBucketState.IsFull)
            {
                float relHumidity = 0.75f;
                if (_heroWaterBucketState.StepRunicTransduction(relHumidity, (float)delta, out float manaSpent))
                {
                    _heroManaCurrent = Math.Max(0.0f, _heroManaCurrent - manaSpent * 0.1f);
                }
            }
            AquiferDrainageEngine.StepSiphonAirTrapEquilibrium(ref _siphonTrapState, isSolidRoofIntact: true, 4.5f, (float)delta);
            _flumeEngineState.ApertureFraction = _sluiceGateState.ApertureFraction;
            TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref _flumeEngineState, _flumeSegments, (float)delta);
            if (_flumeEngineState.IsBladeLifted != _lastFlumeBladeLifted)
            {
                _lastFlumeBladeLifted = _flumeEngineState.IsBladeLifted;
                int damX = (int)_shelterCenterPos.X - 5;
                int surfaceY = (int)_shelterCenterPos.Y;
                int damZ = (int)_shelterCenterPos.Z + 4;
                int farmX = (int)_shelterCenterPos.X - 8;
                int farmZ = (int)_shelterCenterPos.Z + 4;
                RequestFlumeVoxelUpdate(damX, surfaceY, damZ, farmX, farmZ); // the worker writes the voxels
            }
            float wheelInflowQ = (_flumeSegments.Length > 1 && _flumeSegments[1].IsActive != 0) ? _flumeSegments[1].VolumetricFlowM3S : 0.0f;
            float wheelImpactV = (_flumeSegments.Length > 1 && _flumeSegments[1].IsActive != 0) ? _flumeSegments[1].FlowVelocityMetersPerSecond : 0.0f;
            OvershotWaterwheelKineticsEngine.StepWaterwheelKinetics(ref _waterwheelState, wheelInflowQ, wheelImpactV, loadTorqueNm: 20.0f, (float)delta);
            _mechanicalPresenter?.UpdateWaterwheelState(_waterwheelState.AngularVelocityRadS, _waterwheelState.DfMechanicalPowerUnits, _waterwheelState.IsOperational != 0);
            CrossbowBallisticEngine.StepCrossbowDevice(ref _heroCrossbow, (float)delta);
            if (_activeCrossbowBolt.IsInFlight)
            {
                CrossbowBallisticEngine.StepBoltSimulation(ref _activeCrossbowBolt, _voxelWorld, (float)delta, out bool hitWall, out var rayHit);
                if (hitWall)
                {
                    _commandChat?.AddLogMessage($"[color=#ffb74d]🎯 Bolt Impact:[/color] Embedded into {rayHit.Voxel.Material} at ({rayHit.VoxelX}, {rayHit.VoxelY}, {rayHit.VoxelZ}) [Depth: {_activeCrossbowBolt.PenetrationDepthMm}mm].");
                }
            }
            MinecartCableHoistPhysicsEngine.StepHoistSimulation(
                in _shelterCableHoist,
                ref _shelterCableHoistState,
                totalCartMassKg: 350.0f,
                trackInclineAngleRad: 0.785398f,
                (float)delta,
                out _shelterCableHoistTelemetry);

            if (_volumetricAcoustics != null)
            {
                _volumetricAcoustics.StepSimulation((float)delta);
                int hx = (int)MathF.Floor(_cameraController?.HeroPosition.X ?? 0);
                int hy = (int)MathF.Floor(_cameraController?.HeroPosition.Y ?? 0);
                int hz = (int)MathF.Floor(_cameraController?.HeroPosition.Z ?? 0);
                int hgx = Math.Clamp(hx - (int)_shelterCenterPos.X + 8, 0, _volumetricAcoustics.DimX - 1);
                int hgy = Math.Clamp(hy - (int)_shelterCenterPos.Y + 8, 0, _volumetricAcoustics.DimY - 1);
                int hgz = Math.Clamp(hz - (int)_shelterCenterPos.Z + 8, 0, _volumetricAcoustics.DimZ - 1);
                _volumetricAcoustics.SampleListener(hgx, hgy, hgz, _lastSoundSourceGridX, _lastSoundSourceGridY, _lastSoundSourceGridZ, out _heroAcousticSample);
            }

            t = MarkFrameSection(FrameSection.PhysicsStations, t);
            CavernReverbImpulseEngine.ComputeReverb(in _shelterReverbSample, out _shelterReverbParams);
            t = MarkFrameSection(FrameSection.PhysicsReverb, t);
            _geothermalGeyserEngine.StepSimulationTick(_currentSimMicroTick);
            t = MarkFrameSection(FrameSection.PhysicsGeyser, t);
            _thermalThermodynamicsEngine.StepSimulationTick(_currentSimMicroTick);
            t = MarkFrameSection(FrameSection.PhysicsThermal, t);
            _universalPhysicsEngine.StepTick((float)delta);
            t = MarkFrameSection(FrameSection.PhysicsUniversal, t);
            _microSeismicEngine.StepSimulationTick(_currentSimMicroTick);
            t = MarkFrameSection(FrameSection.PhysicsSeismic, t);

            // ProceduralKinematics: Spine balance & Leg IK evaluation (0-byte GC alloc)
            Span<KinematicVertebra> heroSpine = stackalloc KinematicVertebra[3];
            heroSpine[0] = new KinematicVertebra { Position = new System.Numerics.Vector3(0, 0.4f, 0), MassKg = 15.0f, LengthMeters = 0.3f };
            heroSpine[1] = new KinematicVertebra { Position = new System.Numerics.Vector3(0, 0.8f, 0), MassKg = 25.0f, LengthMeters = 0.3f };
            heroSpine[2] = new KinematicVertebra { Position = new System.Numerics.Vector3(0, 1.2f, 0), MassKg = 15.0f, LengthMeters = 0.3f };
            System.Numerics.Vector3 lFoot = new(-0.15f, 0f, 0f);
            System.Numerics.Vector3 rFoot = new(0.15f, 0f, 0f);
            VertebralSpineKinematicEngine.EvaluatePosturalBalance(
                heroSpine, lFoot, rFoot, isGrounded: _heroKinematicBody.IsGrounded, out _heroSpineBalance);
            VertebralSpineKinematicEngine.SolveTwoBoneIk(
                rootJoint: new System.Numerics.Vector3(0, 0.9f, 0),
                targetEffector: lFoot,
                poleVector: System.Numerics.Vector3.UnitZ,
                length1: 0.45f,
                length2: 0.45f,
                out _heroLegIkResult);

            _railPhysicsEngine.StepSimulation();
            StochasticAcousticRaytracer.TraceCavernAcoustics(
                soundOrigin: new System.Numerics.Vector3(_lastSoundSourceGridX, 1.0f, _lastSoundSourceGridZ),
                listenerPos: new System.Numerics.Vector3(_cameraController?.HeroPosition.X ?? 0f, _cameraController?.HeroPosition.Y ?? 0f, _cameraController?.HeroPosition.Z ?? 0f),
                listenerForward: System.Numerics.Vector3.UnitZ,
                cavernRadiusMeters: _shelterAcoustics.NearestBoundaryDistanceM > 0.1f ? _shelterAcoustics.NearestBoundaryDistanceM : 15.0f,
                boundaryMaterialAlpha: 0.035f,
                rayCount: 32,
                out _shelterBinauralAcoustics);

            t = MarkFrameSection(FrameSection.PhysicsSpineAndAcoustics, t);

            _heroPharmacokinetics.StepSimulation((float)delta);
            _colonistPharmacokinetics.StepSimulation((float)delta);
            _colonistHealth.StepPharmacokinetics(in _colonistPharmacokinetics, (float)delta);
            if (_colonistNeeds != null)
            {
                SubterraneanPsychologyEngine.ApplyPharmacologicalSuppression(
                    ref _colonistNeeds.SpatialComfort,
                    _colonistPharmacokinetics.ClaustrophobiaSuppression,
                    _colonistPharmacokinetics.WarmthAndCamaraderieMood);
            }

            int heroX = (int)MathF.Floor(_cameraController?.HeroPosition.X ?? 0);
            int heroY = (int)MathF.Floor(_cameraController?.HeroPosition.Y ?? 0);
            int heroZ = (int)MathF.Floor(_cameraController?.HeroPosition.Z ?? 0);
            bool isSheltered = _shelterStorageCrate != null && Math.Abs(heroX - _shelterStorageCrate.VoxelX) <= 6 && Math.Abs(heroZ - _shelterStorageCrate.VoxelZ) <= 6;
            float heroAmbientSpore = SubterraneanSporeInhalationEngine.CalculateAmbientSporeDensity(heroX, heroY, heroZ, isSheltered, isNearSporeTreeOrCrops: false);
            _heroRespiratory.StepSimulation(heroAmbientSpore, (float)delta);

            float colAmbientSpore = SubterraneanSporeInhalationEngine.CalculateAmbientSporeDensity((int)_diningTablePos.X, (int)_diningTablePos.Y, (int)_diningTablePos.Z, isInsideSealedShelter: true, isNearSporeTreeOrCrops: false);
            _colonistRespiratory.StepSimulation(colAmbientSpore, (float)delta);

            // Continuous Hero Mana & Stamina Regeneration ODE
            _heroManaCurrent = Math.Min(_heroManaMax, _heroManaCurrent + 6.0f * (float)delta);
            _heroStaminaCurrent = Math.Min(_heroStaminaMax, _heroStaminaCurrent + 12.0f * (float)delta);
            ApplyEatenHeroFood();
            ApplyTakenTradeOffers();
            StepHeroEnchantingTick();

            if (_orographicWeatherEngine != null)
            {
                lock (_orographicWeatherLock)
                {
                    _orographicWeatherEngine.StepSimulation();
                }
            }

            t = MarkFrameSection(FrameSection.PhysicsDrainageAndBiology, t);
            if (_mountedSkyCreatureId >= 0 && _mountedSkyCreatureId < _skyCreatureEngine.CreatureCount)
            {
                var mv = _cameraController?.GetHeroInputIntent().MoveDirection ?? System.Numerics.Vector2.Zero;
                var intentSky = _cameraController?.GetHeroInputIntent() ?? default;
                float h;
                lock (_skyCreatureSyncLock)
                {
                    h = _skyCreatureEngine.Creatures[_mountedSkyCreatureId].HeadingRad;
                }
                float ch = MathF.Cos(h);
                float sh = MathF.Sin(h);
                _skyThrottleInput = ch * mv.X + sh * mv.Y;
                _skyTurnInput = ch * mv.Y - sh * mv.X;
                _skyClimbInput = (intentSky.Jump ? 1.0f : 0.0f) - (intentSky.Dive ? 1.0f : 0.0f);
            }
            else
            {
                _skyThrottleInput = 0.35f;
                _skyTurnInput = 0.08f;
                _skyClimbInput = 0.0f;
            }

            if (_cavernBiomeTensor != null)
            {
                _currentCavernBiomeBlend = _cavernBiomeTensor.SampleBiomeBlend(heroX, heroY, heroZ);
            }

            // The main thread owns the SimBot harnesses and counts their tick (the worker tick can repeat or jump here).
            _simBotTick++;
            if (_simBotHarness != null && _voxelWorld != null)
            {
                _simBotHarness.StepMicroTick(_simBotTick, _voxelWorld);
            }
            if (_simBotSquadHarnesses.Count > 0 && _voxelWorld != null)
            {
                for (int sb = 0; sb < _simBotSquadHarnesses.Count; sb++)
                {
                    _simBotSquadHarnesses[sb].StepMicroTick(_simBotTick, _voxelWorld);
                }
            }

            if (_voxelWorld != null && _microBrickPool.ActiveBrickCount > 0)
            {
                _microBrickPool.StepFluidMicroSeepage(_voxelWorld, _currentSimMicroTick);
            }
            MarkFrameSection(FrameSection.PhysicsCreaturesAndBots, t);
        }
    }

    private void TeleportHero(Vector3 targetPos)
    {
        BeginTeleportStreamingWatch(targetPos);
        lock (_heroInputLock)
        {
            _heroKinematicBody.Position = new System.Numerics.Vector3(targetPos.X, targetPos.Y, targetPos.Z);
            _heroKinematicBody.Velocity = System.Numerics.Vector3.Zero;
        }
        if (_cameraController != null)
        {
            _cameraController.SetHeroPosition(targetPos);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        _streamingCenterChunkX = (int)MathF.Floor(targetPos.X / 16.0f);
        _streamingCenterChunkY = (int)MathF.Floor(targetPos.Y / 16.0f);
        _streamingCenterChunkZ = (int)MathF.Floor(targetPos.Z / 16.0f);
        _postTeleportBurstTicks = 240;

        // Teleport prewarm (Law IV): load only the collision chunks around the destination, so that the Hero can stand.
        // The chunk streamer loads and meshes the rest. The streamer, the fog of war and the mesher belong to the simulation
        // worker: while the worker runs, the worker does the prewarm. This thread waits at most a slider limit; after that,
        // _PhysicsProcess holds the Hero in place until the prewarm is done.
        bool workerRuns = _simTask != null && !_simTask.IsCompleted;
        if (workerRuns && System.Environment.CurrentManagedThreadId != _simWorkerThreadId)
        {
            _teleportPrewarmTarget = targetPos;
            _teleportPrewarm.Request();
            _teleportPrewarm.Wait(_streamingSettings.TeleportPrewarmMaxFrameWaitMs);
            return;
        }

        PrewarmTeleportDestination(targetPos);
        var teleportDirtyMeshes = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, teleportDirtyMeshes, _fogOfWar);
        for (int i = 0; i < teleportDirtyMeshes.Count; i++)
        {
            if (workerRuns) _completedChunkMeshes.Enqueue(teleportDirtyMeshes[i]);
            else _voxelPresentation.ApplyChunkMesh(teleportDirtyMeshes[i]);
        }
    }

    /// <summary>
    /// Runs a teleport prewarm request from the main thread on the simulation worker. The worker remeshes in the same tick.
    /// If a newer teleport came in during the prewarm, the Hero stays held: the worker serves the newer request next tick.
    /// </summary>
    private void ServiceTeleportPrewarmOnWorker(long request)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            PrewarmTeleportDestination(_teleportPrewarmTarget);
            int centerChunkX = (int)MathF.Floor(_teleportPrewarmTarget.X / 16.0f);
            int centerChunkY = (int)MathF.Floor(_teleportPrewarmTarget.Y / 16.0f);
            int centerChunkZ = (int)MathF.Floor(_teleportPrewarmTarget.Z / 16.0f);
            _streamingCenterChunkX = centerChunkX;
            _streamingCenterChunkY = centerChunkY;
            _streamingCenterChunkZ = centerChunkZ;
            _streamer?.UpdateCenter(centerChunkX, centerChunkY, centerChunkZ, minChunkY: -6, maxChunkY: 24);
            _postTeleportBurstTicks = 240;

            var dirtyMeshes = _workerDirtyMeshesScratch;
            dirtyMeshes.Clear();
            int count = _voxelWorld.RemeshDirty(_mesher, dirtyMeshes, _fogOfWar, _streamer, ChunkMeshDataPool.Shared);
            CountRemeshedChunks(count);
            if (count > 0)
            {
                for (int mi = 0; mi < dirtyMeshes.Count; mi++)
                {
                    var m = dirtyMeshes[mi];
                    _chunkQuadCounts[m.Coord] = m.QuadCount;
                    _chunkTriCounts[m.Coord] = m.TriangleCount;
                    _completedChunkMeshes.Enqueue(m);
                }
                dirtyMeshes.Clear();
            }

            _teleportPrewarmWorkerMs = (int)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000 / System.Diagnostics.Stopwatch.Frequency);
        }
        finally
        {
            _teleportPrewarm.Complete(request);
        }
        RequestRemesh(RemeshWriter.ChunkStreaming);
    }

    /// <summary>Generates and discovers the collision chunks and immediate surface ground around a teleport destination. One thread at a time.</summary>
    private void PrewarmTeleportDestination(Vector3 targetPos)
    {
        int centerChunkX = (int)MathF.Floor(targetPos.X / 16.0f);
        int centerChunkY = (int)MathF.Floor(targetPos.Y / 16.0f);
        int centerChunkZ = (int)MathF.Floor(targetPos.Z / 16.0f);
        int r = _streamingSettings.TeleportPrewarmRadiusChunks;

        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    var coord = new ChunkCoord(centerChunkX + dx, centerChunkY + dy, centerChunkZ + dz);
                    if (!_streamer.IsChunkLoaded(coord))
                    {
                        _voxelWorld.GenerateSingleChunk(_stratigraphy, _cavernGen, coord, _macroGeometryGen, _fluvialDrainageGraph, -256, -256);
                        _streamer.MarkChunkLoaded(coord);
                    }
                    if (coord.Y >= -1)
                    {
                        _fogOfWar.SeedSurfaceVisibilityForChunk(coord, _stratigraphy);
                    }
                    else
                    {
                        _fogOfWar.SeedCavernVisibilityForChunk(coord, _voxelWorld);
                    }
                }

                // Also prewarm the immediate ground surface band beneath the destination (critical when teleporting onto tall trees/cliffs).
                int colX = ((centerChunkX + dx) * VoxelChunk.SizeX) + 8;
                int colZ = ((centerChunkZ + dz) * VoxelChunk.SizeZ) + 8;
                int surfCy = _stratigraphy.GetSurfaceElevation(colX, colZ) >> 4;
                for (int sy = surfCy - 1; sy <= surfCy + 1; sy++)
                {
                    var surfCoord = new ChunkCoord(centerChunkX + dx, sy, centerChunkZ + dz);
                    if (!_streamer.IsChunkLoaded(surfCoord))
                    {
                        _voxelWorld.GenerateSingleChunk(_stratigraphy, _cavernGen, surfCoord, _macroGeometryGen, _fluvialDrainageGraph, -256, -256);
                        FinishStreamedChunkLoad(surfCoord);
                    }
                }
            }
        }

        _fogOfWar.SetHeroSight((int)MathF.Floor(targetPos.X), (int)MathF.Floor(targetPos.Y) + 1, (int)MathF.Floor(targetPos.Z), radius: 36);
        _fogOfWar.UpdateLineOfSight();
    }
}
