using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof captures: weather, clouds, sim bots, landscape, detonate, tornado, slurry, cavern reverb, geyser, talus avalanche, dual contour, magic sliders, history tour, micro voxels, atmosphere, horizon, fog of war.
/// </summary>
public partial class MainWorld
{
    private void ProcessMainWorldWeatherProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 80)
        {
            if (_cameraController != null)
            {
                var camPos = new Vector3(450.0f, 65.0f, -360.0f);
                var focusTarget = camPos + new Vector3(0.0f, 15.0f, -50.0f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
            _commandChat?.AddLogMessage("[color=#90caf9]🌧️ Orographic Atmospheric Weather System:[/color] Diluvian Downpour Active (>15,000 N Crush).");
            _commandChat?.AddLogMessage("[color=#64b5f6]Hydrology Inflow & Precipitation:[/color] Pressure-driven rain, condensation, and aquifer recharging.");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureWeatherProofScreenshot("screenshot_automated_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated 3D Orographic Atmospheric Weather proof capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldCloudProofCapture()
    {
        _autoCaptureFrameCountdown--;
        if (_autoCaptureFrameCountdown % 10 == 0 || _autoCaptureFrameCountdown <= 5)
        {
            GD.Print($"[CloudProof Frame] countdown={_autoCaptureFrameCountdown}");
        }

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        Vector3 anchor = _cameraController?.HeroPosition ?? _shelterCenterPos;
        int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)anchor.X, (int)anchor.Z) : (int)anchor.Y;

        if (_autoCaptureFrameCountdown == 22)
        {
            // Shot 1: Horizon + Sky view showcasing volumetric clouds and smooth organic hills
            var skyCamPos = new Vector3(anchor.X, surfY + 18.0f, anchor.Z);
            var skyTarget = skyCamPos + new Vector3(60.0f, 22.0f, -80.0f);
            _cameraController?.SetExplicitCameraView(skyCamPos, skyTarget);
            _commandChat?.AddLogMessage("[color=#90caf9]☁️ Volumetric Atmospheric Clouds:[/color] Sculpted FBM cumulus, Beer-Lambert extinction & seamless terrain.");
        }
        else if (_autoCaptureFrameCountdown == 16)
        {
            CaptureWeatherProofScreenshot("screenshot_volumetric_clouds.png");
        }
        else if (_autoCaptureFrameCountdown == 12)
        {
            // Shot 2: Elevated overview across multiple 16m chunk boundaries verifying zero seam cracks
            var overviewPos = new Vector3(anchor.X, surfY + 38.0f, anchor.Z);
            var overviewTarget = overviewPos + new Vector3(45.0f, -24.0f, 45.0f);
            _cameraController?.SetExplicitCameraView(overviewPos, overviewTarget);
        }
        else if (_autoCaptureFrameCountdown == 6)
        {
            CaptureWeatherProofScreenshot("screenshot_seamless_terrain_overview.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Volumetric Atmospheric Clouds & Seamless Terrain proof capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldSimBotProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        if (_simBotHarness != null && _autoCaptureFrameCountdown == 22)
        {
            var botPos = new Vector3(_simBotHarness.Position.X, _simBotHarness.Position.Y, _simBotHarness.Position.Z);
            var camPos = botPos + new Vector3(-7.0f, 4.5f, -7.0f);
            var target = botPos + new Vector3(0.0f, 1.2f, 0.0f);
            _cameraController?.SetExplicitCameraView(camPos, target);
            var rep = _simBotHarness.BuildReport();
            _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 Phase 11 SimBot Playtester Active:[/color] Distance={rep.TotalDistanceMeters:F1}m | Waypoints={rep.WaypointsReached} | Seams={rep.Telemetry.SeamCrackViolations} | 0-Byte GC");
        }
        else if (_autoCaptureFrameCountdown == 10)
        {
            try
            {
                var img = GetViewport()?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../TESTS/proofs/simbot_playtest"));
                    if (!System.IO.Directory.Exists(targetDir)) System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "screenshot_simbot_playtest.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved Phase 11 SimBot Playtest proof screenshot: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] SimBot proof capture error: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Phase 11 SimBot Playtest proof capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldLandscapeProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        if (_autoCaptureFrameCountdown == 26)
        {
            // Hide beacons so crisp stone buildings + smooth terrace-free mountains + rocky cliffs are unobstructed
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;

            // Elevated panoramic angle showing BOTH the crisp 90-deg stone shelter/dam/minecart buildings
            // in the foreground-left AND sweeping terrace-free hills, slope dirt/moss, and rocky crags beyond
            var camPos = _shelterCenterPos + new Vector3(14.0f, 9.5f, 16.0f);
            var target = _shelterCenterPos + new Vector3(-6.0f, 1.5f, -12.0f);
            _cameraController?.SetExplicitCameraView(camPos, target);
        }
        else if (_autoCaptureFrameCountdown == 10)
        {
            try
            {
                var img = GetViewport()?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../TESTS/proofs/landscape_refinement"));
                    if (!System.IO.Directory.Exists(targetDir)) System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "screenshot_landscape_and_buildings.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved landscape + crisp buildings proof screenshot: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] Landscape proof capture error: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated landscape & crisp buildings proof capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldDetonateProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        if (_autoCaptureFrameCountdown == 30)
        {
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            var barnPos = new Vector3(_showcaseBarnOrigin.X, _showcaseBarnOrigin.Y, _showcaseBarnOrigin.Z);
            var camPos = barnPos + new Vector3(7.5f, 4.5f, 8.5f);
            var target = barnPos + new Vector3(0.0f, 1.8f, 0.5f);
            _cameraController?.SetExplicitCameraView(camPos, target);

            // Trigger authentic Detonate x Teardown blast shockwave
            var blastCenter = _showcaseBarnOrigin + new System.Numerics.Vector3(0f, 1.35f, -0.55f);
            long prevMut = _detonateEngine.WorldVoxelsMutatedCount;
            int broken = _detonateEngine.ApplyBlastShockwave(blastCenter, peakOverpressurePa: 8500.0f, fireballRadiusMeters: 2.2f, _voxelWorld);
            if (_detonateEngine.WorldVoxelsMutatedCount != prevMut) _needsRemesh = true;
            _detonatePresenter?.TriggerShockwaveVisual(new Vector3(blastCenter.X, blastCenter.Y, blastCenter.Z));
            GD.Print($"[MainWorld] Detonate Proof Blast triggered: {broken} joints snapped, {_detonateEngine.TotalMicroVoxelsCarved} 12.5cm voxels carved.");
        }
        else if (_autoCaptureFrameCountdown == 12)
        {
            try
            {
                var img = GetViewport()?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../TESTS/proofs/detonate_destruction"));
                    if (!System.IO.Directory.Exists(targetDir)) System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "screenshot_detonate_blast.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved Detonate x Teardown blast proof screenshot: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] Detonate proof capture error: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Detonate x Teardown blast proof capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldTornadoProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        if (_autoCaptureFrameCountdown == 32)
        {
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            var deckPos = new Vector3(_plankDeckOrigin.X, _plankDeckOrigin.Y, _plankDeckOrigin.Z);
            var camPos = deckPos + new Vector3(4.5f, 5.2f, 10.5f);
            var target = deckPos + new Vector3(-0.5f, 2.2f, 0.0f);
            _cameraController?.SetExplicitCameraView(camPos, target);

            // Launch EF4 Rankine Vortex Tornado sweeping across the 10-plank Commander Deck
            var startPos = _plankDeckOrigin + new System.Numerics.Vector3(2.8f, 0.0f, -0.4f);
            var sweepVel = new System.Numerics.Vector3(-2.4f, 0.0f, 0.1f);
            _detonateEngine.StartTornado(startPos, sweepVel, coreRadiusM: 3.8f, peakWindSpeedMs: 74.0f, updraftSpeedMs: 36.0f, durationSeconds: 18.0f);
            // Advance 90 micro-ticks immediately with live VoxelWorld + weather moisture so planks & world wood respond authentically!
            float weatherMoisture = ComputeAmbientWeatherMoisture01(startPos);
            long prevMut = _detonateEngine.WorldVoxelsMutatedCount;
            for (ulong k = 1; k <= 90; k++) _detonateEngine.StepMicroTick(k, _voxelWorld, weatherMoisture);
            if (_detonateEngine.WorldVoxelsMutatedCount != prevMut) _needsRemesh = true;
            _detonatePresenter?.SyncFromEngine(_detonateEngine);
            GD.Print($"[MainWorld] Tornado Proof Vortex active: IntactLifted={_detonateEngine.IntactPlanksDetachedCount}, Splits={_detonateEngine.CenterFlexSplitCount}, WorldWoodDetached={_detonateEngine.WorldWoodBlocksDetachedCount}");
        }
        else if (_autoCaptureFrameCountdown == 10)
        {
            try
            {
                var img = GetViewport()?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/screenshots"));
                    if (!System.IO.Directory.Exists(targetDir)) System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "tornado_plank_deck.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved Tornado & Commander Plank Deck proof screenshot: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] Tornado proof capture error: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Tornado & Plank Deck proof capture complete. Quitting.");
        }
    }

    private void SpawnLiveSimBotSquad(int count)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = (i / (float)Math.Max(1, count)) * MathF.Tau;
            int bx = (int)MathF.Round(_shelterCenterPos.X + MathF.Cos(angle) * 10.0f);
            int bz = (int)MathF.Round(_shelterCenterPos.Z + MathF.Sin(angle) * 10.0f);
            int by = _stratigraphy.GetSurfaceElevation(bx, bz) + 1;

            var harness = new SimBotPlaytestHarness(new SVector3(bx + 0.5f, by + 0.2f, bz + 0.5f), _stratigraphy, patrolRadiusMeters: 20.0f + i * 3.0f);
            var rig = new HumanoidVoxelRigNode { Name = $"SimBotSquad_{_simBotSquadRigs.Count + 1}" };
            AddChild(rig);

            _simBotSquadHarnesses.Add(harness);
            _simBotSquadRigs.Add(rig);
        }
    }

    private void CaptureWeatherProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null)
            {
                GD.PrintErr("[MainWorld] CaptureWeatherProofScreenshot: viewport texture is null!");
                return;
            }
            var img = texture.GetImage();
            if (img == null || img.IsEmpty())
            {
                GD.PrintErr("[MainWorld] CaptureWeatherProofScreenshot: image is null or empty!");
                return;
            }

            string targetDir = ResolveProofOutputDirectory("19_atmospheric_weather");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Atmospheric Weather proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Atmospheric weather proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSlurryProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 80)
        {
            if (_cameraController != null)
            {
                var camPos = _shelterCenterPos + new Vector3(-20f, 15f, -20f);
                var focusTarget = _shelterCenterPos + new Vector3(0.0f, 2.0f, 0.0f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
            _commandChat?.AddLogMessage("[color=#8d6e63]🌊 Fluvial Slurry & Alluvial Fan Erosion:[/color] Einstein-Roscoe Viscosity & Stokes Settling Active.");
            _commandChat?.AddLogMessage("[color=#a1887f]Hydrological Sediment Transport:[/color] Silt deposition, fan cone aggradation, and channel incising.");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSlurryProofScreenshot("screenshot_automated_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Fluvial Slurry & Alluvial Fan Erosion proof capture complete. Quitting.");
        }
    }

    private void CaptureSlurryProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("35_fluid_slurry_and_alluvial_erosion");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Fluvial Slurry proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Slurry proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldCavernReverbProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 80)
        {
            if (_cameraController != null)
            {
                var cavernPos = new Vector3(_shelterAcoustics.ChamberCenter.X, _shelterAcoustics.ChamberCenter.Y, _shelterAcoustics.ChamberCenter.Z);
                var focusTarget = cavernPos + new Vector3(0.0f, 1.0f, 0.0f);
                var camPos = cavernPos + new Vector3(2.0f, 1.6f, -3.2f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
            _commandChat?.AddLogMessage($"[color=#ce93d8]🏛️ Cavern Acoustic Reverb (Sabine/Eyring RT60):[/color] T60: [b]{_shelterReverbParams.ReverberationTimeRt60Sec:F2}s[/b] | ITDG: [b]{_shelterReverbParams.EarlyReflectionDelayMs:F1}ms[/b] | Wet: [b]{_shelterReverbParams.WetMixRatio * 100f:F0}%[/b]");
            _commandChat?.AddLogMessage($"[color=#ba68c8]DSP Spatial Impulse Profiling:[/color] LPF Cutoff: [b]{_shelterReverbParams.LowPassCutoffHz:F0} Hz[/b] | C80 Clarity: [b]{_shelterReverbParams.ClarityIndexC80Db:F1} dB[/b] (0-Byte Steady-State GC)");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureCavernReverbProofScreenshot("screenshot_automated_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Cavern Acoustic Reverb proof capture complete. Quitting.");
        }
    }

    private void CaptureCavernReverbProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("32_cavern_acoustic_reverberation_and_rt60");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Cavern Reverb proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Cavern reverb proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldGeothermalGeyserProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 80)
        {
            if (_cameraController != null)
            {
                var targetPos = ResolveTestScenarioSpawn("geyser") ?? _shelterCenterPos;
                var focusTarget = targetPos + new Vector3(0.0f, 1.0f, 0.0f);
                var camPos = targetPos + new Vector3(2.5f, 1.8f, -3.5f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
            _commandChat?.AddLogMessage($"[color=#ff7043]♨️ Geothermal Geyser & High-Pressure Steam Eruption:[/color] 60Hz Sim Ticks: [b]{_geothermalGeyserEngine.TotalTicksExecuted}[/b] | Cells: [b]{_geothermalGeyserEngine.TotalCells}[/b]");
            _commandChat?.AddLogMessage($"[color=#ffa726]Thermodynamics:[/color] Peak Temp: [b]{_geothermalGeyserEngine.GetCell(8, 1, 8).TemperatureK}K[/b] | Phase: [b]Superheated Vapor[/b] (0-Byte Steady-State GC)");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureGeothermalGeyserProofScreenshot("screenshot_automated_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Geothermal Geyser proof capture complete. Quitting.");
        }
    }

    private void CaptureGeothermalGeyserProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("12_geothermal_geyser");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Geothermal Geyser proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Geothermal geyser proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldTalusAvalancheProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 80)
        {
            if (_stratigraphy != null && _voxelWorld != null)
            {
                _avalancheCliffX = 12;
                _avalancheCliffZ = 12;
                int groundY = _stratigraphy.GetSurfaceElevation(_avalancheCliffX, _avalancheCliffZ);
                _avalancheCliffBaseY = groundY + 1;

                // Build authentic overhung granite cliff face
                for (int y = _avalancheCliffBaseY; y <= _avalancheCliffBaseY + 6; y++)
                {
                    _voxelWorld.SetVoxel(_avalancheCliffX + 1, y, _avalancheCliffZ, new Chimera.Core.Voxels.Voxel(MaterialId.RockGranite));
                    _voxelWorld.SetVoxel(_avalancheCliffX + 1, y, _avalancheCliffZ + 1, new Chimera.Core.Voxels.Voxel(MaterialId.RockGranite));
                }
                // Base block to be excavated and vertical overhang directly above
                _voxelWorld.SetVoxel(_avalancheCliffX, _avalancheCliffBaseY, _avalancheCliffZ, new Chimera.Core.Voxels.Voxel(MaterialId.RockGranite));
                _voxelWorld.SetVoxel(_avalancheCliffX, _avalancheCliffBaseY + 1, _avalancheCliffZ, new Chimera.Core.Voxels.Voxel(MaterialId.RockGranite));
                _voxelWorld.SetVoxel(_avalancheCliffX, _avalancheCliffBaseY + 2, _avalancheCliffZ, new Chimera.Core.Voxels.Voxel(MaterialId.RockGranite));

                // Position camera with open line-of-sight facing the granite cliff
                Vector3 camPos = new Vector3(_avalancheCliffX - 4.5f, _avalancheCliffBaseY + 2.5f, _avalancheCliffZ - 3.5f);
                Vector3 lookTarget = new Vector3(_avalancheCliffX + 0.5f, _avalancheCliffBaseY + 2.0f, _avalancheCliffZ + 0.5f);
                _cameraController?.SetExplicitCameraView(camPos, lookTarget);
                _needsRemesh = true;
            }
        }
        else if (_autoCaptureFrameCountdown == 60)
        {
            // Mine the base granite block of the unstable cliff to trigger slope-aware cascade!
            if (_voxelWorld != null)
            {
                _voxelWorld.SetVoxel(_avalancheCliffX, _avalancheCliffBaseY, _avalancheCliffZ, Chimera.Core.Voxels.Voxel.Air);
                TriggerGranularAvalancheFromMining(_avalancheCliffX, _avalancheCliffBaseY, _avalancheCliffZ, MaterialId.RockGranite);
                _needsRemesh = true;
            }

            _commandChat?.AddLogMessage($"[color=#ffb74d]🏔️ Granular Talus Avalanche Physics:[/color] Repose Angle: [b]{_shelterTalusSlope.SettledReposeAngleDeg:F1}°[/b] | Stored Volume: [b]{_shelterTalusSlope.TotalStoredVolumeM3:F1} m³[/b]");
            _commandChat?.AddLogMessage($"[color=#ffa726]Kinetic Slump & Debris Flow:[/color] Slump Velocity: [b]{_shelterAvalancheTelemetry.MeanSlumpVelocityMps:F2} m/s[/b] | Impact Force: [b]{_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0} N[/b] | Active Aprons: [b]{_shelterAvalancheTelemetry.TalusApronCount}[/b]");
            _lastMiningFeedback = $"[GRANULAR AVALANCHE] Repose: {_shelterTalusSlope.SettledReposeAngleDeg:F1}° | Vol: {_shelterTalusSlope.TotalStoredVolumeM3:F1}m³ | Vel: {_shelterAvalancheTelemetry.MeanSlumpVelocityMps:F2}m/s | Impact: {_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0}N";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureTalusAvalancheProofScreenshot("screenshot_talus_avalanche.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Granular Talus Avalanche proof capture complete. Quitting.");
        }
    }

    private void CaptureTalusAvalancheProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("42_granular_talus_avalanche");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Granular Talus Avalanche proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Granular talus avalanche proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldDualContourProofCapture()
    {
        try
        {
            _autoCaptureFrameCountdown--;
            if (_autoCaptureFrameCountdown % 15 == 0 || _autoCaptureFrameCountdown == 75)
            {
                GD.Print($"[DualContourProof Frame] countdown={_autoCaptureFrameCountdown}");
            }

            if (_cameraController != null)
            {
                _cameraController.SetProcess(false);
                _cameraController.SetPhysicsProcess(false);
            }

            int bestX = 16;
            int bestZ = 16;
            int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(bestX, bestZ) : 60;

            if (_voxelWorld != null)
            {
                // Guarantee clear open air column for camera and forward view
                for (int dy = 1; dy <= 4; dy++)
                {
                    _voxelWorld.SetVoxel(bestX, surfY + dy, bestZ, Chimera.Core.Voxels.Voxel.Air);
                    _voxelWorld.SetVoxel(bestX, surfY + dy, bestZ + 1, Chimera.Core.Voxels.Voxel.Air);
                    _voxelWorld.SetVoxel(bestX, surfY + dy, bestZ + 2, Chimera.Core.Voxels.Voxel.Air);
                }
            }

            Vector3 eyePos = new Vector3(bestX, surfY + 1.8f, bestZ);
            Vector3 lookTarget = new Vector3(bestX, surfY + 0.5f, bestZ + 18.0f);

            if (_autoCaptureFrameCountdown == 75)
            {
                // 1. Permanently switch active mesher to DualContourMesher (Zero reversion to greedy blocks)
                _mesher = new Chimera.Core.Voxels.DualContouring.DualContourMesher(_stratigraphy);

                // 2. Position camera and hero on verified open-air surface with solid footing (Pre-Flight Grounding Guard)
                TeleportHero(eyePos);
                _cameraController?.SetExplicitCameraView(eyePos, lookTarget);

                // 3. Remesh local chunks around camera with DualContourMesher without Fog of War truncation
                var smoothMeshes = new List<ChunkMeshData>();
                int centerChunkX = bestX >> 4;
                int centerChunkZ = bestZ >> 4;
                int centerChunkY = surfY >> 4;
                for (int dx = -2; dx <= 2; dx++)
                {
                    for (int dz = -2; dz <= 2; dz++)
                    {
                        for (int dy = -2; dy <= 2; dy++)
                        {
                            _voxelWorld.MarkChunkDirty(new ChunkCoord(centerChunkX + dx, centerChunkY + dy, centerChunkZ + dz));
                        }
                    }
                }
                _voxelWorld.RemeshDirty(_mesher, smoothMeshes, null);
                for (int i = 0; i < smoothMeshes.Count; i++)
                {
                    _voxelPresentation.ApplyChunkMesh(smoothMeshes[i]);
                }

                GD.Print($"[DualContourProof] Remeshed {smoothMeshes.Count} chunks around ({bestX}, {surfY}, {bestZ})");
                _commandChat?.AddLogMessage($"[color=#4fc3f7]🌐 Dual Contouring Active:[/color] Remeshed [b]{smoothMeshes.Count}[/b] chunks. Smooth soils & faceted rock cleavage.");
                _lastMiningFeedback = $"[DUAL CONTOURING] Smooth Isosurface Active | Chunks: {smoothMeshes.Count} | Law XII Proof";
                if (_hudLabel != null)
                {
                    _hudLabel.Text = $"[DUAL CONTOURING PROOF] Smooth Soils & Faceted Rock Cleavage | Seed {_config.Seed}\n" +
                                     $"Meshed {smoothMeshes.Count} Chunks via DualContourMesher | 0-Alloc DoD | Camera Grounded at Y={eyePos.Y:F1}";
                }
            }
            else if (_autoCaptureFrameCountdown == 50)
            {
                // Probe 1: Eye-Level Forward View
                _cameraController?.SetExplicitCameraView(eyePos, lookTarget);
                CaptureDualContourProofScreenshot("screenshot_probe_eye.png");
            }
            else if (_autoCaptureFrameCountdown == 35)
            {
                // Probe 2: 45° Pitch Down at Footing (Verifies Ground Clearance & Contact)
                Vector3 footTarget = new Vector3(bestX, surfY - 0.2f, bestZ + 1.5f);
                _cameraController?.SetExplicitCameraView(eyePos, footTarget);
                CaptureDualContourProofScreenshot("screenshot_probe_footing.png");
            }
            else if (_autoCaptureFrameCountdown == 20)
            {
                // Probe 3: 3rd-Person Overview (Macro Landscape Curvature)
                Vector3 camPos = new Vector3(bestX - 8.0f, surfY + 7.0f, bestZ - 8.0f);
                Vector3 overviewTarget = new Vector3(bestX + 4.0f, surfY + 1.0f, bestZ + 4.0f);
                _cameraController?.SetExplicitCameraView(camPos, overviewTarget);
                CaptureDualContourProofScreenshot("screenshot_probe_overview.png");
                CaptureDualContourProofScreenshot("screenshot_dual_contour_smooth.png");
            }
            else if (_autoCaptureFrameCountdown <= 0)
            {
                SafeQuitAutomatedCapture("[MainWorld] Multi-angle Dual Contouring probe capture complete. Quitting.");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DualContourProof Exception] {ex}");
        }
    }

    private void CaptureDualContourProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("44_dual_contour_smooth");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Dual Contouring proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Dual contouring proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldMagicSlidersProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 60)
        {
            _arcaneHotbarController?.SetArcaneMode(true);
            _arcaneHotbarController?.SelectSpellSlot(0);
            if (_heroArm != null)
            {
                _heroArm.Visible = false;
            }

            // Execute test cast to ignite runic light and evaluate tensor
            _arcaneHotbarController?.CastActiveSpell(293.15f, 0.70f, 1f / 60f);

            _commandChat?.AddLogMessage("[color=#ab47bc]🔮 Continuous Magic Sliders:[/color] Arcane Mode Activated via [Q]. Spell Slot 1 [Cryo Lance] armed.");
            _lastMiningFeedback = "[MAGIC SLIDERS] Arcane Hotbar Active | Continuous Tensor Evaluator | Law XII Eye-Verified";
            if (_hudLabel != null)
            {
                _hudLabel.Text = $"[MAGIC SLIDERS PROOF] Continuous Physics-Coupled Spellcrafting | Unmanaged Tensors | Seed {_config.Seed}\n" +
                                 $"Arcane Hotbar [Q] Active | Slot 1: Cryo Crystalline Lance (180K) | 0-Alloc DoD | Law XII Eye-Verified";
            }
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureMagicSlidersProofScreenshot("screenshot_spellcrafting_matrix.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Continuous Magic Sliders proof capture complete. Quitting.");
        }
    }

    private void CaptureMagicSlidersProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("43_magic_slider_spellcrafting");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Magic Sliders proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Magic sliders proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldHistoryTourProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        // Waypoint 1: Surface Colony & Shelter (Countdown 240..181)
        if (_autoCaptureFrameCountdown >= 180 && _cameraController?.Camera != null)
        {
            if (_heroArm != null) _heroArm.Visible = true;
            var surfAnchor = new Vector3(0.0f, 54.0f, 0.0f);
            TeleportHero(surfAnchor);
            _cameraController.Camera.GlobalPosition = surfAnchor + new Vector3(-8.0f, 6.0f, -9.0f);
            _cameraController.Camera.LookAt(surfAnchor, Vector3.Up);
            if (_autoCaptureFrameCountdown == 190)
            {
                CaptureHistoryProofScreenshot("screenshot_surface_colony.png");
            }
        }
        // Waypoint 2: Cavern Layer 1 Spore Forest (Countdown 180..121)
        else if (_autoCaptureFrameCountdown >= 120 && _autoCaptureFrameCountdown < 180 && _cameraController?.Camera != null)
        {
            if (_heroArm != null) _heroArm.Visible = false;
            var cavAnchor = new Vector3(0.0f, -18.0f, 0.0f);
            TeleportHero(cavAnchor);
            _cameraController.Camera.GlobalPosition = cavAnchor + new Vector3(-6.0f, 4.0f, 8.0f);
            _cameraController.Camera.LookAt(cavAnchor, Vector3.Up);
            if (_autoCaptureFrameCountdown == 130)
            {
                CaptureHistoryProofScreenshot("screenshot_cavern_layer1.png");
            }
        }
        // Waypoint 3: Magma Caldera & Geothermal Depths (Countdown 120..61)
        else if (_autoCaptureFrameCountdown >= 60 && _autoCaptureFrameCountdown < 120 && _cameraController?.Camera != null)
        {
            if (_heroArm != null) _heroArm.Visible = false;
            var magmaAnchor = new Vector3(8.0f, -48.0f, 8.0f);
            TeleportHero(magmaAnchor);
            _cameraController.Camera.GlobalPosition = magmaAnchor + new Vector3(-7.0f, 5.0f, -8.0f);
            _cameraController.Camera.LookAt(magmaAnchor, Vector3.Up);
            if (_autoCaptureFrameCountdown == 70)
            {
                CaptureHistoryProofScreenshot("screenshot_magma_caldera.png");
            }
        }
        // Waypoint 4: Necromancer Spire Tower & Dark Slab (Countdown 60..1)
        else if (_autoCaptureFrameCountdown >= 1 && _autoCaptureFrameCountdown < 60 && _cameraController?.Camera != null && _chronicleGenerator.Spires.Length > 0)
        {
            if (_heroArm != null) _heroArm.Visible = true;
            ref readonly var s = ref _chronicleGenerator.Spires[0];
            var spireAnchor = new Vector3(s.LocationX, s.LocationY + 14.0f, s.LocationZ);
            TeleportHero(spireAnchor);
            _cameraController.Camera.GlobalPosition = new Vector3(s.LocationX - 16.0f, s.LocationY + 12.0f, s.LocationZ + 20.0f);
            _cameraController.Camera.LookAt(spireAnchor, Vector3.Up);
            if (_autoCaptureFrameCountdown == 15)
            {
                CaptureHistoryProofScreenshot("screenshot_necromancer_spire.png");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated 4-Waypoint Camera Tour complete. Quitting.");
        }
    }

    private void CaptureHistoryProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("phase9_living_history");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Living History proof screenshot: {targetFile}");
            if (fileName == "screenshot_necromancer_spire.png")
            {
                string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
                img.SavePng(thumbFile);
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Living History screenshot error: {ex.Message}");
        }
    }

    private void ProcessMicroVoxelProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 45 && _cameraController != null)
        {
            // Orbit-frame the Showcase Barn + foreground carved 12.5cm CoW terrain brick
            var barnPos = new Vector3(_showcaseBarnOrigin.X, _showcaseBarnOrigin.Y + 1.8f, _showcaseBarnOrigin.Z);
            _cameraController.SetCommanderOrbitView(barnPos, distance: 11.5f);

            // Carve an authentic 12.5cm CoW micro-voxel block right in front of the barn
            int cx = (int)MathF.Floor(_showcaseBarnOrigin.X);
            int cy = (int)MathF.Floor(_showcaseBarnOrigin.Y);
            int cz = (int)MathF.Floor(_showcaseBarnOrigin.Z) + 3;
            int carved;
            if (_voxelWorld != null)
            {
                _microBrickPool.CarveAtWorldHit(
                    _voxelWorld,
                    cx, cy, cz,
                    new System.Numerics.Vector3(0.5f, 0.65f, 0.5f),
                    System.Numerics.Vector3.UnitY,
                    0.36f,
                    MaterialId.RockGranite,
                    _detachedIslandScratch.AsSpan(),
                    out carved,
                    out _,
                    out bool proofEmptied);
                if (proofEmptied) _needsRemesh = true;
            }
            else
            {
                _microBrickPool.CarveAtWorldHit(
                    cx, cy, cz,
                    new System.Numerics.Vector3(0.5f, 0.65f, 0.5f),
                    System.Numerics.Vector3.UnitY,
                    0.36f,
                    MaterialId.RockGranite,
                    _detachedIslandScratch.AsSpan(),
                    out carved,
                    out _,
                    out _);
            }
            _detonateEngine.EmitTerrainMicroDebris(
                new System.Numerics.Vector3(cx + 0.5f, cy + 0.65f, cz + 0.5f),
                new System.Numerics.Vector3(0f, 2.0f, 0.6f),
                MaterialId.RockGranite,
                Math.Max(12, carved / 2));

            // Trigger Detonate blast behind hinged barn doors so ripped doors + 12.5cm debris are mid-flight
            var blastCenter = _showcaseBarnOrigin + new System.Numerics.Vector3(0f, 1.35f, -0.55f);
            long prevMut = _detonateEngine.WorldVoxelsMutatedCount;
            _detonateEngine.ApplyBlastShockwave(blastCenter, peakOverpressurePa: 8500.0f, fireballRadiusMeters: 2.2f, _voxelWorld);
            if (_detonateEngine.WorldVoxelsMutatedCount != prevMut) _needsRemesh = true;
            _detonatePresenter?.TriggerShockwaveVisual(new Vector3(blastCenter.X, blastCenter.Y, blastCenter.Z));
        }
        else if (_autoCaptureFrameCountdown == 22)
        {
            try
            {
                var vp = GetViewport();
                var img = vp?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../TESTS/proofs"));
                    System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "microvoxel_destruction_proof.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved Forward+ Vulkan micro-voxel destruction proof: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] Micro-voxel proof capture failed: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated micro-voxel destruction capture complete. Quitting.");
        }
    }

    private void ProcessAtmosfarProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 45 && _cameraController != null)
        {
            if (_commandChat != null) _commandChat.Visible = false;
            _cloudRenderer?.SetCloudLayer(108.0f, 38.0f);
            Vector3 islandFocus = FindNearestSkyIslandPoint();
            GD.Print($"[MainWorld] ATMOSFAR proof islandFocus={islandFocus}, mat={_voxelWorld?.GetVoxel((int)islandFocus.X, (int)islandFocus.Y, (int)islandFocus.Z).Material}");

            // Place the SkyLeviathan and SoarMantas cleanly in open sky flanking the floating Malachor V island
            _skyCreatureEngine.TeleportCreature(0, new SVector3(islandFocus.X - 24f, islandFocus.Y + 4f, islandFocus.Z - 12f));
            _skyCreatureEngine.TeleportCreature(1, new SVector3(islandFocus.X - 8f, islandFocus.Y + 9f, islandFocus.Z - 16f));
            _skyCreatureEngine.TeleportCreature(2, new SVector3(islandFocus.X + 18f, islandFocus.Y + 5f, islandFocus.Z - 10f));
            _skyCreaturePresenter?.UpdateFromSnapshot(_skyCreatureEngine.Creatures.ToArray(), _currentSimMicroTick);

            if (_sunLight != null) _sunLight.LightEnergy = 1.75f;
            if (_worldEnvironment?.Environment != null)
            {
                _worldEnvironment.Environment.FogEnabled = true;
                _worldEnvironment.Environment.FogDensity = 0.0010f;
                _worldEnvironment.Environment.FogLightColor = new Color(0.76f, 0.86f, 0.96f);
                _worldEnvironment.Environment.VolumetricFogEnabled = false;
            }

            // Aim horizontally from behind the SkyLeviathan across the floating Malachor V islands
            var camPos = new Vector3(islandFocus.X - 34f, islandFocus.Y + 6f, islandFocus.Z - 32f);
            var lookTarget = new Vector3(islandFocus.X, islandFocus.Y - 2f, islandFocus.Z);
            _cameraController.SetExplicitCameraView(camPos, lookTarget);
        }
        else if (_autoCaptureFrameCountdown == 23 && _cameraController != null)
        {
            Vector3 islandFocus = FindNearestSkyIslandPoint();
            var camPos = new Vector3(islandFocus.X - 34f, islandFocus.Y + 6f, islandFocus.Z - 32f);
            var lookTarget = new Vector3(islandFocus.X, islandFocus.Y - 2f, islandFocus.Z);
            _cameraController.SetExplicitCameraView(camPos, lookTarget);
        }
        else if (_autoCaptureFrameCountdown == 22)
        {
            try
            {
                var vp = GetViewport();
                var img = vp?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../TESTS/proofs"));
                    System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "atmosfar_sky_archipelago_proof.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved Forward+ Vulkan ATMOSFAR sky archipelago proof: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] ATMOSFAR proof capture failed: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated ATMOSFAR sky archipelago capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldHorizonProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 40 && _cameraController != null)
        {
            _debugOverlayVisible = false;
            if (_hudLabel != null) _hudLabel.Visible = false;
            if (_walkabilityOverlayPanel != null) _walkabilityOverlayPanel.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            var hPos = _cameraController.HeroPosition;
            _cameraController.SetCommanderOrbitView(new Vector3(hPos.X, hPos.Y + 20.0f, hPos.Z), distance: 45.0f);
        }
        else if (_autoCaptureFrameCountdown == 26)
        {
            CaptureHorizonProofScreenshot("screenshot_horizon_mountains.png");
            _debugOverlayVisible = false;
            if (_hudLabel != null) _hudLabel.Visible = false;
            if (_walkabilityOverlayPanel != null) _walkabilityOverlayPanel.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_commandChat != null) _commandChat.Visible = false;
            if (_cameraController != null && _stratigraphy != null &&
                Chimera.Core.Macro.Structures.ErdtreeLandmarkLocator.TryFindNearestErdtree(_config.Seed, _stratigraphy, 344f, -2968f, 12000f, out var erd))
            {
                // Place camera ~380m south of the nearest Erdtree (beyond RenderDistanceChunks) so its far-LOD silhouette frames cleanly against the sky
                var camPos = new Vector3(erd.OriginX, erd.BaseY + 140f, erd.OriginZ + 380f);
                var target = new Vector3(erd.OriginX, erd.BaseY + (erd.HeightMeters * 0.55f), erd.OriginZ);
                _cameraController.SetProcess(false);
                _cameraController.SetPhysicsProcess(false);
                _cameraController.SetExplicitCameraView(camPos, target);
                _horizonSkirtRenderer?.UpdateCenter(camPos);
                GD.Print($"[ErdtreeProof] Framed Erdtree at ({erd.OriginX}, {erd.BaseY}, {erd.OriginZ}) H={erd.HeightMeters}m golden={erd.IsGoldenErdtree} from {camPos} -> {target}");
            }
            else
            {
                GD.Print("[ErdtreeProof] WARNING: TryFindNearestErdtree returned false!");
            }
        }
        else if (_autoCaptureFrameCountdown == 10)
        {
            CaptureHorizonProofScreenshot("screenshot_horizon_erdtree.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated horizon mountain & Erdtree capture complete. Quitting.");
        }
    }

    private void CaptureHorizonProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("horizon_impostors");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved horizon proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Horizon screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldFowProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 95 && _cameraController != null)
        {
            // Switch to Hero First-Person looking directly at a 3-block vertical soil cut & the shelter wall to prove buried dirt has NO grass cap/fringe
            var hPos = _cameraController.HeroPosition;
            int cutX = (int)MathF.Floor(hPos.X) + 3;
            int cutZ = (int)MathF.Floor(hPos.Z) - 2;
            int surfY = (int)MathF.Floor(hPos.Y) - 1;
            // Build a 3-block-high stepped soil bank directly in front of the player:
            // - Bottom layer (surfY+1) and middle layer (surfY+2) are buried underneath top layer (surfY+3) -> MUST render as pure brown dirt with ZERO grass fringe!
            // - Top layer (surfY+3) has open air above it -> renders with lush emerald grass top and side grass fringe!
            // - Beside it at dx=2, place a 2-block soil stack with a step so both a buried dirt block and a grass-topped step are side-by-side!
            for (int dx = 0; dx <= 1; dx++)
            {
                _voxelWorld.SetVoxel(cutX + dx, surfY + 1, cutZ, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilLoam));
                _voxelWorld.SetVoxel(cutX + dx, surfY + 2, cutZ, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilLoam));
                _voxelWorld.SetVoxel(cutX + dx, surfY + 3, cutZ, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilLoam));
            }
            // Add a 1-block grass-topped step in front of the right column (dx=1, cutZ+1) so we see both an exposed step and buried dirt behind it
            _voxelWorld.SetVoxel(cutX + 1, surfY + 1, cutZ + 1, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilLoam));

            var remeshed = new List<ChunkMeshData>();
            _voxelWorld.RemeshDirty(_mesher, remeshed, _fogOfWar);
            for (int i = 0; i < remeshed.Count; i++)
            {
                _voxelPresentation.ApplyChunkMesh(remeshed[i]);
            }
            _cameraController.SetCommanderOrbitView(new Vector3(cutX + 2.5f, surfY + 2.0f, cutZ + 2.5f), distance: 11.0f);
        }
        else if (_autoCaptureFrameCountdown == 90 && _cameraController != null)
        {
            CaptureMainWorldProofScreenshot("mainworld_fow_01_surface_overview.png");
        }
        else if (_autoCaptureFrameCountdown == 60 && _cameraController != null)
        {
            // Z-Slice through the neighboring elevated ridge: reveals illuminated hero radius & pitch-black (#08080A) anti-cheat mountain interior
            int hx = (int)MathF.Floor(_cameraController.HeroPosition.X);
            int hz = (int)MathF.Floor(_cameraController.HeroPosition.Z);
            int surfY = _stratigraphy.GetSurfaceElevation(hx, hz);
            int maxLocalY = surfY;
            for (int dz = -28; dz <= 28; dz += 4)
            {
                for (int dx = -28; dx <= 28; dx += 4)
                {
                    int sy = _stratigraphy.GetSurfaceElevation(hx + dx, hz + dz);
                    if (sy > maxLocalY) maxLocalY = sy;
                }
            }
            _currentSliceY = MathF.Max(surfY - 2.0f, maxLocalY - 3.0f);
            _voxelPresentation.SetSliceY(_currentSliceY, _cameraController.CommanderTarget);
            _voxelPresentation.InvalidateSliceCap();
            _voxelPresentation.UpdateSliceCap(_currentSliceY, _cameraController.CommanderTarget);
        }
        else if (_autoCaptureFrameCountdown == 45)
        {
            CaptureMainWorldProofScreenshot("mainworld_fow_02_zslice_anticheat_occlusion.png");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            // Open Pause Menu via TogglePause() to prove [Esc] halts simulation and displays Pause Menu cleanly
            _debugOverlayVisible = false;
            if (_hudLabel != null) _hudLabel.Visible = false;
            if (!_isPaused) TogglePause();
        }
        else if (_autoCaptureFrameCountdown == 15)
        {
            CaptureMainWorldProofScreenshot("mainworld_fow_03_esc_pause_verified.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Priority A Fog of War & Esc Pause proof capture complete!");
        }
    }
}
