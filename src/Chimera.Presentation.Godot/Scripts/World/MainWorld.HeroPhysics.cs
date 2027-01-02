using Godot;
using Chimera.Core.Combat;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Physiology;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using ContinuousKinematicsModifier = Chimera.Core.Physics.ContinuousKinematicsModifier;
using SQuat = System.Numerics.Quaternion;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Hero physics on the main thread (_PhysicsProcess) and teleport with chunk prewarm.
/// </summary>
public partial class MainWorld
{
    private bool _heroGroundedOnExternalPlatform;
    public override void _PhysicsProcess(double delta)
    {
        long t = BeginPhysicsSections();
        StepOverworldHollowPortalBridge();
        if (IsRadialHollowEarthActive)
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
                    if (_heroGroundedOnExternalPlatform)
                    {
                        _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
                    }
                    // [Ctrl] Crouch: lower collider HalfExtents.Y to 0.55m; check headroom before standing back up
                    float standHalfY = CameraController.PlayerHeight * 0.5f;
                    if (_cameraController.IsCrouching && !_heroSubmersion.IsSubmerged)
                    {
                        _heroKinematicBody.HalfExtents = new SVector3(_heroKinematicBody.HalfExtents.X, 0.55f, _heroKinematicBody.HalfExtents.Z);
                    }
                    else if (_heroKinematicBody.HalfExtents.Y < standHalfY - 0.05f)
                    {
                        int hx = (int)MathF.Floor(_heroKinematicBody.Position.X);
                        int hy = (int)MathF.Floor(_heroKinematicBody.Position.Y + 1.55f);
                        int hz = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                        if (!_voxelWorld.GetVoxel(hx, hy, hz).IsSolid)
                        {
                            _heroKinematicBody.HalfExtents = new SVector3(_heroKinematicBody.HalfExtents.X, standHalfY, _heroKinematicBody.HalfExtents.Z);
                        }
                    }
                    if (_heroSteeringCrab)
                    {
                        SteerCrabFromRider(in intent);
                        intent = new KinematicInput(
                            System.Numerics.Vector2.Zero,
                            jump: false,
                            dive: intent.Dive,
                            moveSpeed: 0f,
                            jumpVelocity: intent.JumpVelocity,
                            gravity: intent.Gravity,
                            terminalVelocity: intent.TerminalVelocity);
                    }
                    if (!TryStepHeroOnCrabDeck(in intent) &&
                        !TryStepHeroOnSkyIsland(in intent) &&
                        !TryStepHeroInHollowEarthDimension(in intent, ref _heroKinematicBody) &&
                        !TryStepHeroInGraduatedProvingGrounds(in intent, ref _heroKinematicBody) &&
                        !TryStepHeroInManaBossArena(in intent, ref _heroKinematicBody))
                    {
                        intent = FilterOverworldHeroSuperJumpStep(in intent, ref _heroKinematicBody, (float)delta);
                        AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent, _stratigraphy, carriedMalachorMassKg: carriedMalachorKg, liftMalachorMassKg: ComputeMalachorLiftKg());
                    }
                    ResolveHeroPlatformAndEntityCollisions(in fate);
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

            float heroYaw = _cameraController.HeroYaw;
            SVector3 heroForward = new(-MathF.Sin(heroYaw), 0.0f, -MathF.Cos(heroYaw));
            SVector3 heroRight = new(MathF.Cos(heroYaw), 0.0f, -MathF.Sin(heroYaw));
            float heroEyeHeight = _cameraController.IsCrouching ? 0.85f : CameraController.PlayerEyeHeight;
            StepEmbodiedHeroCore(
                _voxelWorld,
                _heroKinematicBody.Position,
                heroForward,
                heroRight,
                _heroKinematicBody.Velocity,
                heroEyeHeight,
                (ulong)_currentSimMicroTick);
            StepElementalMagicCore(_voxelWorld, _heroKinematicBody.Position, (ulong)_currentSimMicroTick);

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
                _simBotMemorySidecar.ObserveTick(_config.SeedString, "simbot_lead", _simBotTick, _simBotHarness);
            }
            if (_simBotSquadHarnesses.Count > 0 && _voxelWorld != null)
            {
                for (int sb = 0; sb < _simBotSquadHarnesses.Count; sb++)
                {
                    _simBotSquadHarnesses[sb].StepMicroTick(_simBotTick, _voxelWorld);
                    _simBotMemorySidecar.ObserveTick(_config.SeedString, $"simbot_{sb}", _simBotTick, _simBotSquadHarnesses[sb]);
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

    /// <summary>
    /// 0-byte steady-state GC separation pass after <see cref="AabbVoxelCollider.Step"/>:
    /// resolves Hero standing/walking on Phase E2 Giant Crab carapace &amp; unmounted SkyLeviathan dorsal decks,
    /// Hollow Earth <see cref="HollowEarthDimensionEngine.DimensionWorld"/> + diamond ecology entities when inside bounds,
    /// and horizontal capsule push-out against living creatures, colonists, Forgotten Beasts, builders, and merchants.
    /// </summary>
    private void ResolveHeroPlatformAndEntityCollisions(in FateView fate)
    {
        _heroGroundedOnExternalPlatform = false;

        // 1. Phase E2 Mobile Giant Crab carapace platform (can stand/walk on it)
        if (TryGetPhaseECrabCarapaceBounds(out SVector3 crabCenter, out SQuat crabOrient, out SVector3 crabHalfExtents, out SVector3 crabVel))
        {
            ResolveHeroObbPlatformCollision(crabCenter, crabOrient, crabHalfExtents, crabVel, stepUpHeight: 0.65f);
        }

        // 2. Unmounted SkyLeviathan dorsal decks (can stand/walk on them)
        if (_skyCreaturePresenter != null && _mountedSkyCreatureId < 0)
        {
            int leviCount = _skyCreaturePresenter.LeviathanDeckCount;
            for (int i = 0; i < leviCount; i++)
            {
                if (_skyCreaturePresenter.TryGetLeviathanDeckBounds(i, out var deck) && deck.IsRiderMounted == 0)
                {
                    ResolveHeroObbPlatformCollision(deck.CenterWorld, deck.Orientation, deck.HalfExtents, deck.Velocity, stepUpHeight: 0.85f);
                }
            }
        }

        // 3. HollowEarthDimension (DimensionWorld + diamond ecology entities when Hero is within dimension bounds)
        if (_hollowDimInitialized && _hollowDimSnapshotBuffer != null)
        {
            HollowEarthDimSnapshotFrame dimSnap = _hollowDimSnapshotBuffer.Current;
            if (dimSnap.Initialized)
            {
                SVector3 dimAnchor = new(
                    _shelterCenterPos.X + HollowDimPresentationAnchorOffset.X,
                    _shelterCenterPos.Y + HollowDimPresentationAnchorOffset.Y,
                    _shelterCenterPos.Z + HollowDimPresentationAnchorOffset.Z);
                SVector3 localFeet = _heroKinematicBody.Position - dimAnchor;
                int half = _hollowDimensionEngine.Config.HalfExtentVoxels;
                bool inDimBounds = MathF.Abs(localFeet.X) <= half + 0.5f
                    && MathF.Abs(localFeet.Z) <= half + 0.5f
                    && localFeet.Y >= -1.0f
                    && localFeet.Y <= 48.0f;

                if (inDimBounds)
                {
                    for (int i = 0; i < dimSnap.EntityCount; i++)
                    {
                        ref readonly HollowEarthEcologyEntity ent = ref dimSnap.Entities[i];
                        if (ent.Alive == 0) continue;
                        float s = MathF.Max(0.5f, ent.ScaleMultiplier);
                        float entRadius = (ent.Role == HollowEarthEcologyRole.Predator ? 0.58f : 0.45f) * s;
                        float entHeight = (ent.Role == HollowEarthEcologyRole.Predator ? 1.92f : 1.36f) * s;
                        ResolveHeroHorizontalEntitySeparation(dimAnchor + ent.Position, entRadius, entHeight);
                    }
                }
            }
        }

        // 4. Living creatures, Forgotten Beasts, Thralls, Builder Crew & Colonist Logistics (lock-free snapshots)
        if (_snapshotBuffer != null)
        {
            WorldRenderSnapshot snapshot = _snapshotBuffer.Current;
            var pawns = snapshot.Pawns;
            ulong possessedBuilderId = (fate.State == HeroFateState.Possessing && fate.HostIndex >= 0)
                ? FirstBuilderEntityId + (ulong)fate.HostIndex
                : ulong.MaxValue;

            for (int i = 0; i < pawns.Count; i++)
            {
                PawnRenderState p = pawns[i];
                if (p.EntityId == 0 || p.EntityId == possessedBuilderId) continue;

                float radius;
                float height;
                if (p.EntityId >= 901UL && p.EntityId <= 904UL)
                {
                    radius = Math.Clamp(p.Scale.X * 0.72f, 1.0f, 3.2f);
                    height = Math.Clamp(p.Scale.Y * 1.4f, 1.8f, 5.0f);
                }
                else if (p.IsHumanoid)
                {
                    radius = 0.34f * MathF.Max(0.5f, p.Scale.X);
                    height = 1.75f * MathF.Max(0.5f, p.Scale.Y);
                }
                else
                {
                    radius = Math.Clamp(0.40f * p.Scale.X, 0.25f, 1.25f);
                    height = Math.Clamp(1.10f * p.Scale.Y, 0.60f, 2.50f);
                }

                ResolveHeroHorizontalEntitySeparation(p.Position, radius, height);
            }

            var colonists = snapshot.Colonists;
            for (int i = 0; i < colonists.Count; i++)
            {
                ColonistRenderState col = colonists[i];
                ResolveHeroHorizontalEntitySeparation(col.Position, entityRadius: 0.32f, entityHeight: 1.55f);
            }
        }

        // 5. Market bodies (storekeepers & wandering mages, main-thread owned)
        for (int i = 0; i < _marketBodyCount; i++)
        {
            ref readonly var mb = ref _marketBodies[i];
            ResolveHeroHorizontalEntitySeparation(new SVector3(mb.X, mb.Y, mb.Z), entityRadius: 0.34f, entityHeight: 1.75f);
        }

        // 6. Apex Cavern Ecology (Dropbug, Centipede segments, King Vulture, Scavenger)
        if (_apexEcologyPresenter != null)
        {
            Span<(SVector3 FeetPos, float Radius, float Height)> apexCaps = stackalloc (SVector3, float, float)[24];
            int apexCount = _apexEcologyPresenter.CopyWorldColliderCapsules(apexCaps);
            for (int i = 0; i < apexCount; i++)
            {
                ResolveHeroHorizontalEntitySeparation(apexCaps[i].FeetPos, apexCaps[i].Radius, apexCaps[i].Height);
            }
        }

        // 7. Marine Creatures (snapshot) & unpiloted Ocean Vessel
        if (_snapshotBuffer != null)
        {
            var marine = _snapshotBuffer.Current.MarineCreatures;
            for (int i = 0; i < marine.Count; i++)
            {
                var mc = marine[i];
                float mRad = Math.Clamp(0.65f * mc.Scale, 0.35f, 3.2f);
                ResolveHeroHorizontalEntitySeparation(mc.Position - new SVector3(0f, mRad * 0.5f, 0f), mRad, mRad * 1.5f);
            }
        }

        if (!_oceanVesselEngine.State.IsPiloted)
        {
            var vs = _oceanVesselEngine.State;
            ResolveHeroHorizontalEntitySeparation(vs.Position - new SVector3(0f, 0.6f, 0f), entityRadius: 1.6f, entityHeight: 1.8f);
        }

        // 8. Mana Boss Arena plinths, 8 perimeter monoliths, chrysalis pods & scaled boss bodies
        ResolveManaBossArenaCollisions();

        // 9. CD-5..10 Actors & Platforms (Jail Cell, Criminals, Wyvern, Submarine, Airship)
        TryGetCd5To10CollisionSnapshot(out var cdSnap);
        if (_cdJailCellMesh != null && _cdJailCellMesh.Visible)
        {
            var jp = _cdJailCellMesh.GlobalPosition;
            SVector3 jBase = new(jp.X, jp.Y, jp.Z);
            // 4 corner voxel stone pillars (always solid)
            ResolveHeroObbPlatformCollision(jBase + new SVector3(-1.5f, 1.25f, -1.5f), SQuat.Identity, new SVector3(0.24f, 1.25f, 0.24f), SVector3.Zero, stepUpHeight: 0.35f);
            ResolveHeroObbPlatformCollision(jBase + new SVector3(1.5f, 1.25f, -1.5f), SQuat.Identity, new SVector3(0.24f, 1.25f, 0.24f), SVector3.Zero, stepUpHeight: 0.35f);
            ResolveHeroObbPlatformCollision(jBase + new SVector3(-1.5f, 1.25f, 1.5f), SQuat.Identity, new SVector3(0.24f, 1.25f, 0.24f), SVector3.Zero, stepUpHeight: 0.35f);
            ResolveHeroObbPlatformCollision(jBase + new SVector3(1.5f, 1.25f, 1.5f), SQuat.Identity, new SVector3(0.24f, 1.25f, 0.24f), SVector3.Zero, stepUpHeight: 0.35f);
            // Walkable top lintel frame
            ResolveHeroObbPlatformCollision(jBase + new SVector3(0.0f, 2.40f, 0.0f), SQuat.Identity, new SVector3(1.64f, 0.16f, 1.64f), SVector3.Zero, stepUpHeight: 0.50f);
            // Iron bar walls on -Z, -X, +X when jail perimeter is intact (+Z remains open cell entry)
            if (cdSnap == null || cdSnap.JailWallsIntact)
            {
                ResolveHeroObbPlatformCollision(jBase + new SVector3(0.0f, 1.20f, -1.5f), SQuat.Identity, new SVector3(1.50f, 1.20f, 0.14f), SVector3.Zero, stepUpHeight: 0.25f);
                ResolveHeroObbPlatformCollision(jBase + new SVector3(-1.5f, 1.20f, 0.0f), SQuat.Identity, new SVector3(0.14f, 1.20f, 1.50f), SVector3.Zero, stepUpHeight: 0.25f);
                ResolveHeroObbPlatformCollision(jBase + new SVector3(1.5f, 1.20f, 0.0f), SQuat.Identity, new SVector3(0.14f, 1.20f, 1.50f), SVector3.Zero, stepUpHeight: 0.25f);
            }
        }
        if (cdSnap != null)
        {
            for (int i = 0; i < PickpocketAndJailEngine.MaxCriminals; i++)
            {
                ref readonly var c = ref cdSnap.Criminals[i];
                if (c.Active == 0 || c.State == CriminalCaptureState.Carried) continue;
                float cHeight = c.State == CriminalCaptureState.Hogtied ? 0.65f : 1.75f;
                float cRad = c.State == CriminalCaptureState.Hogtied ? 0.45f : 0.35f;
                ResolveHeroHorizontalEntitySeparation(c.Position, entityRadius: cRad, entityHeight: cHeight);
            }
        }
        else
        {
            for (int i = 0; i < _cdCriminalMeshes.Length; i++)
            {
                var cm = _cdCriminalMeshes[i];
                if (cm != null && cm.Visible)
                {
                    var cp = cm.GlobalPosition;
                    ResolveHeroHorizontalEntitySeparation(new SVector3(cp.X, cp.Y - 0.85f, cp.Z), entityRadius: 0.35f, entityHeight: 1.75f);
                }
            }
        }
        if (_cdWyvernNode != null && _cdWyvernNode.Visible)
        {
            var wp = _cdWyvernNode.GlobalPosition;
            float span = MathF.Max(0.85f, cdSnap != null ? cdSnap.Wyvern.WingspanMeters : 0.85f);
            float bodyScale = Math.Clamp(span * 0.32f, 0.30f, 2.20f);
            SVector3 wyvernFeet = cdSnap != null ? cdSnap.WyvernAnchor : new SVector3(wp.X, wp.Y - 0.45f, wp.Z);
            ResolveHeroHorizontalEntitySeparation(wyvernFeet, entityRadius: MathF.Max(0.35f, 0.72f * bodyScale), entityHeight: MathF.Max(0.85f, 1.15f * bodyScale));
            if (cdSnap != null && cdSnap.Wyvern.Stage >= WyvernGrowthStage.SubAdult)
            {
                ResolveHeroObbPlatformCollision(
                    new SVector3(wp.X, wp.Y + 0.22f * bodyScale, wp.Z),
                    SQuat.Identity,
                    new SVector3(0.55f * bodyScale, 0.25f * bodyScale, 1.10f * bodyScale),
                    SVector3.Zero,
                    stepUpHeight: 0.65f);
            }
        }
        if (_cdSubmarineMesh != null && _cdSubmarineMesh.Visible)
        {
            var sp = _cdSubmarineMesh.GlobalPosition;
            SVector3 subCenter = new(sp.X, sp.Y, sp.Z);
            SVector3 subVel = cdSnap != null ? new SVector3(0f, cdSnap.SubmarineVelocityY, 0f) : SVector3.Zero;
            ResolveHeroObbPlatformCollision(subCenter, SQuat.Identity, new SVector3(1.1f, 0.85f, 2.4f), subVel, stepUpHeight: 0.6f);
            ResolveHeroObbPlatformCollision(subCenter + new SVector3(0f, 1.05f, 0.15f), SQuat.Identity, new SVector3(0.45f, 0.45f, 0.75f), subVel, stepUpHeight: 0.6f);
        }
        if (_cdAirshipNode != null && _cdAirshipNode.Visible)
        {
            var ap = _cdAirshipNode.GlobalPosition;
            SVector3 airCenter = new(ap.X, ap.Y, ap.Z);
            SQuat airRot = cdSnap != null ? SQuat.CreateFromAxisAngle(SVector3.UnitY, cdSnap.AirshipYawRad) : SQuat.Identity;
            SVector3 airVel = cdSnap != null ? cdSnap.AirshipVelocity : SVector3.Zero;
            ResolveHeroObbPlatformCollision(airCenter + SVector3.Transform(new SVector3(0f, -0.75f, 0f), airRot), airRot, new SVector3(0.85f, 0.55f, 2.4f), airVel, stepUpHeight: 0.6f);
            ResolveHeroObbPlatformCollision(airCenter + SVector3.Transform(new SVector3(0f, 0.8f, 0f), airRot), airRot, new SVector3(1.6f, 1.1f, 4.2f), airVel, stepUpHeight: 0.6f);
        }

        // 10. Graduated Proving Grounds, UnifiedPhysics, ThermalNecro, AssetStudio, Campfire, SnowTestSite & Arena/Bestiary Sites
        Span<(SVector3 FeetPos, float Radius, float Height)> gradCaps = stackalloc (SVector3, float, float)[20];
        int gradCount = CopyGraduatedProvingColliderCapsules(gradCaps);
        for (int i = 0; i < gradCount; i++)
        {
            ResolveHeroHorizontalEntitySeparation(gradCaps[i].FeetPos, gradCaps[i].Radius, gradCaps[i].Height);
        }
        if (_graduatedUnifiedInitialized)
        {
            SVector3 uLocal = _heroKinematicBody.Position - _graduatedUnifiedAnchor;
            if (uLocal.X >= -2.0f && uLocal.X <= (GraduatedUnifiedDimX * 2) + 4.0f &&
                uLocal.Y >= -2.0f && uLocal.Y <= GraduatedUnifiedDimY + 2.0f &&
                uLocal.Z >= -2.0f && uLocal.Z <= GraduatedUnifiedDimZ + 2.0f)
            {
                lock (_graduatedUnifiedLock)
                {
                    if (_graduatedCellularEngine != null)
                    {
                        ResolveHeroSolidGrid(_graduatedUnifiedAnchor, new UnifiedCellularSolidSampler(_graduatedCellularEngine));
                    }
                    if (_graduatedGranularBridge != null)
                    {
                        ResolveHeroSolidGrid(
                            _graduatedUnifiedAnchor + new SVector3(GraduatedUnifiedDimX + 2.0f, 0f, 0f),
                            new VoxelVolumeSolidSampler(_graduatedGranularBridge));
                    }
                }
            }
        }
        for (int i = 0; i < _graduatedThermalThrallNodes.Length; i++)
        {
            var tn = _graduatedThermalThrallNodes[i];
            if (tn != null && tn.Visible)
            {
                var tp = tn.GlobalPosition;
                ResolveHeroHorizontalEntitySeparation(new SVector3(tp.X, tp.Y, tp.Z), entityRadius: 0.36f, entityHeight: 1.75f);
            }
        }
        if (_graduatedThermalNecroInitialized)
        {
            SVector3 tLocal = _heroKinematicBody.Position - _graduatedThermalAnchor;
            if (tLocal.X >= -2.0f && tLocal.X <= GraduatedThermalDimX + 2.0f &&
                tLocal.Y >= -2.0f && tLocal.Y <= GraduatedThermalDimY + 2.0f &&
                tLocal.Z >= -2.0f && tLocal.Z <= GraduatedThermalDimZ + 2.0f)
            {
                lock (_graduatedThermalNecroLock)
                {
                    if (_graduatedGeothermalEngine != null)
                    {
                        ResolveHeroSolidGrid(_graduatedThermalAnchor, new GeothermalSolidSampler(_graduatedGeothermalEngine));
                    }
                }
            }
        }
        if (_graduatedStudioInitialized && _graduatedStudioRoot != null && IsInstanceValid(_graduatedStudioRoot))
        {
            var sp = _graduatedStudioRoot.GlobalPosition;
            SVector3 studioOrigin = new(sp.X, sp.Y, sp.Z);
            SVector3 sLocal = _heroKinematicBody.Position - studioOrigin;
            if (sLocal.X >= -2.0f && sLocal.X <= GraduatedVolumeDimX + 2.0f &&
                sLocal.Y >= -2.0f && sLocal.Y <= GraduatedVolumeDimY + 2.0f &&
                sLocal.Z >= -2.0f && sLocal.Z <= GraduatedVolumeDimZ + 2.0f)
            {
                lock (_graduatedStudioLock)
                {
                    if (_graduatedContinuousVolume != null)
                    {
                        ResolveHeroSolidGrid(studioOrigin, new ContinuousVolumeSolidSampler(_graduatedContinuousVolume));
                    }
                }
            }
            if (_graduatedStage5CreaturePivot != null && _graduatedStage5CreaturePivot.Visible)
            {
                var cp = _graduatedStage5CreaturePivot.GlobalPosition;
                ResolveHeroHorizontalEntitySeparation(new SVector3(cp.X, cp.Y - 0.85f, cp.Z), entityRadius: 0.70f, entityHeight: 1.75f);
            }
        }
        if (_campfireHearthMesh != null && _campfireHearthMesh.Visible)
        {
            var fp = _campfireHearthMesh.GlobalPosition;
            ResolveHeroHorizontalEntitySeparation(new SVector3(fp.X, fp.Y, fp.Z), entityRadius: 0.55f, entityHeight: 0.65f);
        }
        if (_snowTestSite != null)
        {
            Span<(SVector3 FeetPos, float Radius, float Height)> snowCaps = stackalloc (SVector3, float, float)[12];
            int snowCount = _snowTestSite.CopyColliderCapsules(snowCaps);
            for (int i = 0; i < snowCount; i++)
            {
                ResolveHeroHorizontalEntitySeparation(snowCaps[i].FeetPos, snowCaps[i].Radius, snowCaps[i].Height);
            }
        }
        if (_creatureBestiarySite != null)
        {
            Span<(SVector3 FeetPos, float Radius, float Height)> bestiaryCaps = stackalloc (SVector3, float, float)[24];
            int bestiaryCount = _creatureBestiarySite.CopyColliderCapsules(bestiaryCaps);
            for (int i = 0; i < bestiaryCount; i++)
            {
                ResolveHeroHorizontalEntitySeparation(bestiaryCaps[i].FeetPos, bestiaryCaps[i].Radius, bestiaryCaps[i].Height);
            }
        }
        if (_botNeuroArenaSite != null)
        {
            _botNeuroArenaSite.ApplyHeroBoulderPush(_heroKinematicBody.Position, _heroKinematicBody.Velocity, _heroKinematicBody.HalfExtents.X);
            Span<(SVector3 FeetPos, float Radius, float Height)> neuroCaps = stackalloc (SVector3, float, float)[64];
            int neuroCount = _botNeuroArenaSite.CopyColliderCapsules(neuroCaps);
            for (int i = 0; i < neuroCount; i++)
            {
                ResolveHeroHorizontalEntitySeparation(neuroCaps[i].FeetPos, neuroCaps[i].Radius, neuroCaps[i].Height);
            }
        }

        // 11. Phase E1 Hero Traversal & Combat Overlay Targets (Boss Gauntlet Guardian & Grapple-Throw Target)
        if (TryGetPhaseECollisionTargets(
                out bool phaseEBossActive,
                out SVector3 phaseEBossPos,
                out float phaseEBossRadius,
                out bool phaseETargetActive,
                out SVector3 phaseETargetPos,
                out float phaseETargetRadius))
        {
            if (phaseEBossActive)
            {
                ResolveHeroHorizontalEntitySeparation(phaseEBossPos, phaseEBossRadius, entityHeight: 2.30f);
            }
            if (phaseETargetActive)
            {
                ResolveHeroHorizontalEntitySeparation(phaseETargetPos, phaseETargetRadius, entityHeight: 1.76f);
            }
        }

        // 11b. Phase 10A Directional Melee sparring duelist targets
        ResolveDirectionalMeleeHeroCollision();

        // 12. Co-op Airship OBB Voxel Hull & Relative-Frame Deck Walking
        ResolveCoopAirshipDeckCollision();

        // 13. Micro-Voxel Forest Standing Trunks, Buttress Roots, Giant Mushrooms & Rooted Stumps (0B GC, all 14 species)
        _microVoxelForestPresenter?.ResolveHeroTrunkCollision(
            ref _heroKinematicBody.Position,
            ref _heroKinematicBody.Velocity,
            _heroKinematicBody.HalfExtents.X,
            _heroKinematicBody.HalfExtents.Y * 2.0f);

        // 14. Nature Foundry Overworld tree trunks when active (excludes leaves, bushes, and giant crab legs)
        if (_natureFoundrySite != null && _activeProjectGodSiteId == "nature_foundry")
        {
            ResolveNatureFoundryTreeTrunkCollisions();
        }
    }

    private readonly MultiMeshInstance3D?[] _natureFoundryTreeCache = new MultiMeshInstance3D?[6];
    private bool _natureFoundryTreeCacheBuilt;

    private void ResolveNatureFoundryTreeTrunkCollisions()
    {
        if (_natureFoundrySite == null) return;
        if (!_natureFoundryTreeCacheBuilt)
        {
            int idx = 0;
            int childCount = _natureFoundrySite.GetChildCount();
            for (int i = 0; i < childCount && idx < _natureFoundryTreeCache.Length; i++)
            {
                if (_natureFoundrySite.GetChild(i) is MultiMeshInstance3D mmi && mmi.Name.ToString().StartsWith("ProceduralMicroVoxelTree_", StringComparison.Ordinal))
                {
                    _natureFoundryTreeCache[idx++] = mmi;
                }
            }
            if (idx > 0) _natureFoundryTreeCacheBuilt = true;
        }

        for (int i = 0; i < _natureFoundryTreeCache.Length; i++)
        {
            var treeNode = _natureFoundryTreeCache[i];
            if (treeNode == null || !IsInstanceValid(treeNode) || !treeNode.Visible) continue;
            var mm = treeNode.Multimesh;
            if (mm == null || mm.VisibleInstanceCount <= 0) continue;
            Vector3 gp = treeNode.GlobalPosition;
            ResolveHeroHorizontalEntitySeparation(new SVector3(gp.X, gp.Y, gp.Z), entityRadius: 0.42f, entityHeight: 5.5f);
        }
    }

    private void ResolveHeroObbPlatformCollision(
        SVector3 centerWorld,
        SQuat orientation,
        SVector3 halfExtents,
        SVector3 velocityWorld,
        float stepUpHeight)
    {
        float heroRadius = _heroKinematicBody.HalfExtents.X;
        float heroHalfH = _heroKinematicBody.HalfExtents.Y;
        float heroHeight = heroHalfH * 2.0f;
        SVector3 heroCenter = _heroKinematicBody.Position + new SVector3(0f, heroHalfH, 0f);

        float maxExtent = halfExtents.Length() + heroHeight;
        if (SVector3.DistanceSquared(heroCenter, centerWorld) > maxExtent * maxExtent)
        {
            return;
        }

        SQuat invRot = SQuat.Conjugate(orientation);
        SVector3 localCenter = SVector3.Transform(heroCenter - centerWorld, invRot);

        SVector3 localUp = SVector3.Transform(SVector3.UnitY, invRot);
        float extraH = MathF.Max(0f, heroHalfH - heroRadius);
        float heroProjX = heroRadius + MathF.Abs(localUp.X) * extraH;
        float heroProjY = heroRadius + MathF.Abs(localUp.Y) * extraH;
        float heroProjZ = heroRadius + MathF.Abs(localUp.Z) * extraH;

        float overlapX = (halfExtents.X + heroProjX) - MathF.Abs(localCenter.X);
        if (overlapX <= 0f) return;
        float overlapY = (halfExtents.Y + heroProjY) - MathF.Abs(localCenter.Y);
        if (overlapY <= 0f) return;
        float overlapZ = (halfExtents.Z + heroProjZ) - MathF.Abs(localCenter.Z);
        if (overlapZ <= 0f) return;

        SVector3 topPointLocal = new(
            Math.Clamp(localCenter.X, -halfExtents.X, halfExtents.X),
            halfExtents.Y,
            Math.Clamp(localCenter.Z, -halfExtents.Z, halfExtents.Z));
        SVector3 topPointWorld = centerWorld + SVector3.Transform(topPointLocal, orientation);
        float stepNeeded = topPointWorld.Y - _heroKinematicBody.Position.Y;

        if (localCenter.Y >= 0f && ((overlapY <= overlapX && overlapY <= overlapZ) || (stepNeeded >= -0.05f && stepNeeded <= stepUpHeight))
            && _heroKinematicBody.Velocity.Y <= velocityWorld.Y + 0.65f)
        {
            _heroKinematicBody.Position.Y = MathF.Max(_heroKinematicBody.Position.Y, topPointWorld.Y);
            _heroKinematicBody.Position.X += velocityWorld.X * AabbVoxelCollider.Dt;
            _heroKinematicBody.Position.Z += velocityWorld.Z * AabbVoxelCollider.Dt;
            if (_heroKinematicBody.Velocity.Y < velocityWorld.Y)
            {
                _heroKinematicBody.Velocity.Y = velocityWorld.Y;
            }
            _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
            _heroGroundedOnExternalPlatform = true;
            return;
        }

        SVector3 localPush;
        if (overlapY <= overlapX && overlapY <= overlapZ)
        {
            localPush = new SVector3(0f, localCenter.Y >= 0f ? overlapY : -overlapY, 0f);
        }
        else if (overlapX <= overlapZ)
        {
            localPush = new SVector3(localCenter.X >= 0f ? overlapX : -overlapX, 0f, 0f);
        }
        else
        {
            localPush = new SVector3(0f, 0f, localCenter.Z >= 0f ? overlapZ : -overlapZ);
        }

        SVector3 worldPush = SVector3.Transform(localPush, orientation);
        float pushLen = worldPush.Length();
        if (pushLen < 1e-5f) return;

        SVector3 pushNormal = worldPush / pushLen;
        _heroKinematicBody.Position += worldPush;
        float vn = SVector3.Dot(_heroKinematicBody.Velocity - velocityWorld, pushNormal);
        if (vn < 0f)
        {
            _heroKinematicBody.Velocity -= pushNormal * vn;
        }
    }

    private interface ISolidGridSampler
    {
        bool IsSolid(int x, int y, int z);
    }

    private readonly struct VoxelVolumeSolidSampler : ISolidGridSampler
    {
        private readonly IVoxelVolume _volume;
        public VoxelVolumeSolidSampler(IVoxelVolume volume) => _volume = volume;
        public bool IsSolid(int x, int y, int z) => _volume.GetVoxel(x, y, z).IsSolid;
    }

    private readonly struct UnifiedCellularSolidSampler : ISolidGridSampler
    {
        private readonly UnifiedCellularAutomatonEngine _engine;
        public UnifiedCellularSolidSampler(UnifiedCellularAutomatonEngine engine) => _engine = engine;
        public bool IsSolid(int x, int y, int z)
        {
            if (!_engine.IsInBounds(x, y, z)) return false;
            var cell = _engine.GetCell(x, y, z);
            return cell.IsSolid || cell.IsRubble;
        }
    }

    private readonly struct GeothermalSolidSampler : ISolidGridSampler
    {
        private readonly GeothermalThermodynamicsEngine _engine;
        public GeothermalSolidSampler(GeothermalThermodynamicsEngine engine) => _engine = engine;
        public bool IsSolid(int x, int y, int z)
        {
            if (!_engine.InBounds(x, y, z)) return false;
            ref readonly var cell = ref _engine.GetCell(x, y, z);
            return cell.Material != MaterialId.None && !cell.IsLiquid;
        }
    }

    private readonly struct ContinuousVolumeSolidSampler : ISolidGridSampler
    {
        private readonly ContinuousVoxelVolume _volume;
        public ContinuousVolumeSolidSampler(ContinuousVoxelVolume volume) => _volume = volume;
        public bool IsSolid(int x, int y, int z) => _volume.InBounds(x, y, z) && _volume.GetVoxel(x, y, z).IsSolid;
    }

    private void ResolveHeroSolidGrid<TSampler>(SVector3 dimAnchor, in TSampler sampler)
        where TSampler : struct, ISolidGridSampler
    {
        SVector3 localFeet = _heroKinematicBody.Position - dimAnchor;
        SVector3 h = _heroKinematicBody.HalfExtents;
        float heroHeight = h.Y * 2.0f;

        int x0 = (int)MathF.Floor(localFeet.X - h.X + AabbVoxelCollider.Skin);
        int x1 = (int)MathF.Floor(localFeet.X + h.X - AabbVoxelCollider.Skin);
        int z0 = (int)MathF.Floor(localFeet.Z - h.Z + AabbVoxelCollider.Skin);
        int z1 = (int)MathF.Floor(localFeet.Z + h.Z - AabbVoxelCollider.Skin);

        // 1. Floor support & <=1m step-up inside solid voxel grid
        int yFloorMin = (int)MathF.Floor(localFeet.Y - 0.05f);
        int yFloorMax = (int)MathF.Floor(localFeet.Y + AabbVoxelCollider.StepHeight);
        float bestFloorTop = float.NegativeInfinity;

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                for (int y = yFloorMax; y >= yFloorMin; y--)
                {
                    if (sampler.IsSolid(x, y, z) &&
                        !sampler.IsSolid(x, y + 1, z) &&
                        !sampler.IsSolid(x, y + 2, z))
                    {
                        float top = y + 1.0f;
                        if (top > bestFloorTop) bestFloorTop = top;
                        break;
                    }
                }
            }
        }

        if (bestFloorTop > float.NegativeInfinity && (bestFloorTop - localFeet.Y) <= AabbVoxelCollider.StepHeight + 0.05f && _heroKinematicBody.Velocity.Y <= 0.65f)
        {
            if (localFeet.Y < bestFloorTop)
            {
                localFeet.Y = bestFloorTop;
            }
            if (_heroKinematicBody.Velocity.Y < 0f)
            {
                _heroKinematicBody.Velocity.Y = 0f;
            }
            _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
            _heroGroundedOnExternalPlatform = true;
        }

        // 1b. Ceiling check when rising inside solid voxel grid
        if (_heroKinematicBody.Velocity.Y > 0f)
        {
            int ceilY = (int)MathF.Floor(localFeet.Y + heroHeight - AabbVoxelCollider.Skin);
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (sampler.IsSolid(x, ceilY, z))
                    {
                        if (localFeet.Y + heroHeight > ceilY)
                        {
                            localFeet.Y = ceilY - heroHeight;
                        }
                        _heroKinematicBody.Velocity.Y = 0f;
                        goto DoneCeilingCheck;
                    }
                }
            }
        }
        DoneCeilingCheck:

        // 2. Horizontal wall push-out against solid voxels overlapping the Hero body
        int yWallMin = (int)MathF.Floor(localFeet.Y + 0.05f);
        int yWallMax = (int)MathF.Floor(localFeet.Y + heroHeight - 0.05f);
        x0 = (int)MathF.Floor(localFeet.X - h.X + AabbVoxelCollider.Skin);
        x1 = (int)MathF.Floor(localFeet.X + h.X - AabbVoxelCollider.Skin);
        z0 = (int)MathF.Floor(localFeet.Z - h.Z + AabbVoxelCollider.Skin);
        z1 = (int)MathF.Floor(localFeet.Z + h.Z - AabbVoxelCollider.Skin);

        for (int y = yWallMin; y <= yWallMax; y++)
        {
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (!sampler.IsSolid(x, y, z)) continue;

                    float penNegX = (localFeet.X + h.X) - x;
                    float penPosX = (x + 1.0f) - (localFeet.X - h.X);
                    float penNegZ = (localFeet.Z + h.Z) - z;
                    float penPosZ = (z + 1.0f) - (localFeet.Z - h.Z);

                    float minPenX = penNegX < penPosX ? -penNegX : penPosX;
                    float minPenZ = penNegZ < penPosZ ? -penNegZ : penPosZ;
                    if (MathF.Abs(minPenX) <= MathF.Abs(minPenZ))
                    {
                        localFeet.X += minPenX;
                        if ((minPenX > 0f && _heroKinematicBody.Velocity.X < 0f) || (minPenX < 0f && _heroKinematicBody.Velocity.X > 0f))
                        {
                            _heroKinematicBody.Velocity.X = 0f;
                        }
                    }
                    else
                    {
                        localFeet.Z += minPenZ;
                        if ((minPenZ > 0f && _heroKinematicBody.Velocity.Z < 0f) || (minPenZ < 0f && _heroKinematicBody.Velocity.Z > 0f))
                        {
                            _heroKinematicBody.Velocity.Z = 0f;
                        }
                    }
                }
            }
        }

        _heroKinematicBody.Position = dimAnchor + localFeet;
    }

    private void ResolveHeroHorizontalEntitySeparation(SVector3 entityFeetPos, float entityRadius, float entityHeight)
    {
        float heroRadius = _heroKinematicBody.HalfExtents.X;
        float heroHeight = _heroKinematicBody.HalfExtents.Y * 2.0f;

        float heroBottom = _heroKinematicBody.Position.Y;
        float heroTop = heroBottom + heroHeight;
        if (heroTop <= entityFeetPos.Y + 0.05f || heroBottom >= entityFeetPos.Y + entityHeight - 0.05f)
        {
            return;
        }

        float dx = _heroKinematicBody.Position.X - entityFeetPos.X;
        float dz = _heroKinematicBody.Position.Z - entityFeetPos.Z;
        float minDist = heroRadius + entityRadius;
        float distSq = (dx * dx) + (dz * dz);
        if (distSq >= minDist * minDist)
        {
            return;
        }

        float nx;
        float nz;
        float push;
        if (distSq > 1e-6f)
        {
            float dist = MathF.Sqrt(distSq);
            nx = dx / dist;
            nz = dz / dist;
            push = minDist - dist;
        }
        else
        {
            nx = 1.0f;
            nz = 0.0f;
            push = minDist;
        }

        SVector3 pushed = new(_heroKinematicBody.Position.X + nx * push, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z + nz * push);
        if (_voxelWorld == null || !AabbVoxelCollider.Overlaps(_voxelWorld, Chimera.Core.Physics.Aabb.FromFeetCenter(pushed, _heroKinematicBody.HalfExtents)))
        {
            _heroKinematicBody.Position = pushed;
        }

        float vn = (_heroKinematicBody.Velocity.X * nx) + (_heroKinematicBody.Velocity.Z * nz);
        if (vn < 0f)
        {
            _heroKinematicBody.Velocity.X -= nx * vn;
            _heroKinematicBody.Velocity.Z -= nz * vn;
        }
    }
}
