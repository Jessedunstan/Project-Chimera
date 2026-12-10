using Godot;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Presentation.Godot.Audio;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.UI;
using Chimera.Staging.MagicSliders;
using Chimera.Staging.ProceduralMagicSliders;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The frame update (_Process): applies simulation results to the scene, updates the HUD and runs the proof captures.
/// </summary>
public partial class MainWorld
{
    public override void _Process(double delta)
    {
        // 0. Dynamic Minecraft-Scale Chunk Streaming around Hero/Camera position (thread-safe handoff to 60Hz worker)
        if (_cameraController != null && !_isPaused)
        {
            Vector3 centerPos;
            if (_cameraController.Mode == CameraMode.CommanderOrbit)
            {
                // In Commander Orbit, center streaming directly on CommanderTarget on the ground to prevent voids
                centerPos = _cameraController.CommanderTarget;
            }
            else
            {
                centerPos = _cameraController.HeroPosition;
            }
            _streamingCenterChunkX = (int)MathF.Floor(centerPos.X / 16.0f);
            _streamingCenterChunkY = (int)MathF.Floor(centerPos.Y / 16.0f);
            _streamingCenterChunkZ = (int)MathF.Floor(centerPos.Z / 16.0f);
            _horizonSkirtRenderer?.UpdateCenter(centerPos);
        }

        // Floating In-World 3D Waypoint Beacons Update
        if (_cameraController != null && _beaconManager != null)
        {
            _beaconManager.UpdateBeacons(_cameraController.HeroPosition, (float)delta);
        }

        // Sync Hybrid Detonate x Teardown Presenter + CoW Damaged Terrain Bricks (read-only Model-View bridge)
        _detonatePresenter?.SyncFromEngine(_detonateEngine);
        _detonatePresenter?.SyncDamagedTerrainBricks(_microBrickPool);
        Span<FluidSplashEvent> splashEvents = stackalloc FluidSplashEvent[8];
        int splashCount = _detonateEngine.DrainFluidSplashEvents(splashEvents);
        if (splashCount > 0)
        {
            TriggerFluidSplash(splashEvents[0].Position, splashEvents[0].IsMagma);
        }

        // Phase 14.1: Continuous Subterranean Atmosphere & Hero Lantern Fill (CavernAtmosphereBlender, 0B GC)
        if (_worldEnvironment?.Environment != null)
        {
            var hPos = _cameraController != null ? _cameraController.HeroPosition : Vector3.Zero;
            float contSurfY = _stratigraphy != null
                ? _stratigraphy.GetContinuousSurfaceElevation(hPos.X, hPos.Z)
                : 60.0f;
            var cavAtmo = CavernAtmosphereBlender.Evaluate(hPos.Y, contSurfY, in _currentCavernBiomeBlend);

            if (_heroCavernLanternLight != null)
            {
                _heroCavernLanternLight.Position = hPos + new Vector3(0.0f, 1.45f, 0.0f);
                _heroCavernLanternLight.LightColor = new Color(cavAtmo.LanternRgb.X, cavAtmo.LanternRgb.Y, cavAtmo.LanternRgb.Z);
                _heroCavernLanternLight.LightEnergy = cavAtmo.LanternEnergy;
                _heroCavernLanternLight.OmniRange = cavAtmo.LanternRangeMeters;
                _heroCavernLanternLight.Visible = cavAtmo.LanternEnergy > 0.02f;
            }

            if (cavAtmo.IsSubterraneanDominant)
            {
                _worldEnvironment.Environment.BackgroundMode = global::Godot.Environment.BGMode.Color;
                _worldEnvironment.Environment.BackgroundColor = new Color(cavAtmo.AmbientRgb.X * 0.30f, cavAtmo.AmbientRgb.Y * 0.30f, cavAtmo.AmbientRgb.Z * 0.30f, 1.0f);
                _worldEnvironment.Environment.AmbientLightColor = new Color(cavAtmo.AmbientRgb.X, cavAtmo.AmbientRgb.Y, cavAtmo.AmbientRgb.Z, 1.0f);
                _worldEnvironment.Environment.AmbientLightEnergy = cavAtmo.AmbientEnergy;
                _worldEnvironment.Environment.FogEnabled = true;
                _worldEnvironment.Environment.FogLightColor = new Color(cavAtmo.FogRgb.X, cavAtmo.FogRgb.Y, cavAtmo.FogRgb.Z);
                _worldEnvironment.Environment.FogDensity = cavAtmo.FogDensity;
                _worldEnvironment.Environment.FogSkyAffect = 0.0f;
                if (_horizonSkirtRenderer != null) _horizonSkirtRenderer.Visible = false;
                if (_cloudRenderer != null) _cloudRenderer.Visible = false;
                if (_sunLight != null) _sunLight.Visible = false;
                if (_apexEcologyPresenter != null) _apexEcologyPresenter.Visible = false;
            }
            else
            {
                _worldEnvironment.Environment.BackgroundMode = global::Godot.Environment.BGMode.Sky;
                // Surface: the sun gives the contrast, the sky fills the shadows (P1-I). Underground value is unchanged (0.55).
                _worldEnvironment.Environment.AmbientLightEnergy = Mathf.Lerp(0.60f, 0.55f, cavAtmo.UndergroundFactor01);
                if (_horizonSkirtRenderer != null) _horizonSkirtRenderer.Visible = true;
                if (_cloudRenderer != null) _cloudRenderer.Visible = true;
                if (_sunLight != null)
                {
                    _sunLight.Visible = true;
                    _sunLight.LightEnergy = 0.95f * cavAtmo.SunVisibility01;
                }
                if (_apexEcologyPresenter != null) _apexEcologyPresenter.Visible = true;

                var env = _snapshotBuffer?.Current.Environment;
                if (_autoCaptureAtmosfarProof || (_cameraController?.Camera?.GlobalPosition.Y ?? 0f) >= 120.0f)
                {
                    // High-altitude ATMOSFAR sky archipelago above cloud sea: crisp sunlit clarity
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.74f, 0.85f, 0.96f);
                    _worldEnvironment.Environment.FogDensity = 0.0009f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.12f;
                }
                else if (env.HasValue && env.Value.LethalCrushingRainActive)
                {
                    // Violent crushing downpour: dense dark slate storm fog (view distance drops to 18-24m)
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.22f, 0.26f, 0.34f);
                    _worldEnvironment.Environment.FogDensity = 0.038f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.85f;
                }
                else if (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
                {
                    // Pre-flood accumulation storm: gray overcast fog
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.42f, 0.48f, 0.58f);
                    _worldEnvironment.Environment.FogDensity = 0.012f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.60f;
                }
                else if (_cameraController?.Mode == CameraMode.CommanderOrbit)
                {
                    float dist = _cameraController.CommanderDistance;
                    float density = Mathf.Clamp(0.0035f + (dist / 160.0f) * 0.0055f, 0.0030f, 0.0090f);
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.70f, 0.80f, 0.90f);
                    _worldEnvironment.Environment.FogDensity = density;
                    _worldEnvironment.Environment.FogSkyAffect = 0.50f;
                }
                else
                {
                    // Hero mode: cool blue-violet aerial perspective. Distant ridges lose colour, not contrast (P1-I).
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.50f, 0.58f, 0.80f);
                    _worldEnvironment.Environment.FogDensity = 0.00035f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.10f;
                }
            }
        }

        // Continuous Volumetric Atmospheric Cloud Raymarcher Update (Sprint 10.2)
        if (_cloudRenderer != null && _cameraController != null && _orographicWeatherEngine != null)
        {
            ref var weatherCell = ref _orographicWeatherEngine.GetCell(8, 2, 8);
            var camPos = _cameraController.Camera?.GlobalPosition ?? _cameraController.HeroPosition;
            // Direction to the sun: a DirectionalLight3D shines along its -Z axis, so the sun is along +Z.
            Vector3 sunDir = _sunLight != null ? _sunLight.GlobalTransform.Basis.Z : new Vector3(0.45f, 0.75f, 0.48f);
            Color sunCol = _sunLight != null ? _sunLight.LightColor : new Color(0.98f, 0.94f, 0.88f);
            Color ambientCol = _worldEnvironment?.Environment?.AmbientLightColor ?? new Color(0.35f, 0.42f, 0.55f);
            _cloudRenderer.UpdateAtmosphere(in weatherCell, camPos, sunDir, sunCol, ambientCol, (float)delta);
            UpdateElvenPresentation(sunDir, camPos);

            // Near and far terrain get the same cloud deck (cloud shadows) and the regional grass dryness (Core climate).
            float steppeAridity = AlpineSurfaceClimate.SteppeAridity01(_config.Seed, camPos.X, camPos.Z);
            _voxelPresentation?.SetSurfaceAtmosphere(steppeAridity, _cloudRenderer.WindOffset, _cloudRenderer.Coverage, _cloudRenderer.CloudAltitude, _cloudRenderer.CloudThickness, sunDir);
            _horizonSkirtRenderer?.SetSurfaceAtmosphere(steppeAridity, _cloudRenderer.WindOffset, _cloudRenderer.Coverage, _cloudRenderer.CloudAltitude, _cloudRenderer.CloudThickness, sunDir);

            if (_sunLight != null)
            {
                float cloudOcclusion = Mathf.Clamp(weatherCell.CloudDensity * 0.75f, 0.0f, 0.80f);
                // Cloud shadows now fall on the terrain where the clouds are (terrain shaders), so the global dimming is mild.
                _sunLight.LightEnergy = Mathf.Lerp(1.5f, 0.85f, cloudOcclusion);
            }
        }

        if (_snapshotBuffer.Current.SkyCreatures.Count > 0)
        {
            _skyCreaturePresenter?.UpdateFromSnapshot(_snapshotBuffer.Current.SkyCreatures, _snapshotBuffer.Current.MicroTickIndex);
        }

        if (_snapshotBuffer.Current.Colonists.Count > 0)
        {
            _colonistLogisticsPresenter?.UpdateFromSnapshot(_snapshotBuffer.Current.Colonists);
        }

        // Live Embodied SimBot Explorer Visual Projection (Phase 11 Sprint 2)
        if (_simBotHarness != null && _simBotRig != null)
        {
            SVector3 botPos = _simBotHarness.Position;
            float legSwing = MathF.Sin(_simBotHarness.WalkCyclePhase) * 0.65f;
            float armSwing = -legSwing * 0.85f;
            var botRenderState = new PawnRenderState(
                EntityId: 11001UL,
                Position: botPos,
                RotationEuler: new SVector3(0f, _simBotHarness.FacingYawRadians, 0f),
                Scale: new SVector3(1.0f, 1.0f, 1.0f),
                BaseColor: new System.Numerics.Vector4(0.15f, 0.82f, 0.96f, 1.0f),
                BioluminescenceIntensity: 0.35f,
                StressLevel: 0.0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: legSwing,
                ArmSwingAngleRad: armSwing,
                IsHumanoid: true,
                SpeciesId: 1);
            _simBotRig.UpdateFromRenderState(in botRenderState);

            if ((_currentSimMicroTick % 30UL) == 0UL)
            {
                var rep = _simBotHarness.BuildReport();
                _simBotRig.UpdateThoughtBubble("🤖", $"SimBot: {rep.TotalDistanceMeters:F0}m | {rep.Telemetry.SeamCrackViolations} Seams", 0.95f, false);
            }
        }

        for (int sb = 0; sb < _simBotSquadHarnesses.Count && sb < _simBotSquadRigs.Count; sb++)
        {
            var sh = _simBotSquadHarnesses[sb];
            var sr = _simBotSquadRigs[sb];
            float legS = MathF.Sin(sh.WalkCyclePhase) * 0.65f;
            float armS = -legS * 0.85f;
            var squadRenderState = new PawnRenderState(
                EntityId: 11100UL + (ulong)sb,
                Position: sh.Position,
                RotationEuler: new SVector3(0f, sh.FacingYawRadians, 0f),
                Scale: new SVector3(1.0f, 1.0f, 1.0f),
                BaseColor: new System.Numerics.Vector4(0.18f + sb * 0.14f, 0.86f - sb * 0.08f, 0.92f, 1.0f),
                BioluminescenceIntensity: 0.35f,
                StressLevel: 0.0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: legS,
                ArmSwingAngleRad: armS,
                IsHumanoid: true,
                SpeciesId: 1);
            sr.UpdateFromRenderState(in squadRenderState);
            if ((_currentSimMicroTick % 45UL) == 0UL)
            {
                var rep = sh.BuildReport();
                sr.UpdateThoughtBubble("🤖", $"Bot #{sb + 1}: {rep.TotalDistanceMeters:F0}m", 0.95f, false);
            }
        }

        if (_sporeBioluminescentLight != null)
        {
            _sporeBioluminescentLight.Position = new Vector3(_sporeLightAnchorPos.X, _sporeLightAnchorPos.Y, _sporeLightAnchorPos.Z);
            _sporeBioluminescentLight.OmniRange = _pendingSporeLightRange;
            _sporeBioluminescentLight.LightEnergy = _pendingSporeLightEnergy;
            _sporeBioluminescentLight.LightColor = _pendingSporeLightColor;
        }

        while (_retiredChunkMeshes.TryDequeue(out var unloadCoord))
        {
            _voxelPresentation.UnloadChunkMesh(unloadCoord);
        }

        // Lossless Chunk Mesh Handoff: Drain all remeshed chunk meshes from the 60Hz worker thread.
        // Guarantees zero dropped chunks, zero missing terrain holes, and immediate appearance of placed blocks!
        List<ChunkMeshData>? immediateMeshBatch = null;
        while (_completedChunkMeshes.TryDequeue(out var meshData))
        {
            immediateMeshBatch ??= new List<ChunkMeshData>();
            immediateMeshBatch.Add(meshData);
        }
        if (immediateMeshBatch != null)
        {
            if (immediateMeshBatch.Count <= 8)
            {
                // Immediate GPU update for interactive player block placement & mining
                for (int i = 0; i < immediateMeshBatch.Count; i++)
                {
                    _voxelPresentation.ApplyChunkMesh(immediateMeshBatch[i]);
                }
            }
            else
            {
                for (int i = 0; i < immediateMeshBatch.Count; i++)
                {
                    _voxelPresentation.EnqueueMeshUpload(immediateMeshBatch[i]);
                }
                _voxelPresentation.ProcessQueuedMeshUploads();
            }
        }

        // Update 3D Pawn & Creature Render Projector in VoxelWorldPresentation (Law III & Law VIII)
        if (_voxelPresentation != null && _snapshotBuffer != null)
        {
            _voxelPresentation.UpdateFromSnapshot(_snapshotBuffer.Current);
            if (_voxelPresentation.TryGetPawnRig(201, out var rig) && rig != null)
            {
                float colMood = _creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Mood : 0.75f;
                bool colBreak = _colonistMental != null && _colonistMental.IsInMentalBreak;
                string jobStr = _colonistJobDriver?.CurrentJob.ToString() ?? "Resting";
                rig.UpdateThoughtBubble(_colonistVisualThought.ActiveIcon.ToString(), jobStr, colMood, colBreak);
            }
        }

        // Drain pending in-world 3D speech bubbles into VoxelWorldPresentation
        if (_voxelPresentation != null)
        {
            while (_pendingSpeechBubbles.TryDequeue(out var bubble))
            {
                _voxelPresentation.DisplaySpeechBubble(bubble.EntityId, bubble.Text, bubble.Tone, bubble.Duration);
                PlaySpeechAudioForBubble(bubble.Text, bubble.Tone);
            }
        }

        // 1. Capture Player Input Intent from CameraController and stream to Sim Worker
        if (_cameraController != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            lock (_heroInputLock)
            {
                _heroInput = intent;
            }
        }

        // 1b. Minecart Riding Kinematics Lock & Player Momentum Control
        if (_isHeroRidingMinecart && _mechanicalPresenter != null && _cameraController != null)
        {
            if (Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.Shift))
            {
                TriggerToggleMinecartRide();
            }
            else
            {
                var cartPos = _mechanicalPresenter.GetCartWorldPosition();
                _heroKinematicBody.Position = new System.Numerics.Vector3(cartPos.X, cartPos.Y, cartPos.Z);
                var cartVel = _mechanicalPresenter.GetCartVelocity();
                _heroKinematicBody.Velocity = cartVel;
                _cameraController.SetHeroPosition(cartPos);

                if (Input.IsKeyPressed(Key.W))
                {
                    if (cartVel.LengthSquared() > 0.01f)
                    {
                        var fwd = System.Numerics.Vector3.Normalize(cartVel);
                        _mechanicalPresenter.PushCart(fwd * (float)delta * 5.5f);
                    }
                    else
                    {
                        _mechanicalPresenter.PushCart(new System.Numerics.Vector3(3.5f * (float)delta, 0, 0));
                    }
                }
                else if (Input.IsKeyPressed(Key.S))
                {
                    if (cartVel.LengthSquared() > 0.01f)
                    {
                        var fwd = System.Numerics.Vector3.Normalize(cartVel);
                        _mechanicalPresenter.PushCart(-fwd * (float)delta * 6.5f);
                    }
                }
            }
        }

        // 2. Read Fluid Immersion Events from Snapshot for presentation particle splashes
        if (_snapshotBuffer != null && _cameraController != null)
        {
            var snapshot = _snapshotBuffer.Current;

            bool nowInFluid = snapshot.HeroKinematicState.InFluid;
            bool nowInMagma = snapshot.HeroKinematicState.InMagma;
            if (nowInFluid != _lastHeroInFluid || (nowInFluid && nowInMagma != _lastHeroInMagma))
            {
                // If entering or switching fluid, use new fluid type; if exiting to air, use prior fluid type
                bool splashIsMagma = nowInFluid ? nowInMagma : _lastHeroInMagma;
                TriggerFluidSplash(snapshot.HeroKinematicState.Position, splashIsMagma);
                _lastHeroInFluid = nowInFluid;
                _lastHeroInMagma = nowInMagma;
            }

            // Cave-In Telemetry & Alert Banner
            if (snapshot.CaveInEvents.Count > 0)
            {
                float totalJoules = 0;
                for (int i = 0; i < snapshot.CaveInEvents.Count; i++)
                {
                    totalJoules += snapshot.CaveInEvents[i].KineticEnergyJoules;
                }

                if (_alertBanner != null)
                {
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"⚠ STRUCTURAL CAVE-IN COLLAPSE! {snapshot.CaveInEvents.Count} BLOCKS FELL ({totalJoules:N0} J) — IMPACT DEBRIS ON FLOOR";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.35f, 0.15f));
                }
                GD.Print($"[MainWorld] DF Cave-in collapse triggered! {snapshot.CaveInEvents.Count} blocks fell ({totalJoules:F1} J).");
            }
        }

        // 3. Update Bayer-Dithered Ray Roof Cutaway Uniforms & Z-Slice Isolation
        if (_voxelPresentation != null && _cameraController != null)
        {
            _focusAlpha = 0.0f;
            var focusPos = _cameraController.HeroPosition;
            var camPos = _cameraController.Camera?.GlobalPosition ?? focusPos;
            _voxelPresentation.SetCutawayFocus(focusPos, _focusAlpha, radius: 12.0f, height: 10.0f, camPos);
            _voxelPresentation.SetSliceY(_currentSliceY);
            if (_currentSliceY < 200.0f)
            {
                var capAnchor = _cameraController.Mode == CameraMode.CommanderOrbit
                    ? _cameraController.CommanderTarget
                    : _cameraController.HeroPosition;
                _voxelPresentation.UpdateSliceCap(_currentSliceY, capAnchor);
            }
        }

        // Update weather GPU particles and visual atmosphere from simulation snapshot
        if (_weatherParticles != null && _weatherParticleMaterial != null && _snapshotBuffer != null)
        {
            if (_cameraController != null)
            {
                var anchor = _cameraController.Mode == CameraMode.CommanderOrbit
                    ? (_cameraController.Camera?.GlobalPosition ?? _cameraController.CommanderTarget)
                    : _cameraController.HeroPosition;
                _weatherParticles.GlobalPosition = new Vector3(anchor.X, anchor.Y + 22.0f, anchor.Z);
            }
            var env = _snapshotBuffer.Current.Environment;
            var pType = (DfPrecipitationType)env.PrecipitationType;

            if (pType == DfPrecipitationType.None || env.RainIntensity <= 0.01f)
            {
                _weatherParticles.Emitting = false;
            }
            else
            {
                _weatherParticles.Emitting = true;
                _weatherParticles.Amount = (int)Mathf.Clamp(env.RainIntensity * 2000.0f, 200.0f, 3500.0f);

                if (env.LethalCrushingRainActive)
                {
                    // Violent crushing downpour squall
                    _weatherParticleMaterial.Color = new Color(0.48f, 0.62f, 0.85f, 0.85f);
                    _weatherParticleMaterial.InitialVelocityMin = 32.0f;
                    _weatherParticleMaterial.InitialVelocityMax = 48.0f;
                    _weatherParticleMaterial.Gravity = new Vector3(-6.0f, -32.0f, -4.0f);
                    _weatherParticleMaterial.Spread = 12.0f;
                }
                else
                {
                    switch (pType)
                    {
                        case DfPrecipitationType.Snow:
                            _weatherParticleMaterial.Color = new Color(0.95f, 0.95f, 1.0f, 0.85f);
                            _weatherParticleMaterial.InitialVelocityMin = 2.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 5.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -2.5f, 0.0f);
                            _weatherParticleMaterial.Spread = 25.0f;
                            break;
                        case DfPrecipitationType.BloodRain:
                            _weatherParticleMaterial.Color = new Color(0.85f, 0.08f, 0.08f, 0.75f);
                            _weatherParticleMaterial.InitialVelocityMin = 18.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 26.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -9.8f, 0.0f);
                            _weatherParticleMaterial.Spread = 5.0f;
                            break;
                        case DfPrecipitationType.ThrillingSludge:
                            _weatherParticleMaterial.Color = new Color(0.35f, 0.55f, 0.15f, 0.90f);
                            _weatherParticleMaterial.InitialVelocityMin = 8.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 14.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -8.0f, 0.0f);
                            _weatherParticleMaterial.Spread = 12.0f;
                            break;
                        case DfPrecipitationType.Rain:
                        default:
                            _weatherParticleMaterial.Color = new Color(0.6f, 0.75f, 1.0f, 0.65f);
                            _weatherParticleMaterial.InitialVelocityMin = 18.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 26.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -9.8f, 0.0f);
                            _weatherParticleMaterial.Spread = 5.0f;
                            break;
                    }
                }
            }
        }

        // Dynamic Diluvian Emergency & Hazard Atmospheric Lighting
        if (_sunLight != null && _hazardCycle != null)
        {
            if (_hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, 0.10f, 0.08f);
                _sunLight.LightColor = _sunLight.LightColor.Lerp(new Color(0.38f, 0.44f, 0.54f), 0.08f);
            }
            else if (_hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
            {
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, 0.35f, 0.08f);
                _sunLight.LightColor = _sunLight.LightColor.Lerp(new Color(0.62f, 0.68f, 0.76f), 0.08f);
            }
            else if (_hazardCycle.CurrentPhase == RainHazardPhase.PrecycleTremor)
            {
                float targetEnergy = 0.95f * (1.0f - _hazardCycle.LightDarkeningFactor * 0.45f);
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, targetEnergy, 0.08f);
            }
            else
            {
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, 0.95f, 0.08f);
                _sunLight.LightColor = _sunLight.LightColor.Lerp(new Color(1.0f, 0.96f, 0.90f), 0.08f);
            }
        }

        // Diluvian Lethal Crush Force & Physical Shelter Enforcement
        if (_hazardCycle != null && _cameraController != null)
        {
            var hPos = _cameraController.HeroPosition;
            int hx = (int)MathF.Floor(hPos.X);
            int hy = (int)MathF.Floor(hPos.Y);
            int hz = (int)MathF.Floor(hPos.Z);

            bool underRoof = _voxelWorld.IsUnderSolidRoof(hx, hy, hz, maxScanDistance: 32);
            if (!underRoof)
            {
                if (_hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
                {
                    // Camera trauma & violent screen shake from >15,000 N kinetic impact
                    _cameraController.AddTrauma(0.35f * (float)delta);

                    // Downward kinetic drag pushing the avatar toward the ground
                    var vel = _heroKinematicBody.Velocity;
                    _heroKinematicBody.Velocity = new SVector3(vel.X, MathF.Min(vel.Y, -14.0f), vel.Z);

                    // Bodily blunt crush damage onto head and torso
                    _colonistHealth.InflictDamage(PawnBodyPartIndex.Head, 6.0f * (float)delta);
                    _colonistHealth.InflictDamage(PawnBodyPartIndex.Torso, 10.0f * (float)delta);
                }
                else if (_hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
                {
                    _cameraController.AddTrauma(0.08f * (float)delta);
                }
            }
        }

        // Tactical Emergency Alert Banner update
        if (_alertBanner != null && _hazardCycle != null && _snapshotBuffer != null)
        {
            var env = _snapshotBuffer.Current.Environment;
            switch (_hazardCycle.CurrentPhase)
            {
                case RainHazardPhase.PrecycleTremor:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"⚠ TACTICAL WARNING: PRECYCLE SEISMIC TREMORS DETECTED [FORCE: {_hazardCycle.TremorIntensity * 100:F0}%] — SEEK SHELTER IMMEDIATELY";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.2f));
                    break;
                case RainHazardPhase.WaterAccumulation:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"🌧 CRITICAL ALERT: WATER ACCUMULATION & FLOOD DETECTED — SHELTER DOORS LOCKING IN {env.HazardTimeRemainingSeconds:F0}s";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.5f, 0.1f));
                    break;
                case RainHazardPhase.LethalDownpour:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"☠ DILUVIAN EMERGENCY: LETHAL DOWNPOUR ACTIVE (>15,000 N CRUSH) — BUNKER LOCKED — EVACUATION SEALED";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.2f, 0.2f));
                    break;
                case RainHazardPhase.ShelterHibernation:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"🛡 HIBERNATION ACTIVE: CREATURES SAFE IN BUNKER ALPHA — ATMOSPHERIC EQUALIZATION";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(0.2f, 0.85f, 0.95f));
                    break;
                default:
                    if (_alertBannerTimer > 0f)
                    {
                        _alertBannerTimer -= (float)delta;
                        _alertBanner.Visible = true;
                    }
                    else
                    {
                        _alertBanner.Visible = false;
                    }
                    break;
            }
        }

        // Update contextual background music state
        if (_musicManager != null)
        {
            var musicCtx = MusicContext.SurfaceDay;
            if (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                musicCtx = MusicContext.StormTension;
            }
            else if (_cameraController != null && _cameraController.HeroPosition.Y < 32.0f)
            {
                musicCtx = MusicContext.Subterranean;
            }
            else if (_hazardCycle != null && _hazardCycle.SheltersLocked)
            {
                musicCtx = MusicContext.ShelterRefuge;
            }
            _musicManager.UpdateContext(musicCtx);
        }

        // Procedural Audio Rumble Generation for seismic tremors and downpour
        if (_rumblePlayback != null && _hazardCycle != null)
        {
            float intensity = Math.Clamp(_hazardCycle.TremorIntensity, 0.0f, 1.0f);
            if (_hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                intensity = 1.0f;
            }

            int framesAvailable = _rumblePlayback.GetFramesAvailable();
            if (intensity > 0.02f)
            {
                for (int f = 0; f < framesAvailable; f++)
                {
                    _rumblePhase += 45.0f * (float)Math.PI * 2.0f / 22050.0f;
                    if (_rumblePhase > (float)Math.PI * 2.0f) _rumblePhase -= (float)Math.PI * 2.0f;

                    float sine = MathF.Sin(_rumblePhase);
                    float noise = (float)(_audioRng.NextDouble() * 2.0 - 1.0);
                    float sample = (sine * 0.6f + noise * 0.4f) * intensity * 0.35f;

                    _rumblePlayback.PushFrame(new Vector2(sample, sample));
                }
            }
            else
            {
                // Feed smooth zero frames to prevent WASAPI buffer starvation & device re-activations
                for (int f = 0; f < framesAvailable; f++)
                {
                    _rumblePlayback.PushFrame(Vector2.Zero);
                }
            }
        }

        if (_crosshairLabel != null && _cameraController != null)
        {
            _crosshairLabel.Visible = _cameraController.Mode != CameraMode.CommanderOrbit && !(_creativeMenu?.IsOpen ?? false) && !(_heroInventoryMenu?.IsOpen ?? false) && !_isPaused;
        }

        if (_architectMenu != null && _cameraController != null)
        {
            _architectMenu.Visible = _cameraController.Mode == CameraMode.CommanderOrbit && !(_creativeMenu?.IsOpen ?? false) && !_isPaused;
        }

        UpdatePlacementPreview();
        if (_designationOverlayDirty)
        {
            _designationOverlayDirty = false;
            _designationOverlay?.Redraw();
        }
        ApplyPendingHeroLimbLoss();
        ApplyPendingHeroRespawn();
        UpdateBuildingMode();

        _heroHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
        var (activeName, activeStriker, condPct, pristineSharpness, massPct, pristineMass) = GetActiveStriker(workSpeed);

        if (_heroInventoryMenu != null && _heroInventoryMenu.IsOpen)
        {
            string toolTel = $"Active Tool: [{_activeHotbarSlot}] {activeName} ({activeStriker.MassKg:F2}kg, {massPct:F1}%)\nEdge: {condPct:F1}% (S={activeStriker.SharpnessRatio:F2}/{pristineSharpness:F2}) | Tip: {activeStriker.ContactAreaMm2:F1}mm²\nMom: {activeStriker.MassKg * activeStriker.VelocityMs:F1} N·s | E_k: {0.5f * activeStriker.MassKg * activeStriker.VelocityMs * activeStriker.VelocityMs:F1} J";

            string healthTel = $"• Head: Intact [Brain, Skull, Jaw]\n• Neck: Intact\n• Torso: Intact [Spine, Ribs, Heart, Lungs]\n• Limbs: Functional (Holding {activeName})\n\nCapacities:\n  Consciousness: {cons * 100:F0}%\n  Manipulation:  {manip * 100:F0}%\n  Moving:        100%\n  Pain:          {_heroHealth.Pain * 100:F0}% | Blood: {(1.0f - _heroHealth.BloodLoss) * 100:F0}%";

            float hunger = _colonistNeeds?.FoodSaturation ?? 0.8f;
            float rest = _colonistNeeds?.RestEnergy ?? 0.9f;
            float joy = _colonistNeeds?.JoyLevel ?? 0.7f;
            float mood = _colonistCurrentMood;
            string breakText = _colonistMental != null && _colonistMental.IsInMentalBreak ? _colonistMental.CurrentDirective.Kind.ToString() : "None";
            string needsTel = $"Needs:\n  Food / Hunger: {hunger * 100:F0}%\n  Rest / Energy: {rest * 100:F0}%\n  Recreation:    {joy * 100:F0}%\n  Mood:          {mood * 100:F0}%\n  Mental Break:  {breakText}\n\nSkills:\n  Mining:        Level 8 (Skilled Striker)\n  Masonry:       Level 6 (Fortification Builder)\n  Blacksmithing: Level 5 (Anvil Reforging)\n  Agriculture:   Level 4 (Spore Cultivator)";

            _heroInventoryMenu.UpdateTelemetry(toolTel, healthTel, needsTel);
        }

        if (_minimalHotbarLabel != null)
        {
            string itemDesc = _tactileHotbarHud != null ? $"{_tactileHotbarHud.ActiveItem.Name} ({_tactileHotbarHud.ActiveItem.Description})" : activeName;
            string invPrompt = GameManager.IsCreativeMode ? "[E] Creative Palette" : "[E] Inventory";
            _minimalHotbarLabel.Text =
                $"Selected: [{_activeHotbarSlot}] {itemDesc} | [L-Click] Strike/Mine | [R-Click] Place/Use | {invPrompt} | [V/F5] Camera | [B] Beacons | [F4] Scenarios";
        }

        if (_debugOverlayVisible && _hudLabel != null && _snapshotBuffer != null)
        {
            int fps = (int)Engine.GetFramesPerSecond();
            string modeStr = _cameraController != null ? _cameraController.Mode.ToString() : "N/A";
            var env = _snapshotBuffer.Current.Environment;

            string hazardStatus = env.LethalCrushingRainActive
                ? "LETHAL DOWNPOUR (>15,000 N CRUSH)"
                : _hazardCycle != null ? _hazardCycle.CurrentPhase.ToString() : "N/A";

            string lockStatus = _hazardCycle != null && _hazardCycle.SheltersLocked
                ? "LOCKED / SEALED"
                : "OPEN";

            int occupants = _surfaceDen != null ? _surfaceDen.Occupants.Count : 0;
            int maxCap = _surfaceDen != null ? _surfaceDen.MaxCapacity : 0;

            string predState = _agentStates != null && _agentStates.Length > 0 ? _agentStates[0].ToString() : "N/A";
            string prey1State = _agentStates != null && _agentStates.Length > 1 ? _agentStates[1].ToString() : "N/A";
            string prey2State = _agentStates != null && _agentStates.Length > 2 ? _agentStates[2].ToString() : "N/A";
            string scavState = _agentStates != null && _agentStates.Length > 3 ? _agentStates[3].ToString() : "N/A";
            string colonistBreak = _colonistMental != null && _colonistMental.IsInMentalBreak
                ? _colonistMental.CurrentDirective.Kind.ToString()
                : "None";

            var currentSnap = _snapshotBuffer?.Current;
            var subState = currentSnap?.HeroSubmersionState ?? default;
            string fluidStr = subState.IsInMagma
                ? (subState.IsSubmerged ? $" [MAGMA DROWN! Burn: {subState.BurnDamageAccumulator:F0}]" : $" [MAGMA! Burn: {subState.BurnDamageAccumulator:F0}]")
                : subState.IsDrowning
                    ? $" [DROWNING! Dmg: {subState.DrowningDamageAccumulator:F0}]"
                    : subState.IsSubmerged
                        ? $" [SUBMERGED (Breath: {subState.BreathRemainingSeconds:F1}s)]"
                        : subState.IsInFluid
                            ? " [SWIMMING]"
                            : "";

            int heroX = (int)MathF.Floor(_cameraController?.HeroPosition.X ?? 0);
            int heroY = (int)MathF.Floor(_cameraController?.HeroPosition.Y ?? 0);
            int heroZ = (int)MathF.Floor(_cameraController?.HeroPosition.Z ?? 0);
            int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(heroX, heroZ) : 64;

            string zoneStr;
            if (heroY >= surfY)
            {
                zoneStr = $"Surface (Elev {heroY}m)";
            }
            else
            {
                int cavernSampleY = heroY + CavernRegionCarver.DefaultCavernDepthOffset;
                var cavernBiome = _cavernGen != null ? _cavernGen.GetCavernBiomeAtElevation(cavernSampleY) : DfCavernBiomeType.None;
                string biomeName = cavernBiome switch
                {
                    DfCavernBiomeType.SporeForest => "Cavern 1: Spore Forest",
                    DfCavernBiomeType.SunkenSea => $"Cavern 2: Sunken Sea [Predator: {_sunkenSeaPredator.State}] [Flow: {_sunkenSeaHydraulics.ActiveRegime}, {_sunkenSeaHydraulics.AccumulatedFloorSiltKg:F0}kg Silt]",
                    DfCavernBiomeType.AdamantineAbyss => "Cavern 3: Adamantine Abyss",
                    _ => cavernSampleY <= 15 ? "The Magma Sea" : "Deep Crust"
                };
                zoneStr = $"Subterranean [{biomeName}] ({surfY - heroY}m depth, Y={heroY})";
            }

            string sprintStr = Input.IsKeyPressed(Key.Shift) ? " [SPRINT]" : "";
            string heroKinematics = _cameraController != null
                ? $"Hero: Pos ({_cameraController.HeroPosition.X:F1}, {_cameraController.HeroPosition.Y:F1}, {_cameraController.HeroPosition.Z:F1}) | Zone: {zoneStr} | Vel: ({_cameraController.HeroVelocity.X:F1}, {_cameraController.HeroVelocity.Y:F1}, {_cameraController.HeroVelocity.Z:F1}){sprintStr}{fluidStr} | Grounded: {_cameraController.IsGrounded} | Sim Authority: 60Hz Core"
                : "Hero: N/A";

            string hotbarStr;
            string strikerTelemetry;

            if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
            {
                ref readonly var activeSpell = ref _arcaneHotbarController.ActiveSpellTensor;
                var spellTel = ContinuousMagicSliderEngine.EvaluateTick(in activeSpell, 293.15f, 0.70f, 1f / 60f);
                var spellPowerTel = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in activeSpell, _spellMasteryRecord.HydromancyMastery);
                string procSpellName = ProceduralSpellTensorEngine.GenerateProceduralSpellName(in activeSpell);
                ContinuousMagicSliderEngine.CalculateResourceCosts(in activeSpell, out float manaCost, out float stamCost);
                hotbarStr = $"Arcane Spell Matrix [Active]: \"{procSpellName}\" (Slot {_arcaneHotbarController.ActiveSpellNumber}) | Core: {activeSpell.SubstanceCore} | Temp: {activeSpell.TemperatureKelvin:F0}K ({spellTel.PhaseState}) | Vel: {activeSpell.MuzzleVelocityMps:F0}m/s | AoE: {activeSpell.AreaOfEffectRadiusM:F1}m\n[Q] Swap to Physical Tools | [M] Open Spellcrafting Lattice | Thrust: {spellTel.KineticThrustNewtons:F0}N | Mana: {_heroManaCurrent:F0}/{_heroManaMax:F0} (Cost: {manaCost:F1}) | Stam: {_heroStaminaCurrent:F0}/{_heroStaminaMax:F0}";
                strikerTelemetry = $"Arcane Caster: Runic Sigil Active | Thermodynamic Power: {spellPowerTel.ThermodynamicPowerWatts / 1000f:F1} kW (Entropy: {spellPowerTel.EntropyPenaltyFactor:F2}x, Hazard: {spellPowerTel.Hazard}) | Jet Power: {spellTel.KineticEnergyJoulesPerSec / 1000f:F1}kW | Mastery: H:{_spellMasteryRecord.HydromancyMastery:P0} P:{_spellMasteryRecord.PyromancyMastery:P0} G:{_spellMasteryRecord.GeomancyMastery:P0} A:{_spellMasteryRecord.AeromancyMastery:P0}";
            }
            else
            {
                var heldArch = GetActiveHeldSimItemArchetype();
                var def = SimItemArchetypeRegistry.GetDefinition(heldArch);
                string activeDisplayName = _tactileHotbarHud?.ActiveItem.Name ?? activeName;

                if (_tactileHotbarHud != null)
                {
                    var sb = new System.Text.StringBuilder("Hotbar: ");
                    for (int i = 0; i < TactileHotbarHud.SlotCount; i++)
                    {
                        int slotNum = i + 1;
                        var slotItem = _tactileHotbarHud.GetSlotItem(i);
                        if (slotNum == _activeHotbarSlot)
                            sb.Append($">>> [{slotNum}] {slotItem.Name} <<< | ");
                        else
                            sb.Append($"[{slotNum}] {slotItem.Name} | ");
                    }
                    if (sb.Length > 3) sb.Length -= 3;
                    sb.Append($"\nMaintenance: [R] Hone Edge | [F] Anvil Reforge ({_metalIngotInventory} Ingots)");
                    hotbarStr = sb.ToString();
                }
                else
                {
                    hotbarStr = $"Hotbar Slot [{_activeHotbarSlot}]: {activeDisplayName}\nMaintenance: [R] Hone Edge | [F] Anvil Reforge ({_metalIngotInventory} Ingots)";
                }

                strikerTelemetry = def.Capabilities.HasFlag(SimItemCapabilityFlags.StrikingTool) && _activeHotbarSlot <= 4
                    ? $"Active Tool: {activeName} | Condition: {condPct:F1}% (S={activeStriker.SharpnessRatio:F3}/{pristineSharpness:F2}) | Mass: {activeStriker.MassKg:F3}kg ({massPct:F1}% of {pristineMass:F2}kg) | Vel: {activeStriker.VelocityMs:F1}m/s | Tip: {activeStriker.ContactAreaMm2:F1}mm² | Mom: {activeStriker.Momentum:F1} N·s | Energy: {activeStriker.KineticEnergyJoules:F1} J"
                    : def.Capabilities.HasFlag(SimItemCapabilityFlags.WearableApparel) || def.Capabilities.HasFlag(SimItemCapabilityFlags.RespiratoryApparatus)
                        ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Status: {(_heroRespiratory.IsGasMaskEquipped ? $"Sealed ({_heroRespiratory.GasMaskFilterIntegrity * 95f:F0}% Filtration)" : "Unequipped")} | [Right-Click] Toggle Mask / Equip Colonist"
                        : heldArch == SimItemArchetypeId.PlumpHelmetMushroom
                            ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Requires: Floor with Mud Silt >= LightDust or Soil | [Right-Click] Silt Bed Sow | [Left-Click] Strike/Harvest"
                            : def.Capabilities.HasFlag(SimItemCapabilityFlags.ConsumableIngest)
                                ? (heldArch == SimItemArchetypeId.HeartyDwarvenAle
                                    ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Stage: {_heroPharmacokinetics.IntoxicationStage} (BAC: {_heroPharmacokinetics.BloodAlcoholConcentration:F3}, Mood: +{_heroPharmacokinetics.WarmthAndCamaraderieMood:F1}) | [Right-Click] Quaff / Share"
                                    : $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Antiseptic: {_heroPharmacokinetics.ActiveTinctureAntisepticLevel * 100f:F0}% (Pain Dampening: -{_heroPharmacokinetics.PainDampeningRatio * 100f:F0}%, Heal: x{_heroPharmacokinetics.CellularHealingMultiplier:F1}) | [Right-Click] Apply / Heal")
                                : def.Capabilities.HasFlag(SimItemCapabilityFlags.FluidContainer)
                                    ? (heldArch == SimItemArchetypeId.VolcanicMagmaCrucible
                                        ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Fluid: {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}/12.0L ({_heroMagmaCrucibleState.ContainedMaterial}) | Gross: {_heroMagmaCrucibleState.TotalMassKg:F2}kg | [Right-Click] Scoop / Pour"
                                        : $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Fluid: {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}/12.0L ({_heroWaterBucketState.ContainedMaterial}) | Gross: {_heroWaterBucketState.TotalMassKg:F2}kg | [Right-Click] Scoop / Pour")
                                    : $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Action: [Right-Click] Place Block | [Left-Click] Strike/Mine";
            }

            string weatherDesc = ((DfPrecipitationType)env.PrecipitationType).ToString();
            ref var oroCell = ref _orographicWeatherEngine.GetCell(8, 2, 8);
            string weatherTelemetry = $"Weather: {weatherDesc} (Intensity: {env.RainIntensity * 100:F0}%, Film: {env.SurfaceAccumulationMm:F1}mm) | Orographic: {oroCell.Phenomenon} ({oroCell.TemperatureCelsius:F1}°C, Rain: {oroCell.PrecipitationRateMmHr:F1} mm/hr, Cloud: {oroCell.CloudDensity * 100:F0}%, Wind: {oroCell.WindVelocity.X:F1} m/s) [/weather in chat]";

            _hudLabel.Text =
                $"Project Chimera — Infinite 3D Voxel Engine & Realized Ecosystem (Seed: {_config.SeedString} [0x{_config.Seed:X16}])\n" +
                $"FPS: {fps} | Camera: {modeStr} (Press [V] or [F5] to toggle) | Active Chunks: {_loadedChunkCount} (r={_config.RenderDistanceChunks})\n" +
                $"Greedy Quads: {_totalQuads:N0} | Triangles: {_totalTriangles:N0} | Z-Slice: {_currentSliceY:F0} (Q/E or Ctrl+Wheel) | Fog of War: {_fogOfWar.DiscoveredChunkCount}/{_loadedChunkCount} Chunks Discovered ({_fogOfWar.ActiveVoxelCount} LOS Voxels)\n" +
                $"{heroKinematics}\n" +
                $"{weatherTelemetry}\n" +
                $"Hazard Phase: {hazardStatus} | Rain Force: {_hazardCycle?.KineticCrushForceNewtons ?? 0:F0} N | Time to Lethal: {env.HazardTimeRemainingSeconds:F0}s\n" +
                $"Shelter Den Alpha: {lockStatus} ({occupants}/{maxCap} occupants)\n" +
                $"Cavern Lizards: Red Apex [{_redApexLizard.Behavior} (Bite: {_redApexLizard.JawBiteForceNewtons:F0}N, Latched: {_redApexLizard.IsBiteLatched == 1})] | Pink [{_pinkClimberLizard.Behavior} (Climb: {_pinkClimberLizard.IsWallClimbing == 1})] | White Camo [{_whiteLizardCamo.CamouflageStealthFactor * 100f:F0}%] | Cyan Jet [{_cyanLizardJet.State} ({_cyanLizardJet.ChamberPressure:F2} MPa)]\n" +
                $"Timber Framing: Cantilever Beam [{_timberCrossBeam.BendingMomentNm:F0} N·m (SF: {_timberCrossBeam.SafetyFactor:F1})] | Arch Keystone [{_keystoneArchJoint.CompressionLoadNewtons:F0} N (SF: {_keystoneArchJoint.SafetyFactor:F1})]\n" +
                $"Mechanical Network: Pressure Plate [{(_entrancePressurePlate.IsTripped ? "TRIPPED" : "ARMED")} ({_entrancePressurePlate.CurrentLoadMassKg:F0}kg)] | Spike Trap [{(_perimeterSpikeTrap.IsTripped ? "DISCHARGED" : "ARMED")} ({_perimeterSpikeTrap.KineticSpringEnergyJoules:F0}J)]\n" +
                $"Spore Lighting: {_activeSporeEmitterCount} Active World Emitters | {_lastSporeIlluminanceLux:F2} Lux | RH: {_lastSporeHumidity * 100f:F0}% | Beer-Lambert Gradient\n" +
                $"Hero Integrity: {_heroHealth.GetOverallHealthFraction() * 100f:F0}% (Pain: {_heroHealth.Pain * 100f:F0}%, Syndromes: {_activeHeroSyndromeCount}, WorkMod: {GetHeroWorkSpeedMultiplier():F2}x) | Forgotten Beasts: {CountAliveBeasts()}/{_activeBeastCount} | Artifacts: {_craftedArtifactCount}\n" +
                $"Drawbridge: {_shelterDrawbridge.State} (AtomSmash: {_shelterDrawbridge.AtomSmashCrushExecuted}) | Siege: Catapult [{(_catapultEngine.IsPrimed ? "PRIMED" : "WINDING")}] Ballista [{(_ballistaEngine.IsPrimed ? "PRIMED" : "WINDING")}]\n" +
                $"Construction Sites: {_constructionHudStatus} | {_builderCrewHudStatus}\n" +
                $"{_elvenHudStatus}\n" +
                $"Diplomacy & Trade: {_tradeDepotState.ActiveSeason} [{_tradeDepotState.CaravanStatus}] | Trees Felled: {_treesFelledCount} | Elven Friction: {_elvenDiplomaticFriction:F1}/100 {(_isAtWarWithElves ? "[WAR]" : "")}\n" +
                $"Anvil Runesmithing: Rune of Cleaving [{(_anvilInscription.IsCompleted == 1 ? "INSCRIBED" : $"{_anvilInscription.InscriptionProgressPct}%")}] (Sharpness: +{_anvilInscription.SharpnessBonus:F2}, Strikes: {_anvilInscription.StrikeCount}/4, Energy: {_anvilInscription.AccumulatedImpactEnergyJoules:F0}J)\n" +
                $"Minecart Switch: Turnout [{(_shelterTrackSwitch.CurrentDirection == TrackSwitchDirection.Straight ? "STRAIGHT" : "DIVERGENT")}] | Brake: {_shelterTrackSwitch.ActiveBraking} (Dissipated: {_shelterTrackSwitch.KineticEnergyDissipatedJoules:F0}J, Brake Shoe: {_shelterTrackSwitch.BrakeShoeTemperatureK:F1}K)\n" +
                $"Cable Hoist: Spool [{_shelterCableHoistState.ActiveCableLengthMeters:F1}m / {_shelterCableHoist.MaxCableLengthMeters:F0}m] | Tension: {_shelterCableHoistState.CableTensionNewtons:F0} N (Yield: {_shelterCableHoistTelemetry.TensionToYieldRatio * 100:F1}%) | Brake: {_shelterCableHoistState.BrakeState} | Speed: {_shelterCableHoistState.CurrentSpeedMps:F2} m/s\n" +
                $"Gear Assembly: Ratio {_shelterGearAssembly.GearRatio:F1}:1 | In: {_shelterGearAssembly.InputRpm:F0} RPM, {_shelterGearAssembly.InputTorqueNm:F0} N·m | Out: {_shelterGearAssembly.OutputRpm:F0} RPM, {_shelterGearAssembly.OutputTorqueNm:F1} N·m (Eff: {_shelterGearAssembly.MeshingEfficiency * 100:F0}%) | Clutch: {(_shelterGearAssembly.IsEngaged ? "ENGAGED" : "DISENGAGED")}\n" +
                $"Steam Vent: {_shelterSteamVent.ReservoirPressureKPa:F0} kPa ({_shelterSteamVent.SteamTemperatureKelvin:F0}K) | Flow: {_shelterSteamVent.MassFlowRateKgPerSec:F1} kg/s | Turbine: {_shelterSteamVent.TurbineRpm:F0} RPM ({_shelterSteamVent.TurbinePowerOutputWatts / 1000.0f:F1} kW) | Relief: {(_shelterSteamVent.IsVenting ? "VENTING" : "CLOSED")} (Max: {_shelterSteamVent.ReliefValveThresholdKPa:F0} kPa)\n" +
                $"Cavern Acoustics: RT60: {_shelterAcoustics.ReverberationTimeRt60Sec:F1}s | Helmholtz: {_shelterAcoustics.HelmholtzResonanceHz:F1} Hz | Echo Delay: {_shelterAcoustics.EchoDelayMs:F0} ms (Wall: {_shelterAcoustics.NearestBoundaryDistanceM:F0}m) | Resonance: {(_shelterAcoustics.IsActive ? "ACTIVE" : "DAMPED")}\n" +
                $"Cavern Impulse Reverb (Sabine/Eyring): RT60: {_shelterReverbParams.ReverberationTimeRt60Sec:F2}s | ITDG: {_shelterReverbParams.EarlyReflectionDelayMs:F1}ms | Wet: {_shelterReverbParams.WetMixRatio * 100f:F0}% | LPF Cutoff: {_shelterReverbParams.LowPassCutoffHz:F0}Hz | C80: {_shelterReverbParams.ClarityIndexC80Db:F1}dB [Model: {(_shelterReverbParams.IsEyringModelUsed == 1 ? "Eyring" : "Sabine")}]\n" +
                $"Geothermal Geyser: Ticks: {_geothermalGeyserEngine.TotalTicksExecuted} (60Hz) | Cells: {_geothermalGeyserEngine.TotalCells} | Peak Temp: {_geothermalGeyserEngine.GetCell(8, 1, 8).TemperatureK}K | Pressure: {_geothermalGeyserEngine.GetCell(8, 1, 8).PressureKPa:F1} kPa (0-Byte GC)\n" +
                $"Thermal Thermodynamics: Ticks: {_thermalThermodynamicsEngine.TotalTicksExecuted} (60Hz) | Quenched Obsidian: {_thermalThermodynamicsEngine.TotalObsidianFormed} | Ice Hoop Fractures: {_thermalThermodynamicsEngine.TotalRockFracturesFromIce} | Steam Flashes: {_thermalThermodynamicsEngine.TotalSteamFlashEvents}\n" +
                $"Universal Lattice Physics: Ticks: {_universalPhysicsEngine.TotalTicksExecuted} (60Hz) | Total Mass: {_universalPhysicsEngine.CalculateTotalMass()} | Law I Conservative Flux & Law II Yield (0-Alloc)\n" +
                $"Voxel Fracture & Cracking: Overlay Active: {_miningOverlay != null} | Version: {VoxelFractureContracts.ModuleVersion} | 10-Stage Micro-Fissure Crack Math (0-Alloc)\n" +
                $"Voxel Stratigraphy & Texturing: Version: {VoxelStratigraphyContracts.ModuleVersion} | Topsoil: {VoxelStratigraphyEngine.ClassifyLayer(MaterialId.SoilLoam)} | Granite: {VoxelStratigraphyEngine.ClassifyLayer(MaterialId.RockGranite)} (0-Alloc)\n" +
                $"Binaural Raytrace Acoustics: Gain L/R: [{_shelterBinauralAcoustics.LeftEarGain:F2} / {_shelterBinauralAcoustics.RightEarGain:F2}] | ITD: {_shelterBinauralAcoustics.InterauralDelayMs:F2}ms | Azimuth: {_shelterBinauralAcoustics.DominantAzimuthDeg:F0}° | Rays: {_shelterBinauralAcoustics.ReflectionRayCount} | Diffuse: {_shelterBinauralAcoustics.DiffuseEnergyRatio * 100f:F0}%\n" +
                $"SIMD Greedy Mesher: Quads: {_simdMesherStats.MergedQuadCount} / {_simdMesherStats.RawFaceCount} raw ({_simdMesherStats.ReductionRatioPercent:F1}% face reduction) | 0-Alloc Bitboard\n" +
                $"Micro-Seismic Acoustics: Ticks: {_microSeismicEngine.SimulationTicks} (60Hz) | Canary Panic: {_microSeismicEngine.CanaryPanicSlider * 100f:F1}% (Alarm: {(_microSeismicEngine.CanaryAlarmActive ? "ACTIVE" : "CALM")}) | Runic Resonator: Risk {_microSeismicEngine.GetSensor(0).WarningRiskSlider * 100f:F0}% (Glow: {_microSeismicEngine.GetSensor(0).RunicGlowByte})\n" +
                $"Phase 10 Cavern Tensor: {_currentCavernBiomeBlend.Weights.DominantBiomeName} | Temp: {_currentCavernBiomeBlend.AmbientTemperatureK - 273.15f:F1}°C | Spore: {_currentCavernBiomeBlend.SporeDensity01 * 100f:F0}% | Reverb: {_currentCavernBiomeBlend.AcousticReverbScale:F2}x | Steam: {_currentCavernBiomeBlend.HydrothermalSteamFlux:F2}\n" +
                $"Phase 10 Colonist Logistics: {_colonistLogistics?.ColonistCount ?? 0} Active | Reserved Bins: {_colonistLogistics?.StockpilePool.CountReserved() ?? 0}/{_colonistLogistics?.StockpilePool.Capacity ?? 0} | Lead: {(_colonistLogistics != null ? _colonistLogistics.GetColonist(0).ActiveAction.ToString() : "Idle")} ({(_colonistLogistics != null ? _colonistLogistics.GetColonist(0).EffectiveWalkSpeedMps : 0f):F2} m/s) | 32B 0-Alloc\n" +
                $"Phase 11 SimBot Playtester: {(_simBotHarness != null ? $"Pos ({_simBotHarness.Position.X:F1},{_simBotHarness.Position.Y:F1},{_simBotHarness.Position.Z:F1}) | Dist: {_simBotHarness.BuildReport().TotalDistanceMeters:F1}m | WP: {_simBotHarness.BuildReport().WaypointsReached} | Seams: {_simBotHarness.Telemetry.SeamCrackViolations}" : "Offline")}\n" +
                $"Subterranean Portals & Grammars: Portals: {_chunkPortalGraph.PortalCount} | Max Cantilever Span: 32m (DF Physics) | 0-Alloc Navigation\n" +
                $"Procedural Kinematics: Spine Stability: {_heroSpineBalance.PosturalStability * 100f:F1}% | Grounded: {_heroSpineBalance.IsGrounded} | Leg IK Reachable: {_heroLegIkResult.IsReachable} (Bend: {_heroLegIkResult.BendAngleRad * 180f / MathF.PI:F0}°) | 0-Alloc Analytical IK\n" +
                $"Vertical Shaft Transit: Shafts: {_verticalShaftRouter.ShaftCount} | Modality: Ladder | Transit Time: {_shelterShaftTransit.DurationSeconds:F1}s | Energy: {_shelterShaftTransit.EnergyCostJoules:F0} J | 0-Alloc Transit\n" +
                $"Volumetric Wave Acoustics: SPL: {_heroAcousticSample.PerceivedDecibelsSpl:F1} dB | Occlusion: {_heroAcousticSample.OcclusionFactor * 100f:F0}% | RMS: {_heroAcousticSample.PerceivedAmplitudeRms:F3} Pa | Reverb Energy: {_heroAcousticSample.ReverberationEnergy:F2} (Grid: {_volumetricAcoustics.DimX}x{_volumetricAcoustics.DimY}x{_volumetricAcoustics.DimZ})\n" +
                $"Granular Talus: Repose: {_shelterTalusSlope.SettledReposeAngleDeg:F1}° (Max: 40°) | Volume: {_shelterTalusSlope.TotalStoredVolumeM3:F1} m³ | Slump Vel: {_shelterAvalancheTelemetry.MeanSlumpVelocityMps:F2} m/s | Impact: {_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0} N | Aprons: {_shelterAvalancheTelemetry.TalusApronCount}\n" +
                $"Fluvial Slurry: Flow: {_fluvialSlurrySample.FlowVelocityMps:F1} m/s | Silt: {_fluvialSlurrySample.SuspendedSiltMassKg:F1} kg | Viscosity: {_fluvialSlurrySample.DynamicViscosityPaS * 1000f:F2} mPa·s | Eroded: {_fluvialSlurryTelemetry.TotalErodedMassKg:F0} kg | Deposited: {_fluvialSlurryTelemetry.TotalDepositedMassKg:F0} kg | Fans: {_fluvialSlurryTelemetry.DepositionFanCount}\n" +
                $"Creatures: Predator [{predState}], Prey 1 [{prey1State}], Prey 2 [{prey2State}], Scavenger [{scavState}]\n" +
                $"Colonist Pawn: Job [{_colonistJobDriver?.CurrentJob}] (Queued Orders: {_queuedColonistOrderCount}) | Mood: {_colonistCurrentMood * 100:F0}% | Trauma: -{TraumaAndCatharsisSystem.CalculateNetTraumaMoodPenalty(_colonistTraumas, (long)_currentSimMicroTick):F1} | Social({(_lastSocialInteractionType)}): {_colonistOpinionOfHero:+0.0;-0.0} | Break: {colonistBreak}\n" +
                $"Storyteller: {_storyteller.Personality} | Tension: {_storyteller.CurrentTension * 100f:F0}% | ThreatPts: {_lastStorytellerThreatPoints:F0} | Wealth: {_lastColonyWealth:F0} | LastIncident: {_lastStorytellerIncident.IncidentId} | EvoBots: {(_evoActive ? $"Gen {_evoGenSnapshot} ({_evoReachedSnapshot}/{_evoActiveSnapshot})" : "Idle (/evo start)")}\n" +
                $"Elder Teaching: {(_elderTeaching.IsActivelyTeaching == 1 ? "Active Mentorship" : (_elderTeaching.FatigueHaltTriggered == 1 ? "Fatigued (Resting)" : "Idle"))} | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}% | Joy: {_elderTeaching.CumulativeJoyAccumulator:F1} | Habit: {_elderTeaching.TeachingHabitStrength * 100:F0}% | Lessons: {_elderTeaching.TotalLessonsDelivered} [/teach to mentor]\n" +
                $"{hotbarStr}\n" +
                $"{strikerTelemetry}\n" +
                $"Targeted Block: {_targetedBlockTelemetry}\n" +
                $"Targeted Entity: {_targetedEntityTelemetry}\n" +
                $"Striker Mining: {_lastMiningFeedback}\n" +
                $"Narrator Storyteller: {_lastNarratorNarration} [Tone: {_lastNarratorEmotion}]\n" +
                $"{_musicManager?.StatusSummary ?? ""}\n" +
                $"Actions: [Esc] Pause Menu | [F3] Toggle Diagnostics | [1-8] Hotbar | [Right-Click Anvil/Grindstone] Maintenance | [T / /] Command Chat | [Left-Click] Strike/Mine | [Right-Click] Place/Plant Seed\n" +
                $"Commander: WASD Pan | Q/E or Ctrl+Wheel Z-Slice | Scroll Zoom | Right-Drag Orbit\n" +
                $"Hero: Mouse Look | WASD Move | Space Jump | Shift Sprint (60Hz Swept AABB Physics)";
        }

        if (_landmarkCompassLabel != null && _cameraController != null)
        {
            Vector3 heroPos = _cameraController.HeroPosition;
            Vector3 shelterTarget = _shelterCenterPos;
            Vector3 damTarget = ResolveTestScenarioSpawn("dam") ?? _shelterCenterPos;
            Vector3 talusTarget = ResolveTestScenarioSpawn("talus") ?? _shelterCenterPos;
            Vector3 forgeTarget = ResolveTestScenarioSpawn("forge") ?? _shelterCenterPos;
            Vector3 shaftTarget = ResolveTestScenarioSpawn("shaft") ?? _shelterCenterPos;
            float distDam = heroPos.DistanceTo(damTarget);
            float distTalus = heroPos.DistanceTo(talusTarget);
            float distShelter = heroPos.DistanceTo(shelterTarget);
            float distForge = heroPos.DistanceTo(forgeTarget);
            float distShaft = heroPos.DistanceTo(shaftTarget);
            _landmarkCompassLabel.Text = $"🧭 Pos: ({heroPos.X:F0}, {heroPos.Y:F0}, {heroPos.Z:F0}) | 🏠 Shelter: {distShelter:F0}m | 🌊 Dam: {distDam:F0}m | 🏔️ Talus: {distTalus:F0}m | ⚒️ Forge: {distForge:F0}m | 🕳️ Shaft: {distShaft:F0}m | [F4] Scenarios";
        }

        if (_cameraController != null && _miniMapHud != null)
        {
            float cameraYaw = _cameraController.Camera?.Rotation.Y ?? 0f;
            Vector3 heroPos = _cameraController.HeroPosition;

            if (_colonyExploration != null)
            {
                _activeVisionCircleCount = 0;
                // 1. Hero avatar vision circle (16m radius)
                _activeVisionCircles[_activeVisionCircleCount++] = new UnitVisionCircle(
                    (int)MathF.Floor(heroPos.X),
                    (int)MathF.Floor(heroPos.Z),
                    16,
                    0);

                // 2. Colonist pawn vision circle (14m radius)
                if (_creatureAgents != null && _creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
                {
                    _activeVisionCircles[_activeVisionCircleCount++] = new UnitVisionCircle(
                        (int)MathF.Floor(_creatureAgents[4].Position.X),
                        (int)MathF.Floor(_creatureAgents[4].Position.Z),
                        14,
                        1);
                }

                // Batch reveal across 2D colony exploration bitmask
                _colonyExploration.RevealVisionCircles(
                    _activeVisionCircles.AsSpan(0, _activeVisionCircleCount),
                    demotePreviousActive: true);

                _miniMapHud.UpdateUnitVisionCircles(_activeVisionCircles.AsSpan(0, _activeVisionCircleCount));
            }

            _miniMapHud.UpdatePlayerTracking(heroPos, cameraYaw);
        }

        if (_autoCaptureFowProof)
        {
            ProcessMainWorldFowProofCapture();
        }

        if (_autoCaptureBuildingModeProof)
        {
            ProcessMainWorldBuildingModeProofCapture();
        }

        if (_autoCaptureVisualParityProof)
        {
            ProcessMainWorldVisualParityProofCapture();
        }

        if (_autoCaptureElvenCanopyProof)
        {
            ProcessMainWorldElvenCanopyProofCapture();
        }

        if (_autoCaptureCombatProof)
        {
            ProcessMainWorldCombatProofCapture();
        }

        if (_autoCaptureMicroVoxelProof)
        {
            ProcessMicroVoxelProofCapture();
        }

        if (_autoCaptureAtmosfarProof)
        {
            ProcessAtmosfarProofCapture();
        }

        if (_autoCaptureHorizonProof)
        {
            ProcessMainWorldHorizonProofCapture();
        }

        if (_autoCaptureMinimapProof)
        {
            ProcessMainWorldMinimapProofCapture();
        }

        if (_autoCaptureHotbarProof)
        {
            ProcessMainWorldHotbarProofCapture();
        }

        if (_autoCaptureMatrixRelayProof)
        {
            ProcessMainWorldMatrixRelayProofCapture();
        }

        if (_autoCaptureHistoryTourProof)
        {
            ProcessMainWorldHistoryTourProofCapture();
        }

        if (_autoCaptureContainerProof)
        {
            ProcessMainWorldContainerProofCapture();
        }

        if (_autoCaptureForgeProof)
        {
            ProcessMainWorldForgeProofCapture();
        }

        if (_autoCaptureSmeltingProof)
        {
            ProcessMainWorldSmeltingProofCapture();
        }

        if (_autoCaptureAlembicProof)
        {
            ProcessMainWorldAlembicProofCapture();
        }

        if (_autoCapturePharmacokineticsProof)
        {
            ProcessMainWorldPharmacokineticsProofCapture();
        }

        if (_autoCaptureSporeMaskProof)
        {
            ProcessMainWorldSporeMaskProofCapture();
        }

        if (_autoCaptureSunkenSeaFlowProof)
        {
            ProcessMainWorldSunkenSeaFlowProofCapture();
        }

        if (_autoCaptureTradeDepotProof)
        {
            ProcessMainWorldTradeDepotProofCapture();
        }

        if (_autoCaptureThermocoupleProof)
        {
            ProcessMainWorldThermocoupleProofCapture();
        }

        if (_autoCaptureCrossbowProof)
        {
            ProcessMainWorldCrossbowProofCapture();
        }

        if (_autoCaptureDrainageProof)
        {
            ProcessMainWorldDrainageProofCapture();
        }

        if (_autoCaptureColonistThoughtProof)
        {
            ProcessMainWorldColonistThoughtProofCapture();
        }

        if (_autoCaptureLizardProof)
        {
            ProcessMainWorldLizardProofCapture();
        }

        if (_autoCaptureFramingProof)
        {
            ProcessMainWorldFramingProofCapture();
        }

        if (_autoCaptureMechanismsProof)
        {
            ProcessMainWorldMechanismsProofCapture();
        }

        if (_autoCaptureSporeLightProof)
        {
            ProcessMainWorldSporeLightProofCapture();
        }

        if (_autoCaptureRunesmithingProof)
        {
            ProcessMainWorldRunesmithingProofCapture();
        }

        if (_autoCaptureMinecartSwitchProof)
        {
            ProcessMainWorldMinecartSwitchProofCapture();
        }

        if (_autoCaptureGearAssemblyProof)
        {
            ProcessMainWorldGearAssemblyProofCapture();
        }

        if (_autoCaptureSteamVentProof)
        {
            ProcessMainWorldSteamVentProofCapture();
        }

        if (_autoCaptureAcousticEchoProof)
        {
            ProcessMainWorldAcousticEchoProofCapture();
        }

        if (_autoCaptureVolumetricAcousticsProof)
        {
            ProcessMainWorldVolumetricAcousticsProofCapture();
        }

        if (_autoCaptureWeatherProof)
        {
            ProcessMainWorldWeatherProofCapture();
        }

        if (_autoCaptureCloudProof)
        {
            ProcessMainWorldCloudProofCapture();
        }

        if (_autoCaptureSimBotProof)
        {
            ProcessMainWorldSimBotProofCapture();
        }
        if (_autoCaptureLandscapeProof)
        {
            ProcessMainWorldLandscapeProofCapture();
        }
        if (_autoCaptureDetonateProof)
        {
            ProcessMainWorldDetonateProofCapture();
        }
        if (_autoCaptureTornadoProof)
        {
            ProcessMainWorldTornadoProofCapture();
        }

        if (_autoCaptureSlurryProof)
        {
            ProcessMainWorldSlurryProofCapture();
        }

        if (_autoCaptureCavernReverbProof)
        {
            ProcessMainWorldCavernReverbProofCapture();
        }

        if (_autoCaptureGeothermalGeyserProof)
        {
            ProcessMainWorldGeothermalGeyserProofCapture();
        }

        if (_autoCaptureCableHoistProof)
        {
            ProcessMainWorldCableHoistProofCapture();
        }

        if (_autoCaptureTalusAvalancheProof)
        {
            ProcessMainWorldTalusAvalancheProofCapture();
        }

        if (_autoCaptureDualContourProof)
        {
            ProcessMainWorldDualContourProofCapture();
        }

        if (_autoCaptureMagicSlidersProof)
        {
            ProcessMainWorldMagicSlidersProofCapture();
        }

        if (_autoQuitSimulation)
        {
            _autoCaptureFrameCountdown--;
            if (_autoCaptureFrameCountdown <= 0)
            {
                SafeQuitAutomatedCapture($"[MainWorld] Automated headless simulation completed {_autoQuitAfterFrames} ticks. Quitting.");
            }
        }
    }
}
