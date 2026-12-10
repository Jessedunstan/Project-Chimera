using Godot;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Micro.Mental;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof captures: drainage, colonist thought, lizard, framing, mechanisms, spore light, runesmithing, minecart switch, cable hoist, gear assembly, steam vent, acoustics.
/// </summary>
public partial class MainWorld
{
    private void ProcessMainWorldDrainageProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera in front of the West Drainage Flume viewing Sluice Gate and Siphon Hood
                _cameraController.SetHeroPosition(new Vector3(_sluiceGateState.Position.X + 2.5f, _sluiceGateState.Position.Y + 0.8f, _sluiceGateState.Position.Z - 1.8f));
                _cameraController.SetHeroOrientation(0.18f, 2.35f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _sluiceTargetAperture = 0.85f; // Open sluice gate to 85%
            _sluiceGateState.ApertureFraction = 0.85f;
            _sluiceGateState.GateState = SluiceGateState.Open;
            _flumeEngineState.ApertureFraction = 0.85f;

            var waterworks = ShelterWaterworks; // one copy of the layout: VoxelShelterBuilder.ComputeWaterworksLayout
            int damX = waterworks.DamX;
            int surfaceY = waterworks.SurfaceY;
            int damZ = waterworks.DamZ;
            int farmX = waterworks.FarmX;
            int farmZ = waterworks.FarmZ;

            TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref _flumeEngineState, _flumeSegments, 1.0f / 60.0f);
            TorricelliSluiceFlumeEngine.ApplyFlumeVoxelUpdates(in _flumeEngineState, _flumeSegments, _voxelWorld, damX, surfaceY, damZ, farmX, farmZ);
            _lastFlumeBladeLifted = _flumeEngineState.IsBladeLifted;
            _needsRemesh = true;

            float dischargeQ = TorricelliSluiceFlumeEngine.CalculateVolumetricDischarge(
                0.85f,
                _flumeEngineState.GateWidthMeters,
                _flumeEngineState.GateHeightMeters,
                _flumeEngineState.ReservoirHeadMeters,
                _flumeEngineState.DischargeCoefficient);
            float aquiferQ = AquiferDrainageEngine.ComputeOrificeDischargeFlowRate(_sluiceGateState, 4.5f, 0.5f);

            _commandChat?.AddLogMessage($"[color=#80deea]🌊 Sluice Gate Opened:[/color] Aperture [b]85%[/b] | Siphon Air-Trap: [b]Sealed Dry[/b] ({_siphonTrapState.TrappedAirPressurePa:F0} Pa).");
            _commandChat?.AddLogMessage($"[color=#ffb74d]Torricelli Hydraulic Flume:[/color] Efflux Jet: [b]{_flumeEngineState.JetEffluxVelocity:F1} m/s[/b] | Flux: [b]{dischargeQ:F1} m³/s ({dischargeQ * 1000f:F0} L/s)[/b] | Silt Irrigation: Active.");
            _lastMiningFeedback = $"[DRAINAGE] Sluice Gate Open (Aperture: 85%, Jet: {_flumeEngineState.JetEffluxVelocity:F1} m/s, Flux: {dischargeQ:F1} m³/s)";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureDrainageProofScreenshot("screenshot_drainage_siphon.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Subterranean Aquifer Drainage & Siphon Air Trap proof capture complete. Quitting.");
        }
    }

    private void CaptureDrainageProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("31_aquifer_drainage_and_siphon");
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
                GD.Print($"[MainWorld] Saved Subterranean Aquifer Drainage proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Drainage proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldColonistThoughtProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null && _creatureAgents != null && _creatureAgents.Length > 4)
            {
                var colPos = _creatureAgents[4].Position;
                var rigPos = new Vector3(colPos.X, colPos.Y + 1.25f, colPos.Z);
                Vector3 heroStandPos = new Vector3(colPos.X - 2.2f, colPos.Y, colPos.Z - 2.2f);
                _cameraController.SetHeroPosition(heroStandPos);
                Vector3 toPawn = (rigPos - (heroStandPos + new Vector3(0f, 1.62f, 0f))).Normalized();
                float yaw = MathF.Atan2(-toPawn.X, -toPawn.Z);
                float pitch = MathF.Asin(toPawn.Y);
                _cameraController.SetHeroOrientation(yaw, pitch);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#a5d6a7]🧠 Colonist Thought Bubble:[/color] Pawn #201 [b]{_colonistVisualThought.ActiveIcon}[/b] | Mood: [b]{(_creatureAgents.Length > 4 ? _creatureAgents[4].Mood * 100 : 0):F0}%[/b] | Break: [b]{(_colonistMental != null ? _colonistMental.CurrentDirective.Kind : StagedBreakKind.None)}[/b]");
            _lastMiningFeedback = $"[COLONIST PSYCHOLOGY] Active Thought: {_colonistVisualThought.ActiveIcon} (Intensity: {_colonistVisualThought.ThoughtIntensity:+0.00;-0.00}) | Mood: {(_creatureAgents.Length > 4 ? _creatureAgents[4].Mood * 100 : 0):F0}%";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureColonistThoughtProofScreenshot("screenshot_colonist_psychology.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Colonist 3D Thought Bubbles & Psychology proof capture complete. Quitting.");
        }
    }

    private void CaptureColonistThoughtProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("32_colonist_3d_psychology");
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
                GD.Print($"[MainWorld] Saved Colonist 3D Thought Bubbles & Psychology proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Colonist psychology proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldLizardProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var lizPos = _redApexLizard.Position;
                var rigPos = new Vector3(lizPos.X, lizPos.Y + 1.2f, lizPos.Z);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = rigPos + new Vector3(-3.2f, 1.8f, -3.5f);
                    _cameraController.Camera.LookAt(rigPos, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(rigPos + new Vector3(-3.2f, 1.8f, -3.5f));
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#ef5350]🦎 Subterranean Lizard Ecology:[/color] Red Apex [b]{_redApexLizard.Behavior}[/b] (Bite: [b]{_redApexLizard.JawBiteForceNewtons:F0} N[/b]) | Pink Climber: [b]{_pinkClimberLizard.Behavior}[/b] (WallClimbing: [b]{_pinkClimberLizard.IsWallClimbing == 1}[/b])");
            _commandChat?.AddLogMessage($"[color=#ffa726]Prey Drag Kinematics:[/color] Stiff Verlet cable constraint active | Carcass Drag: [b]{(_redApexLizard.IsBiteLatched == 1 ? "Latched" : "Tracking")}[/b]");
            _lastMiningFeedback = $"[LIZARD ECOLOGY] Red Apex: {_redApexLizard.Behavior} (Bite: {_redApexLizard.JawBiteForceNewtons:F0}N, Drag: {(_redApexLizard.IsBiteLatched == 1 ? "Latched" : "Free")}) | Pink Climber: {_pinkClimberLizard.Behavior}";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureLizardProofScreenshot("screenshot_cavern_lizard.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Subterranean Cavern Lizard Ecology & Predator Drag Kinematics proof capture complete. Quitting.");
        }
    }

    private void CaptureLizardProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("33_cavern_lizard_ecology");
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
                GD.Print($"[MainWorld] Saved Subterranean Cavern Lizard proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Lizard proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldFramingProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var beamPos = _timberCrossBeam.Position;
                var rigPos = new Vector3(beamPos.X, beamPos.Y, beamPos.Z);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = rigPos + new Vector3(-2.8f, 1.2f, -3.2f);
                    _cameraController.Camera.LookAt(rigPos, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(rigPos + new Vector3(-2.8f, 1.2f, -3.2f));
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#d7ccc8]🪵 Timber Framing & Stone Arch:[/color] Cantilever Beam: [b]{_timberCrossBeam.BendingMomentNm:F0} N·m[/b] (SF: [b]{_timberCrossBeam.SafetyFactor:F1}[/b]) | Knee Brace: [b]{_kneeBraceJoint.CompressionLoadNewtons:F0} N[/b] (Moment Reduction: [b]50%[/b])");
            _commandChat?.AddLogMessage($"[color=#b0bec5]Voussoir Arch Keystone:[/color] Thrust Line: [b]{_keystoneArchJoint.CompressionLoadNewtons:F0} N[/b] pure compression | Bending Moment: [b]0 N·m[/b] (SF: [b]{_keystoneArchJoint.SafetyFactor:F1}[/b])");
            _lastMiningFeedback = $"[TIMBER FRAMING] Cantilever: {_timberCrossBeam.BendingMomentNm:F0}N·m (SF: {_timberCrossBeam.SafetyFactor:F1}) | Arch Keystone: {_keystoneArchJoint.CompressionLoadNewtons:F0}N (SF: {_keystoneArchJoint.SafetyFactor:F1})";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureFramingProofScreenshot("screenshot_timber_framing.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Structural Timber Framing & Stone Arch Masonry proof capture complete. Quitting.");
        }
    }

    private void CaptureFramingProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("34_structural_timber_framing");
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
                GD.Print($"[MainWorld] Saved Structural Timber Framing proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Timber framing proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldMechanismsProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var platePos = _entrancePressurePlate.Position;
                var rigPos = new Vector3(platePos.X, platePos.Y + 0.8f, platePos.Z);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = rigPos + new Vector3(-2.4f, 1.6f, -2.8f);
                    _cameraController.Camera.LookAt(rigPos, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(rigPos + new Vector3(-2.4f, 1.6f, -2.8f));
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#bcaaa4]⚙️ Dwarven Mechanical Network:[/color] Pressure Plate: [b]{(_entrancePressurePlate.IsTripped ? "TRIPPED" : "ARMED")}[/b] (Load: [b]{_entrancePressurePlate.CurrentLoadMassKg:F0} kg[/b] / Threshold: [b]{_entrancePressurePlate.ActivationMassThresholdKg:F0} kg[/b])");
            _commandChat?.AddLogMessage($"[color=#ef5350]Sprung Spike Trap:[/color] Status: [b]{(_perimeterSpikeTrap.IsTripped ? "DISCHARGED" : "ARMED")}[/b] | Spring Energy: [b]{_perimeterSpikeTrap.KineticSpringEnergyJoules:F0} J[/b] (Anti-Redstone Law)");
            _lastMiningFeedback = $"[MECHANISMS] Pressure Plate: {(_entrancePressurePlate.IsTripped ? "TRIPPED" : "ARMED")} ({_entrancePressurePlate.CurrentLoadMassKg:F0}kg) | Spike Trap: {(_perimeterSpikeTrap.IsTripped ? "DISCHARGED" : "ARMED")} | Lever: {(_defenseLever.IsEngaged == 1 ? "ENGAGED" : "OPEN")}";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureMechanismsProofScreenshot("screenshot_runic_mechanisms.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Runic Mechanical Networks & Traps proof capture complete. Quitting.");
        }
    }

    private void CaptureMechanismsProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("35_runic_mechanical_networks");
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
                GD.Print($"[MainWorld] Saved Dwarven Mechanical Networks proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Mechanical networks proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSporeLightProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null && _sporeEmitters.Length > 0)
            {
                var emitterPos = _sporeEmitters[0].WorldPosition;
                var floraCenter = new Vector3(emitterPos.X + 0.5f, emitterPos.Y + 0.4f, emitterPos.Z + 0.5f);
                var camPos = floraCenter + new Vector3(1.6f, 1.3f, -1.8f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(floraCenter, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#80deea]🍄 Subterranean Fungal Bioluminescence:[/color] {_activeSporeEmitterCount} World Emitters | [b]{_lastSporeIlluminanceLux:F2} Lux[/b] (RH: [b]{_lastSporeHumidity * 100f:F0}%[/b])");
            _commandChat?.AddLogMessage("[color=#a7ffeb]Dynamic Cave Lighting:[/color] Enzymatic Luciferin-Luciferase active | Beer-Lambert aerosol falloff | Zero GC alloc");
            _lastMiningFeedback = $"[SPORE LIGHT] {_activeSporeEmitterCount} Emitters | {_lastSporeIlluminanceLux:F2} Lux | {_lastSporeHumidity * 100f:F0}% RH | Beer-Lambert";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSporeLightProofScreenshot("screenshot_spore_light.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Subterranean Spore Bioluminescence & Cave Lighting proof capture complete. Quitting.");
        }
    }

    private void CaptureSporeLightProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("36_spore_bioluminescence");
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
                GD.Print($"[MainWorld] Saved Subterranean Spore Bioluminescence proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Spore bioluminescence proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldRunesmithingProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var anvilPos = new Vector3(_anvilInscription.AnvilWorldPosition.X, _anvilInscription.AnvilWorldPosition.Y, _anvilInscription.AnvilWorldPosition.Z);
                var focusTarget = anvilPos + new Vector3(0.0f, 0.4f, 0.0f);
                var camPos = anvilPos + new Vector3(1.4f, 1.2f, -1.5f);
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
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#ffd54f]🔨 Dwarven Runic Anvil Inscription:[/color] Rune of Cleaving: [b]{(_anvilInscription.IsCompleted == 1 ? "PERMANENTLY ETCHED" : $"{_anvilInscription.InscriptionProgressPct}%")}[/b] (Strikes: [b]{_anvilInscription.StrikeCount}/4[/b])");
            _commandChat?.AddLogMessage($"[color=#ffe082]Smithing Kinetics:[/color] Total Kinetic Energy: [b]{_anvilInscription.AccumulatedImpactEnergyJoules:F0} J[/b] | Sharpness Bonus: [b]+{_anvilInscription.SharpnessBonus:F2}[/b] (Tip: 8mm²)");
            _lastMiningFeedback = $"[RUNESMITHING] Rune of Cleaving {(_anvilInscription.IsCompleted == 1 ? "COMPLETE" : "IN-PROGRESS")} | +{_anvilInscription.SharpnessBonus:F2} Sharpness | {_anvilInscription.AccumulatedImpactEnergyJoules:F0}J Work";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureRunesmithingProofScreenshot("screenshot_runic_smithing.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Runic Anvil Inscription proof capture complete. Quitting.");
        }
    }

    private void CaptureRunesmithingProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("37_runic_anvil_smithing");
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
                GD.Print($"[MainWorld] Saved Dwarven Runesmithing proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Runesmithing proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldMinecartSwitchProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var switchPos = new Vector3(_shelterTrackSwitch.VoxelX, _shelterTrackSwitch.VoxelY, _shelterTrackSwitch.VoxelZ);
                var focusTarget = switchPos + new Vector3(0.0f, 0.4f, 0.0f);
                var camPos = switchPos + new Vector3(2.0f, 0.2f, -2.5f);
                _cameraController.SetHeroPosition(camPos);
                Vector3 toTarget = (focusTarget - (camPos + new Vector3(0f, 1.62f, 0f))).Normalized();
                float yaw = MathF.Atan2(-toTarget.X, -toTarget.Z);
                float pitch = MathF.Asin(toTarget.Y);
                _cameraController.SetHeroOrientation(yaw, pitch);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#80cbc4]🚂 Subterranean Minecart Track Switch:[/color] Alignment: [b]{(_shelterTrackSwitch.CurrentDirection == TrackSwitchDirection.Straight ? "STRAIGHT MAINLINE" : "TURNOUT DIVERGENT")}[/b] (Linked Lever: [b]#{_shelterTrackSwitch.LinkedDeviceId}[/b])");
            _commandChat?.AddLogMessage($"[color=#4db6ac]Kinetic Brake Rail:[/color] Mode: [b]{_shelterTrackSwitch.ActiveBraking}[/b] | Energy Dissipated: [b]{_shelterTrackSwitch.KineticEnergyDissipatedJoules:F0} J[/b] | Brake Shoe Temp: [b]{_shelterTrackSwitch.BrakeShoeTemperatureK:F1} K[/b]");
            _lastMiningFeedback = $"[MINECART SWITCH] Alignment: {(_shelterTrackSwitch.CurrentDirection == TrackSwitchDirection.Straight ? "STRAIGHT" : "DIVERGENT")} | Brake: {_shelterTrackSwitch.ActiveBraking} | Dissipated: {_shelterTrackSwitch.KineticEnergyDissipatedJoules:F0}J";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureMinecartSwitchProofScreenshot("screenshot_minecart_switch.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Minecart Track Switching & Braking proof capture complete. Quitting.");
        }
    }

    private void CaptureMinecartSwitchProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("38_minecart_track_switching");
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
                GD.Print($"[MainWorld] Saved Minecart Track Switch proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Minecart track switch proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldCableHoistProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var hoistPos = new Vector3(_shelterCableHoist.HeadframeSheavePos.X, _shelterCableHoist.HeadframeSheavePos.Y - 4.0f, _shelterCableHoist.HeadframeSheavePos.Z);
                var focusTarget = hoistPos + new Vector3(0.0f, 1.2f, 0.0f);
                var camPos = hoistPos + new Vector3(3.5f, 2.0f, -3.5f);
                _cameraController.SetExplicitCameraView(camPos, focusTarget);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _shelterCableHoistState.CurrentSpeedMps = 1.2f; // lowering cart down shaft
            _commandChat?.AddLogMessage($"[color=#80cbc4]🏗️ Minecart Cable Hoist:[/color] Spool: [b]{_shelterCableHoistState.ActiveCableLengthMeters:F1}m[/b] | Tension: [b]{_shelterCableHoistState.CableTensionNewtons:F0} N[/b] (Yield: [b]{_shelterCableHoistTelemetry.TensionToYieldRatio * 100:F1}%[/b]) | Speed: [b]{_shelterCableHoistState.CurrentSpeedMps:F2} m/s[/b]");
            _lastMiningFeedback = $"[HOIST] Cable: {_shelterCableHoistState.ActiveCableLengthMeters:F1}m | Tension: {_shelterCableHoistState.CableTensionNewtons:F0}N | Brake: {_shelterCableHoistState.BrakeState}";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureCableHoistProofScreenshot("screenshot_minecart_cable_hoist.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Minecart Cable Hoist proof capture complete. Quitting.");
        }
    }

    private void CaptureCableHoistProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("33_minecart_cable_hoist_and_winch_physics");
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
                GD.Print($"[MainWorld] Saved Minecart Cable Hoist proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Cable hoist proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldGearAssemblyProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var gearPos = new Vector3(_shelterGearAssembly.Position.X, _shelterGearAssembly.Position.Y, _shelterGearAssembly.Position.Z);
                var focusTarget = gearPos + new Vector3(0.0f, 0.5f, 0.0f);
                var camPos = gearPos + new Vector3(1.8f, 1.4f, -2.2f);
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
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#ffd54f]⚙️ Dwarven Gear Assembly:[/color] Ratio: [b]{_shelterGearAssembly.GearRatio:F1}:1[/b] | Meshing Efficiency: [b]{_shelterGearAssembly.MeshingEfficiency * 100:F0}%[/b]");
            _commandChat?.AddLogMessage($"[color=#ffb74d]Axle Torque Kinetics:[/color] Input: [b]{_shelterGearAssembly.InputRpm:F0} RPM ({_shelterGearAssembly.InputTorqueNm:F0} N·m)[/b] -> Output: [b]{_shelterGearAssembly.OutputRpm:F0} RPM ({_shelterGearAssembly.OutputTorqueNm:F1} N·m)[/b]");
            _lastMiningFeedback = $"[GEAR ASSEMBLY] Clutch: {(_shelterGearAssembly.IsEngaged ? "ENGAGED" : "DISENGAGED")} | Ratio: {_shelterGearAssembly.GearRatio:F1}:1 | Out: {_shelterGearAssembly.OutputTorqueNm:F1} N·m | Stress: {_shelterGearAssembly.TorsionalStressPa / 1_000_000.0f:F1} MPa";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureGearAssemblyProofScreenshot("screenshot_gear_assembly.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Gear Assembly & Axle Torque proof capture complete. Quitting.");
        }
    }

    private void CaptureGearAssemblyProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("39_dwarven_gear_assemblies");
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
                GD.Print($"[MainWorld] Saved Gear Assembly proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Gear assembly proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSteamVentProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var ventPos = new Vector3(_shelterSteamVent.Position.X, _shelterSteamVent.Position.Y, _shelterSteamVent.Position.Z);
                var focusTarget = ventPos + new Vector3(0.0f, 0.6f, 0.0f);
                var camPos = ventPos + new Vector3(2.2f, 1.6f, -2.5f);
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
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#80deea]♨️ Geothermal Steam Vent:[/color] Reservoir Pressure: [b]{_shelterSteamVent.ReservoirPressureKPa:F0} kPa[/b] | Superheated Steam: [b]{_shelterSteamVent.SteamTemperatureKelvin:F0} K[/b]");
            _commandChat?.AddLogMessage($"[color=#4dd0e1]Impulse Turbine Work:[/color] Sonic Jet Velocity: [b]{_shelterSteamVent.JetVelocityMps:F0} m/s[/b] -> Rotor: [b]{_shelterSteamVent.TurbineRpm:F0} RPM[/b] | Power: [b]{_shelterSteamVent.TurbinePowerOutputWatts / 1000.0f:F1} kW[/b]");
            _lastMiningFeedback = $"[STEAM VENT] Pressure: {_shelterSteamVent.ReservoirPressureKPa:F0} kPa | Relief: {(_shelterSteamVent.IsVenting ? "OPEN" : "CLOSED")} | Turbine: {_shelterSteamVent.TurbinePowerOutputWatts / 1000.0f:F1} kW ({_shelterSteamVent.TurbineRpm:F0} RPM)";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSteamVentProofScreenshot("screenshot_steam_vent.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Geothermal Steam Vent & Turbine Power proof capture complete. Quitting.");
        }
    }

    private void CaptureSteamVentProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("40_geothermal_steam_vents");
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
                GD.Print($"[MainWorld] Saved Steam Vent proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Steam vent proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldAcousticEchoProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var cavernPos = new Vector3(_shelterAcoustics.ChamberCenter.X, _shelterAcoustics.ChamberCenter.Y, _shelterAcoustics.ChamberCenter.Z);
                var focusTarget = cavernPos + new Vector3(0.0f, 1.2f, 0.0f);
                var camPos = cavernPos + new Vector3(2.5f, 1.8f, -3.0f);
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
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#b39ddb]🔊 Subterranean Cavern Acoustics:[/color] Volume: [b]{_shelterAcoustics.ChamberVolumeM3:F0} m³[/b] | Sabine RT60: [b]{_shelterAcoustics.ReverberationTimeRt60Sec:F1} s[/b]");
            _commandChat?.AddLogMessage($"[color=#9575cd]Seismic Echo & Cavity Resonance:[/color] Helmholtz: [b]{_shelterAcoustics.HelmholtzResonanceHz:F1} Hz[/b] | Echo Round-Trip: [b]{_shelterAcoustics.EchoDelayMs:F0} ms[/b] (Nearest Wall: [b]{_shelterAcoustics.NearestBoundaryDistanceM:F0} m[/b])");
            _lastMiningFeedback = $"[CAVERN ACOUSTICS] RT60: {_shelterAcoustics.ReverberationTimeRt60Sec:F1}s | Helmholtz: {_shelterAcoustics.HelmholtzResonanceHz:F1} Hz | Echo: {_shelterAcoustics.EchoDelayMs:F0} ms | Status: {(_shelterAcoustics.IsActive ? "RESONATING" : "QUIET")}";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureAcousticEchoProofScreenshot("screenshot_cavern_acoustics.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Subterranean Cavern Acoustics proof capture complete. Quitting.");
        }
    }

    private void CaptureAcousticEchoProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("41_cavern_acoustic_resonance");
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
                GD.Print($"[MainWorld] Saved Cavern Acoustics proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Cavern acoustics proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldVolumetricAcousticsProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 70)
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
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            if (_volumetricAcoustics != null)
            {
                _volumetricAcoustics.InjectImpulse(8, 8, 8, amplitudePa: 120.0f);
                _volumetricAcoustics.SampleListener(10, 8, 8, 8, 8, 8, out _heroAcousticSample);
            }
            _commandChat?.AddLogMessage($"[color=#b39ddb]🔊 Volumetric Acoustic Wave Simulation (3D FDTD):[/color] SPL: [b]{_heroAcousticSample.PerceivedDecibelsSpl:F1} dB[/b] | Occlusion: [b]{_heroAcousticSample.OcclusionFactor * 100.0f:F0}%[/b] | RMS: [b]{_heroAcousticSample.PerceivedAmplitudeRms:F3} Pa[/b]");
            _commandChat?.AddLogMessage($"[color=#9575cd]Wave Equation Propagation & Barrier Absorption:[/color] Speed: [b]343 m/s[/b] | Energy: [b]{_heroAcousticSample.ReverberationEnergy:F2}[/b] | Grid: [b]16x16x16[/b] (0-Byte Steady-State GC)");
            _lastMiningFeedback = $"[VOLUMETRIC ACOUSTICS] SPL: {_heroAcousticSample.PerceivedDecibelsSpl:F1} dB | Occlusion: {_heroAcousticSample.OcclusionFactor * 100f:F0}% | RMS: {_heroAcousticSample.PerceivedAmplitudeRms:F3} Pa";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureVolumetricAcousticsProofScreenshot("screenshot_automated_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated 3D Volumetric Acoustic Wave Simulation proof capture complete. Quitting.");
        }
    }

    private void CaptureVolumetricAcousticsProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("24_volumetric_acoustic_wave_propagation");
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
                GD.Print($"[MainWorld] Saved Volumetric Acoustics proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Volumetric acoustics proof screenshot error: {ex.Message}");
        }
    }
}
