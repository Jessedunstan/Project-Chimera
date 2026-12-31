using Godot;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Keyboard input hooks of _UnhandledInput: modals, pause, global shortcuts, hotbar keys.
/// </summary>
public partial class MainWorld
{
    /// <summary>Command chat, modal menus (Escape/E) and the pause menu. True: the event is consumed (also while chat is open or the game is paused).</summary>
    private bool TryHandleModalAndPauseInput(InputEvent @event)
    {
        // -2. Pre-spawn gate lock: Character Creation & Fresh Birth Chronicle lock movement/camera/interactions
        if (IsPreSpawnGateActive)
        {
            if (Input.MouseMode != Input.MouseModeEnum.Visible)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            if ((_histomapOverlay == null || !_histomapOverlay.IsOpen) &&
                IsBirthChronicleGateActive &&
                @event is InputEventKey birthKey &&
                birthKey.Pressed &&
                !birthKey.Echo &&
                (_orbNameInput == null || !_orbNameInput.HasFocus()) &&
                birthKey.Keycode is not (Key.Shift or Key.Ctrl or Key.Alt or Key.Meta or Key.Capslock or Key.Numlock or Key.Scrolllock))
            {
                DismissBirthChronicleIntro();
            }
            GetViewport().SetInputAsHandled();
            return true;
        }

        // -1. Intercept command chat interactions (Law VIII)
        if (_commandChat != null && _commandChat.IsOpen)
        {
            if (@event is InputEventKey chatKey && chatKey.Pressed && !chatKey.Echo && chatKey.Keycode == Key.Escape)
            {
                _commandChat.CloseChat();
                if (_cameraController != null)
                {
                    _cameraController.IsUiModalOpen = _isPaused;
                    if (_cameraController.Mode != CameraMode.CommanderOrbit)
                    {
                        Input.MouseMode = Input.MouseModeEnum.Captured;
                    }
                }
                GetViewport().SetInputAsHandled();
            }
            return true; // Inhibit game interactions while chat is open
        }

        // 0. Close active modal menus if open (Escape or E key)
        if (@event is InputEventKey modalKey && modalKey.Pressed && !modalKey.Echo)
        {
            if (modalKey.Keycode == Key.Escape || modalKey.Keycode == Key.E)
            {
                if (_testSeedOverlay != null && _testSeedOverlay.IsModalOpen)
                {
                    _testSeedOverlay.CloseAllModals();
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                if (_scenarioNavigator != null && _scenarioNavigator.IsOpen)
                {
                    _scenarioNavigator.Close();
                    if (_cameraController != null)
                    {
                        _cameraController.IsUiModalOpen = _isPaused;
                        if (_cameraController.Mode != CameraMode.CommanderOrbit)
                        {
                            Input.MouseMode = Input.MouseModeEnum.Captured;
                        }
                    }
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                if (_creativeMenu != null && _creativeMenu.IsOpen)
                {
                    _creativeMenu.Close();
                    if (_cameraController != null)
                    {
                        _cameraController.IsUiModalOpen = _isPaused;
                        if (_cameraController.Mode != CameraMode.CommanderOrbit)
                        {
                            Input.MouseMode = Input.MouseModeEnum.Captured;
                        }
                    }
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                if (_heroInventoryMenu != null && _heroInventoryMenu.IsOpen)
                {
                    _heroInventoryMenu.Close();
                    if (_cameraController != null)
                    {
                        _cameraController.IsUiModalOpen = _isPaused;
                        if (_cameraController.Mode != CameraMode.CommanderOrbit)
                        {
                            Input.MouseMode = Input.MouseModeEnum.Captured;
                        }
                    }
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                if (modalKey.Keycode == Key.Escape && _architectMenu != null && _architectMenu.IsChronicleOpen)
                {
                    _architectMenu.CloseChroniclePanel();
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                if (modalKey.Keycode == Key.Escape && _multiplayerPortalModal != null && _multiplayerPortalModal.IsOpen)
                {
                    _multiplayerPortalModal.Close();
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
        }

        if (_multiplayerPortalModal != null && _multiplayerPortalModal.IsOpen)
        {
            return true;
        }

        // 0a-0. Commander Orbit entity follow release on Escape (before Pause toggle)
        if (@event is InputEventKey followEscKey && followEscKey.Pressed && !followEscKey.Echo &&
            followEscKey.Keycode == Key.Escape &&
            !_isPaused &&
            _cameraController?.Mode == CameraMode.CommanderOrbit &&
            (_cameraController.IsCommanderFollowActive || _commanderFollowTarget.Kind != CommanderEntityKind.None))
        {
            ClearCommanderFollow("Esc");
            GetViewport().SetInputAsHandled();
            return true;
        }

        // 0a. In-Game Pause Menu Toggle (Escape or [P] when no modals are open, Law VIII). It works in every fate state.
        if (@event is InputEventKey escKey && escKey.Pressed && !escKey.Echo && escKey.Keycode is Key.Escape or Key.P)
        {
            TogglePause();
            GetViewport().SetInputAsHandled();
            return true;
        }

        if (_isPaused)
        {
            return true; // Inhibit game interactions while paused
        }
        return false;
    }

    /// <summary>Global shortcuts: [F4] navigator, Z-slice, inventory, command chat, music, building mode. True: the event is consumed.</summary>
    private bool TryHandleGlobalShortcutInput(InputEvent @event)
    {
        // 0a-2. Visual Scenario Navigator Modal Toggle [F4] & PROJECT GOD Test Sites Navigator [F6]
        if (@event is InputEventKey f4Key && f4Key.Pressed && !f4Key.Echo && f4Key.Keycode == Key.F4)
        {
            _scenarioNavigator?.Toggle();
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (@event is InputEventKey f6Key && f6Key.Pressed && !f6Key.Echo && f6Key.Keycode == Key.F6)
        {
            _testSeedOverlay?.ToggleNavigatorModal();
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (@event is InputEventKey f7Key && f7Key.Pressed && !f7Key.Echo && f7Key.Keycode == Key.F7)
        {
            ToggleMultiplayerPortalModal();
            GetViewport().SetInputAsHandled();
            return true;
        }

        // 0b. Universal Dwarf Fortress Z-Level Slicing (Ctrl+Wheel, PageUp/Down, Q/E in Commander, Ctrl+Q/E in Hero)
        if (HandleZSliceInput(@event))
        {
            return true;
        }

        // 0c. Collect nearby detached big rock/gem chunk via [E] first; otherwise toggle Inventory via Key I or Key E (Law VIII & Survival Standard)
        if (@event is InputEventKey invKey && invKey.Pressed && !invKey.Echo && (invKey.Keycode == Key.I || invKey.Keycode == Key.E))
        {
            if (invKey.Keycode == Key.E &&
                !(_creativeMenu?.IsOpen ?? false) &&
                !(_heroInventoryMenu?.IsOpen ?? false) &&
                _cameraController?.Mode != CameraMode.CommanderOrbit &&
                !_isRadialHollowEarthMode &&
                TryCollectNearestBigChunkWithFeedback())
            {
                GetViewport().SetInputAsHandled();
                return true;
            }
            if (GameManager.IsCreativeMode)
            {
                _creativeMenu?.Toggle();
                if (_cameraController != null)
                {
                    _cameraController.IsUiModalOpen = (_creativeMenu?.IsOpen ?? false) || _isPaused;
                }
                GetViewport().SetInputAsHandled();
                return true;
            }
            else if (_cameraController?.Mode != CameraMode.CommanderOrbit)
            {
                _heroInventoryMenu?.Toggle();
                if (_cameraController != null)
                {
                    _cameraController.IsUiModalOpen = (_heroInventoryMenu?.IsOpen ?? false) || _isPaused;
                }
                GetViewport().SetInputAsHandled();
                return true;
            }
        }

        // 0c-2. Open Minecraft Command Chat via Key T or Key Slash (Law VIII)
        if (@event is InputEventKey chatOpenKey && chatOpenKey.Pressed && !chatOpenKey.Echo && !_isPaused)
        {
            if (chatOpenKey.Keycode == Key.T || chatOpenKey.Keycode == Key.Slash)
            {
                if (_commandChat != null && !_commandChat.IsOpen)
                {
                    _commandChat.OpenChat(chatOpenKey.Keycode == Key.Slash ? "/" : "");
                    if (_cameraController != null)
                    {
                        _cameraController.IsUiModalOpen = true;
                    }
                    Input.MouseMode = Input.MouseModeEnum.Visible;
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
        }

        // 0d. Background Music Controls ([M] Mute, [N] Next, [[] Vol-, []] Vol+)
        if (_musicManager != null && _musicManager.HandleInput(@event))
        {
            GetViewport().SetInputAsHandled();
            return true;
        }

        // 0d-1. Giant Timeline / Synoptic Histomap Overlay ([F8])
        if (@event is InputEventKey histKey && histKey.Pressed && !histKey.Echo && histKey.Keycode == Key.F8 && !_isPaused)
        {
            ToggleHistomapOverlay();
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = (_histomapOverlay?.IsOpen ?? false) || _isPaused;
            }
            GetViewport().SetInputAsHandled();
            return true;
        }

        // 0d-2. Commander Building Mode: while a blueprint hologram is active, Left-Click places, [R] rotates, Right-Click cancels
        if (HandleBuildingModeInput(@event))
        {
            return true;
        }
        return false;
    }

    /// <summary>Hotbar and tool keys: [F3], [B], [Q], [M], [1]-[9], [R] hone, [F] mount/steer or reforge. True: the event is consumed.</summary>
    private bool TryHandleHotbarKeyInput(InputEvent @event)
    {
        // 0e. Continuous Tool Hotbar Slot Switching (Keys 1-4) & Sharpening (Key R)
        if (@event is InputEventKey hotbarKey && hotbarKey.Pressed && !hotbarKey.Echo)
        {
            if (hotbarKey.Keycode == Key.F3)
            {
                _debugOverlayVisible = !_debugOverlayVisible;
                if (_hudLabel != null)
                {
                    _hudLabel.Visible = _debugOverlayVisible;
                }
                if (_walkabilityOverlayPanel != null)
                {
                    _walkabilityOverlayPanel.Visible = _debugOverlayVisible;
                }
                if (_debugOverlayVisible)
                {
                    UpdateWalkabilityOverlay(forceRefresh: true);
                }
                GetViewport().SetInputAsHandled();
                return true;
            }
            else if (hotbarKey.Keycode == Key.B)
            {
                if (_beaconManager != null)
                {
                    _beaconManager.BeaconsVisible = !_beaconManager.BeaconsVisible;
                    _apexEcologyPresenter?.SetOverlayLabelsVisible(_beaconManager.BeaconsVisible);
                    _detonatePresenter?.SetOverlayLabelsVisible(_beaconManager.BeaconsVisible);
                    TriggerAlertBanner(_beaconManager.BeaconsVisible ? "📍 Waypoint Beacons & 3D Labels: Visible" : "📍 Waypoint Beacons & 3D Labels: Hidden", 2.0f, new Color(0.2f, 0.9f, 1.0f));
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
            else if (hotbarKey.Keycode == Key.Q)
            {
                if (_arcaneHotbarController != null)
                {
                    _arcaneHotbarController.ToggleArcaneMode();
                    string modeStr = _arcaneHotbarController.IsArcaneModeActive ? "🔮 Arcane Spell Matrix [Active]" : "⚒️ Mundane Physical Tools [Active]";
                    TriggerAlertBanner(modeStr, 2.0f, new Color(0.7f, 0.4f, 1.0f));
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
            else if (hotbarKey.Keycode == Key.M && _arcaneHotbarController?.IsArcaneModeActive == true)
            {
                if (_spellcraftingModal != null)
                {
                    int curSlot = _arcaneHotbarController.ActiveSpellIndex;
                    var tensor = _arcaneHotbarController.ActiveSpellTensor;
                    _spellcraftingModal.OpenForSlot(curSlot, in tensor, $"Spell {curSlot + 1}");
                    if (_cameraController != null)
                    {
                        _cameraController.IsUiModalOpen = true;
                        Input.MouseMode = Input.MouseModeEnum.Visible;
                    }
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
            else if (hotbarKey.Keycode >= Key.Key1 && hotbarKey.Keycode <= Key.Key9)
            {
                int slotIdx = (int)(hotbarKey.Keycode - Key.Key1);
                if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
                {
                    _arcaneHotbarController.SelectSpellSlot(slotIdx);
                    _lastMiningFeedback = $"Selected Arcane Spell [{slotIdx + 1}]: {_arcaneHotbarController.ActiveSpellTensor.SubstanceCore} ({_arcaneHotbarController.ActiveSpellTensor.MuzzleVelocityMps:F0} m/s, {_arcaneHotbarController.ActiveSpellTensor.TemperatureKelvin:F0}K)";
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                _activeHotbarSlot = slotIdx + 1;
                if (_tactileHotbarHud != null)
                {
                    _tactileHotbarHud.SelectSlot(slotIdx);
                }
                else
                {
                    SyncHeroArmEquippedTool();
                }
                _lastMiningFeedback = $"Selected Hotbar [{_activeHotbarSlot}]: {_heroArm?.ToolDisplayName ?? "Micro-Voxel Tool"}";
                GetViewport().SetInputAsHandled();
                return true;
            }
            else if (hotbarKey.Keycode == Key.R)
            {
                if (_isRadialHollowEarthMode)
                {
                    lock (_radialInputLock) { _radialQueuedSummonMount = true; }
                    _lastMiningFeedback = "Cast Flying Mount Summon Spell! Press [F] to mount/dismount.";
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
                lock (_hotbarLock)
                {
                    float massLostGrams = _hotbarSlots[idx].HoneSharpness();
                    float massPct = (_hotbarSlots[idx].CurrentGeometry.MassKg / _hotbarSlots[idx].PristineGeometry.MassKg) * 100.0f;
                    _lastMiningFeedback = $"Honed [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} with Whetstone! Edge restored (S={_hotbarSlots[idx].PristineGeometry.SharpnessRatio:F2}), head eroded by -{massLostGrams:F2}g (Mass: {massPct:F1}%)";
                }
                GD.Print($"[Chimera.Tool] Honed {_hotbarSlots[idx].Name}. Mass is now {_hotbarSlots[idx].CurrentGeometry.MassKg:F4} kg (Sharpness: {_hotbarSlots[idx].CurrentGeometry.SharpnessRatio:F2}).");
            }
            else if (hotbarKey.Keycode == Key.F)
            {
                if (_isRadialHollowEarthMode)
                {
                    lock (_radialInputLock) { _radialQueuedToggleMount = true; }
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                if (TryToggleRideOrSteerWithF())
                {
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                if (TryCollectNearestBigChunkWithFeedback())
                {
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                // Anvil Reforging: Uses 1 metal ingot to restore eroded tool mass
                int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
                lock (_hotbarLock)
                {
                    if (_metalIngotInventory > 0)
                    {
                        if (_hotbarSlots[idx].CurrentGeometry.MassKg < _hotbarSlots[idx].PristineGeometry.MassKg - 0.0001f)
                        {
                            _metalIngotInventory--;
                            float priorMass = _hotbarSlots[idx].CurrentGeometry.MassKg;
                            _hotbarSlots[idx].ReforgeAtAnvil();
                            _lastMiningFeedback = $"Reforged [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} at Anvil! Head mass restored ({priorMass:F3}kg -> {_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg). Ingots remaining: {_metalIngotInventory}";
                            GD.Print($"[Chimera.Metallurgy] Reforged {_hotbarSlots[idx].Name} at Anvil. 1 ingot consumed. Remaining: {_metalIngotInventory}");
                        }
                        else
                        {
                            _lastMiningFeedback = $"Anvil inspection: [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} is already at full pristine mass ({_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg).";
                        }
                    }
                    else
                    {
                        _lastMiningFeedback = "Anvil Reforge failed: No refined metal ingots available! Smelt ore or trade with caravans.";
                    }
                }
            }
            // Note: Law VIII — arbitrary debug hotkeys (like [G]) and duplicate [T] weather toggles are blocked by audit_hardcoding_and_randomness.ps1; use [T] Command Chat (/weather, /detonate, /barn).
        }
        return false;
    }
}
