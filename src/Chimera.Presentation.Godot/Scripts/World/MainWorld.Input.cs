using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Magic;
using Chimera.Staging.MagicSliders;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Player input: _UnhandledInput (keys, mouse, hotbar, interactions) and the Z-slice controls.
/// </summary>
public partial class MainWorld
{
    public override void _UnhandledInput(InputEvent @event)
    {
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
            return; // Inhibit game interactions while chat is open
        }

        // 0. Close active modal menus if open (Escape or E key)
        if (@event is InputEventKey modalKey && modalKey.Pressed && !modalKey.Echo)
        {
            if (modalKey.Keycode == Key.Escape || modalKey.Keycode == Key.E)
            {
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
                    return;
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
                    return;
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
                    return;
                }
            }
        }

        // 0a. In-Game Pause Menu Toggle (Escape key when no modals are open)
        if (@event is InputEventKey escKey && escKey.Pressed && !escKey.Echo && escKey.Keycode == Key.Escape)
        {
            TogglePause();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_isPaused)
        {
            return; // Inhibit game interactions while paused
        }

        // 0a-2. Visual Scenario Navigator Modal Toggle [F4]
        if (@event is InputEventKey f4Key && f4Key.Pressed && !f4Key.Echo && f4Key.Keycode == Key.F4)
        {
            _scenarioNavigator?.Toggle();
            GetViewport().SetInputAsHandled();
            return;
        }

        // 0b. Universal Dwarf Fortress Z-Level Slicing (Ctrl+Wheel, PageUp/Down, Q/E in Commander, Ctrl+Q/E in Hero)
        if (HandleZSliceInput(@event))
        {
            return;
        }

        // 0c. Open Inventory via Key I or Key E (Law VIII & Survival Standard)
        if (@event is InputEventKey invKey && invKey.Pressed && !invKey.Echo && (invKey.Keycode == Key.I || invKey.Keycode == Key.E))
        {
            if (GameManager.IsCreativeMode)
            {
                _creativeMenu?.Toggle();
                if (_cameraController != null)
                {
                    _cameraController.IsUiModalOpen = (_creativeMenu?.IsOpen ?? false) || _isPaused;
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            else if (_cameraController?.Mode != CameraMode.CommanderOrbit)
            {
                _heroInventoryMenu?.Toggle();
                if (_cameraController != null)
                {
                    _cameraController.IsUiModalOpen = (_heroInventoryMenu?.IsOpen ?? false) || _isPaused;
                }
                GetViewport().SetInputAsHandled();
                return;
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
                    return;
                }
            }
        }

        // 0d. Background Music Controls ([M] Mute, [N] Next, [[] Vol-, []] Vol+)
        if (_musicManager != null && _musicManager.HandleInput(@event))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        // 0d-2. Commander Building Mode: while a blueprint hologram is active, Left-Click places, [R] rotates, Right-Click cancels
        if (HandleBuildingModeInput(@event))
        {
            return;
        }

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
                GetViewport().SetInputAsHandled();
                return;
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
                    return;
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
                    return;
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
                    return;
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
                    return;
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
                return;
            }
            else if (hotbarKey.Keycode == Key.R)
            {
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

        // 0. Mouse motion during multi-block box drag in Commander Orbit (Game Mash main.ts line 2981)
        if (@event is InputEventMouseMotion mm && _dragStartVoxel.HasValue && _cameraController?.Mode == CameraMode.CommanderOrbit && _cameraController?.Camera != null)
        {
            var drag = _dragStartVoxel.Value;
            var cam = _cameraController!.Camera;
            var rayOrigin = cam.ProjectRayOrigin(mm.Position);
            var rayNormal = cam.ProjectRayNormal(mm.Position);

            if (MathF.Abs(rayNormal.Y) > 0.0001f)
            {
                float t = (drag.PlaneY - rayOrigin.Y) / rayNormal.Y;
                var pt = rayOrigin + rayNormal * t;
                int curX = (int)MathF.Floor(pt.X);
                int curZ = (int)MathF.Floor(pt.Z);

                int minX = Math.Min(drag.X, curX);
                int maxX = Math.Max(drag.X, curX);
                int minZ = Math.Min(drag.Z, curZ);
                int maxZ = Math.Max(drag.Z, curZ);

                float sx = maxX - minX + 1.02f;
                float sz = maxZ - minZ + 1.02f;
                float cx = (minX + maxX + 1) * 0.5f;
                float cz = (minZ + maxZ + 1) * 0.5f;

                if (_selectionMarquee != null && _selectionMarquee.IsDragging)
                {
                    _selectionMarquee.UpdateDrag(new Vector3I(curX, drag.Y, curZ));
                }

                if (_placementPreviewBox != null)
                {
                    _placementPreviewBox.GlobalPosition = new Vector3(cx, drag.Y + 0.5f, cz);
                    _placementPreviewBox.Scale = new Vector3(sx, 1.02f, sz);
                    _placementPreviewBox.Visible = true;
                }
            }
            return;
        }

        // 1. Interactive Voxel Mining & Placing in 3D / Commander Multi-Block Drag Designations
        if (@event is InputEventMouseButton mb)
        {
            if (_cameraController?.Camera != null)
            {
                var cam = _cameraController!.Camera;
                if (_cameraController.Mode == CameraMode.CommanderOrbit)
                {
                    if (mb.Pressed)
                    {
                        if (mb.ButtonIndex == MouseButton.Left || (mb.ButtonIndex == MouseButton.Right && !Input.IsKeyPressed(Key.Alt)))
                        {
                            var rayOrigin = cam.ProjectRayOrigin(mb.Position);
                            var rayNormal = cam.ProjectRayNormal(mb.Position);
                            var o = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
                            var d = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);
                            int sx, sy, sz;
                            float planeY;
                            if (VoxelRaycast.Cast(_voxelWorld, o, d, maxDistance: 160.0f, out var hit))
                            {
                                sx = hit.VoxelX;
                                sy = hit.VoxelY;
                                sz = hit.VoxelZ;
                                planeY = hit.VoxelY + 0.5f;
                            }
                            else if (MathF.Abs(rayNormal.Y) > 0.0001f)
                            {
                                float t = (_currentSliceY - rayOrigin.Y) / rayNormal.Y;
                                var pt = rayOrigin + rayNormal * t;
                                sx = (int)MathF.Floor(pt.X);
                                sy = (int)MathF.Round(_currentSliceY);
                                sz = (int)MathF.Floor(pt.Z);
                                planeY = _currentSliceY;
                            }
                            else
                            {
                                return;
                            }

                            _dragStartVoxel = new DragStartVoxel
                            {
                                X = sx,
                                Y = sy,
                                Z = sz,
                                PlaneY = planeY,
                                Button = mb.ButtonIndex
                            };

                            if (_selectionMarquee != null && _architectMenu != null && _architectMenu.CurrentSelection.Category != ArchitectCategory.None)
                            {
                                _selectionMarquee.ActiveDesignationMode = _architectMenu.CurrentSelection.JobKind;
                                _selectionMarquee.IsCancelMode = (mb.ButtonIndex == MouseButton.Right);
                                _selectionMarquee.StartDrag(new Vector3I(sx, sy, sz));
                            }
                            return;
                        }
                    }
                    else // !mb.Pressed (Mouse Release)
                    {
                        if (_dragStartVoxel.HasValue && mb.ButtonIndex == _dragStartVoxel.Value.Button)
                        {
                            var drag = _dragStartVoxel.Value;
                            _dragStartVoxel = null;
                            if (_selectionMarquee != null && _selectionMarquee.IsDragging)
                            {
                                _selectionMarquee.EndDrag(out _, out _);
                            }
                            if (_placementPreviewBox != null)
                            {
                                _placementPreviewBox.Scale = Vector3.One;
                            }

                            var rayOrigin = cam.ProjectRayOrigin(mb.Position);
                            var rayNormal = cam.ProjectRayNormal(mb.Position);
                            int curX = drag.X;
                            int curZ = drag.Z;
                            if (MathF.Abs(rayNormal.Y) > 0.0001f)
                            {
                                float t = (drag.PlaneY - rayOrigin.Y) / rayNormal.Y;
                                var pt = rayOrigin + rayNormal * t;
                                curX = (int)MathF.Floor(pt.X);
                                curZ = (int)MathF.Floor(pt.Z);
                            }

                            int minX = Math.Min(drag.X, curX);
                            int maxX = Math.Max(drag.X, curX);
                            int minZ = Math.Min(drag.Z, curZ);
                            int maxZ = Math.Max(drag.Z, curZ);

                            if (drag.Button == MouseButton.Right)
                            {
                                int cancelled = _colonistJobDriver?.CancelDesignationsInBox(minX, drag.Y - 2, minZ, maxX, drag.Y + 2, maxZ) ?? 0;
                                _colonyRegistry.CancelVolume(minX, drag.Y - 2, minZ, maxX, drag.Y + 2, maxZ);
                                _designationOverlay?.Redraw();
                                _lastMiningFeedback = cancelled > 0
                                    ? $"Cancelled {cancelled} designation(s) in box [{minX}..{maxX}, {minZ}..{maxZ}]"
                                    : "No designations to cancel in box.";
                                return;
                            }

                            if (drag.Button == MouseButton.Left)
                            {
                                if (_architectMenu != null &&
                                    _architectMenu.CurrentSelection.Category != ArchitectCategory.None &&
                                    PawnJobDriver3D.IsArchitectJobKind(_architectMenu.CurrentSelection.JobKind))
                                {
                                    var sel = _architectMenu.CurrentSelection;
                                    int count = 0;
                                    for (int x = minX; x <= maxX; x++)
                                    {
                                        for (int z = minZ; z <= maxZ; z++)
                                        {
                                            if (sel.JobKind == PawnJobKind.ConstructStructure)
                                            {
                                                var order = ArchitectDesignationOrder.CreateConstructStructure(x, drag.Y, z, sel.Material);
                                                _pendingArchitectOrders.Enqueue(order);
                                                _colonyRegistry.AddDesignation(in order);
                                            }
                                            else
                                            {
                                                var order = new ArchitectDesignationOrder(sel.JobKind, x, drag.Y, z);
                                                _pendingArchitectOrders.Enqueue(order);
                                                _colonyRegistry.AddDesignation(in order);
                                            }
                                            count++;
                                        }
                                    }
                                    _designationOverlay?.Redraw();
                                    _lastMiningFeedback = $"Box Designated: [{sel.Name}] ({count} blocks across [{minX},{drag.Y},{minZ} to {maxX},{drag.Y},{maxZ}])";
                                    return;
                                }
                                else if (minX == maxX && minZ == maxZ)
                                {
                                    if (GameManager.IsCreativeMode)
                                    {
                                        _pendingEdits.Enqueue(new VoxelEditAction(drag.X, drag.Y, drag.Z, MaterialId.None, IsMine: true, default, 0, IsInstant: true));
                                        _lastMiningFeedback = $"Instant Mined ({drag.X}, {drag.Y}, {drag.Z}) [Creative Mode]";
                                    }
                                    return;
                                }
                            }
                        }
                    }
                    return;
                }

                if (!mb.Pressed)
                {
                    if (mb.ButtonIndex == MouseButton.Left)
                    {
                        _isHeroMining = false;
                        _heroStrikeCooldownTimer = 0.0f;
                        _currentHeroTargetVoxel = (int.MinValue, int.MinValue, int.MinValue);
                    }
                    return;
                }

                if (mb.Pressed && _cameraController.Mode == CameraMode.HeroFirstPerson)
                {
                    if (mb.ButtonIndex == MouseButton.WheelUp)
                    {
                        if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
                        {
                            int prev = (_arcaneHotbarController.ActiveSpellIndex - 1 + ArcaneHotbarController.SpellSlotCount) % ArcaneHotbarController.SpellSlotCount;
                            _arcaneHotbarController.SelectSpellSlot(prev);
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        _tactileHotbarHud?.CycleSlot(-1);
                        SyncHeroArmEquippedTool();
                        GetViewport().SetInputAsHandled();
                        return;
                    }
                    else if (mb.ButtonIndex == MouseButton.WheelDown)
                    {
                        if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
                        {
                            int next = (_arcaneHotbarController.ActiveSpellIndex + 1) % ArcaneHotbarController.SpellSlotCount;
                            _arcaneHotbarController.SelectSpellSlot(next);
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        _tactileHotbarHud?.CycleSlot(1);
                        SyncHeroArmEquippedTool();
                        GetViewport().SetInputAsHandled();
                        return;
                    }
                }

                var camPos = cam.GlobalPosition;
                var camFwd = -cam.GlobalTransform.Basis.Z;

                SVector3 origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
                SVector3 dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);
                float maxDist = 10.0f;

                // Left Click -> Mine Voxel via Universal Kinetic Striker (or Dispatch Architect Designation in Commander Mode)
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    _isHeroMining = true;
                    if (_cameraController.Mode == CameraMode.HeroFirstPerson)
                    {
                        TryDeliverHeroMiningStrike();
                    }
                    else if (_cameraController.Mode == CameraMode.CommanderOrbit)
                    {
                        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var hit))
                        {
                            var hitNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
                            var targetVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                            int exposedMask = CalculateExposedFacesMask(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                            if (_architectMenu != null &&
                                _architectMenu.CurrentSelection.Category != ArchitectCategory.None &&
                                PawnJobDriver3D.IsArchitectJobKind(_architectMenu.CurrentSelection.JobKind))
                            {
                                var sel = _architectMenu.CurrentSelection;
                                if (sel.JobKind == PawnJobKind.ConstructStructure)
                                {
                                    var verdict = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit);
                                    if (verdict != VoxelPlacementRules.PlacementVerdict.Valid)
                                    {
                                        _lastMiningFeedback = $"Cannot designate {sel.Name}: target ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}) is {verdict}.";
                                    }
                                    else
                                    {
                                        var (px, py, pz) = hit.PlacementVoxel;
                                        var order = ArchitectDesignationOrder.CreateConstructStructure(px, py, pz, sel.Material);
                                        _pendingArchitectOrders.Enqueue(order);
                                        _lastMiningFeedback = $"Architect Order Queued: [{sel.Name}] -> Colonist building at ({px}, {py}, {pz})";
                                    }
                                }
                                else
                                {
                                    var order = new ArchitectDesignationOrder(sel.JobKind, hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                                    _pendingArchitectOrders.Enqueue(order);
                                    _lastMiningFeedback = $"Architect Order Queued: [{sel.Name}] -> Colonist dispatched to ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ})";
                                }
                            }
                            else if (GameManager.IsCreativeMode)
                            {
                                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, default, 0, IsInstant: true));
                                _lastMiningFeedback = $"Instant Mined ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) [Creative Mode]";
                                _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, targetVoxel.Material, 1.0f, exposedMask, DfStrikeResultType.Shattered);
                            }
                            else
                            {
                                _heroHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
                                var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);
                                int slotIdx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);

                                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, Striker: toolStriker, SlotIndex: slotIdx, IsInstant: false));

                                var hitCoord = (hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                                float currentProgress = PredictMiningProgress(hitCoord, targetVoxel.Material, in toolStriker, includeNextStrike: true);

                                var targetProps = MaterialRegistry.GetProperties(targetVoxel.Material);
                                float dt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in toolStriker, in targetProps);
                                float appliedShear = UniversalKineticStrikerEngine.CalculateShearStressKpa(in toolStriker, dt);

                                DfStrikeResultType strikeResult = appliedShear < targetProps.ShearYield
                                    ? DfStrikeResultType.Deflected
                                    : (currentProgress >= 1.0f ? DfStrikeResultType.Shattered : DfStrikeResultType.PlasticDeformation);

                                _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, targetVoxel.Material, currentProgress, exposedMask, strikeResult);
                            }
                        }
                    }
                }
                // Right Click -> Talk to Colonist Pawn, or Place Voxel / Plant Subterranean Seed
                else if (mb.ButtonIndex == MouseButton.Right)
                {
                    _cameraController.TriggerHeroActionSwing();
                    _heroArm?.TriggerSwing(0.18f);

                    // Arcane Spellcasting Priority: When Arcane Hotbar is active, Right-Click evaluates continuous spell physics & voxel impact
                    if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
                    {
                        ref readonly var activeSpell = ref _arcaneHotbarController.ActiveSpellTensor;
                        ContinuousMagicSliderEngine.CalculateResourceCosts(in activeSpell, out float manaCost, out float stamCost);

                        if (_heroManaCurrent < manaCost * 0.15f)
                        {
                            _lastMiningFeedback = $"[MANA DEPLETED] Required: {manaCost:F1} | Current: {_heroManaCurrent:F1}";
                            TriggerAlertBanner($"⚡ Insufficient Mana ({_heroManaCurrent:F0}/{_heroManaMax:F0}) to cast {activeSpell.SubstanceCore}!", 1.5f, new Color(1.0f, 0.35f, 0.35f));
                            GetViewport().SetInputAsHandled();
                            return;
                        }

                        // Deduct Authoritative Mana & Stamina
                        _heroManaCurrent = Math.Max(0.0f, _heroManaCurrent - manaCost * 0.20f);
                        _heroStaminaCurrent = Math.Max(0.0f, _heroStaminaCurrent - stamCost * 0.15f);

                        // Record Experiential Mastery Ladder
                        _spellMasteryRecord.RecordChanneledTick(activeSpell.SubstanceCore, activeSpell.MassFlowRateKgPerSec);
                        _spellMasteryRecord.TotalSpellsCast++;

                        float ambientTemp = 293.15f;
                        float ambientHum = 0.75f;
                        var tel = _arcaneHotbarController.CastActiveSpell(ambientTemp, ambientHum, 1.0f / 60.0f);

                        // Gap G7 / NODE_DYNAMIC_ARCANE_VOXEL_IMPACT: Evaluate CPU integer DDA raycast for voxel interaction & phase transmutations
                        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 32.0f, out var arcHit, hitFluids: true))
                        {
                            var (plX, plY, plZ) = arcHit.PlacementVoxel;
                            var impact = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(
                                _voxelWorld,
                                arcHit.VoxelX, arcHit.VoxelY, arcHit.VoxelZ,
                                plX, plY, plZ,
                                in _arcaneHotbarController.ActiveSpellTensor);

                            // Trigger Universal Slider-Driven GPU Particle Burst
                            Vector3 hitWorldPos = new Vector3(arcHit.VoxelX + 0.5f, arcHit.VoxelY + 0.5f, arcHit.VoxelZ + 0.5f);
                            Vector3 godotDir = new Vector3(dir.X, dir.Y, dir.Z);
                            _arcaneParticleEmitter?.TriggerSpellBurst(hitWorldPos, godotDir, in activeSpell);

                            if (impact.DidMutateVoxel)
                            {
                                _needsRemesh = true;
                                _placementAudioPlayer?.Play();
                                _lastMiningFeedback = impact.NarrativeFeedback;

                                // Trigger tactile shattered voxel debris particle burst
                                _arcaneParticleEmitter?.TriggerExcavationDebrisBurst(
                                    hitWorldPos,
                                    impact.NewMaterial != MaterialId.None ? impact.NewMaterial : MaterialId.RockGranite,
                                    impact.VoxelsMutatedCount);

                                // Concussive screen trauma for high-overpressure blasts and meteor impacts
                                if (impact.Effect == ArcaneVoxelImpactEffect.RadialShockwaveExcavation ||
                                    impact.Effect == ArcaneVoxelImpactEffect.CelestialMeteorCrater ||
                                    activeSpell.DestructiveYieldOverpressureKpa >= 4800.0f)
                                {
                                    _cameraController?.AddTrauma(0.55f);
                                }

                                TriggerAlertBanner(impact.NarrativeFeedback, 3.5f, new Color(0.2f, 0.9f, 1.0f));
                                _commandChat?.AddLogMessage($"[color=#00e5ff]✨ Arcane Impact:[/color] {impact.NarrativeFeedback}");
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                        }
                        else
                        {
                            // Open-air spellcast burst
                            Vector3 airPos = new Vector3(origin.X + dir.X * 16.0f, origin.Y + dir.Y * 16.0f, origin.Z + dir.Z * 16.0f);
                            Vector3 godotDir = new Vector3(dir.X, dir.Y, dir.Z);
                            _arcaneParticleEmitter?.TriggerSpellBurst(airPos, godotDir, in activeSpell);
                        }

                        _lastMiningFeedback = $"[CAST {_arcaneHotbarController.ActiveSpellTensor.SubstanceCore}] Thrust: {tel.KineticThrustNewtons:F1}N | Phase: {tel.PhaseState} | Exp: {tel.ThermalExpansionRatio:F1}x | Mass: {tel.TotalMassManifestedKg:F2}kg";
                        _placementAudioPlayer?.Play();
                        GetViewport().SetInputAsHandled();
                        return;
                    }

                    // Social Interaction, Medical Treatment & Tribal Barter Priority: If targeting an entity within 4m
                    bool isTroglodyte = _targetedEntityId >= 301 && _targetedEntityId <= 303;
                    string heldKey = _tactileHotbarHud != null ? _tactileHotbarHud.ActiveItem.Key : "";
                    var heldArchetype = GetActiveHeldSimItemArchetype();

                    if ((_targetedEntityIsPawn || isTroglodyte) && _targetedEntityId != 0 && _targetedEntityDistance <= 4.0f)
                    {
                        var entityAction = SimItemActionDispatcher.EvaluateEntityTargetAction(heldArchetype, isTroglodyte);
                        if (entityAction.Handled)
                        {
                            switch (entityAction.Outcome)
                            {
                                case SimItemActionDispatcher.ItemActionOutcomeKind.BarterOffer:
                                    TriggerTroglodyteBarter(_targetedEntityId);
                                    return;
                                case SimItemActionDispatcher.ItemActionOutcomeKind.ColonistHeal:
                                    if (heldArchetype == SimItemArchetypeId.SporeFilterGasMask) TriggerGiveGasMaskToColonist();
                                    else if (heldArchetype == SimItemArchetypeId.HeartyDwarvenAle) TriggerShareAleWithColonist();
                                    else if (heldArchetype == SimItemArchetypeId.CinderTincture) TriggerTreatColonistWithTincture();
                                    return;
                            }
                        }
                        TriggerColonistDialogue(_targetedEntityId);
                        return;
                    }

                    // Self-Consumption / Equipment Priority via Unmanaged Dispatcher into open air (not targeting a world block)
                    bool isTargetingWorldBlock = VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out _);
                    if (!isTargetingWorldBlock)
                    {
                        var openAirAction = SimItemActionDispatcher.EvaluateOpenAirAction(heldArchetype, in _heroWaterBucketState);
                        if (openAirAction.Handled)
                        {
                            switch (openAirAction.Outcome)
                            {
                                case SimItemActionDispatcher.ItemActionOutcomeKind.EquipApparel:
                                    TriggerToggleGasMask();
                                    return;
                                case SimItemActionDispatcher.ItemActionOutcomeKind.ConsumeIngest:
                                    if (heldArchetype == SimItemArchetypeId.HeartyDwarvenAle ||
                                        heldArchetype == SimItemArchetypeId.DwarvenWine ||
                                        heldArchetype == SimItemArchetypeId.DwarvenBeer ||
                                        heldArchetype == SimItemArchetypeId.DwarvenRum)
                                    {
                                        TriggerHeroDrinkAle(heldArchetype);
                                    }
                                    else if (heldArchetype == SimItemArchetypeId.CinderTincture) TriggerHeroApplyTincture();
                                    else
                                    {
                                        _heroStaminaCurrent = Math.Min(_heroStaminaMax, _heroStaminaCurrent + openAirAction.StatDelta);
                                        TriggerAlertBanner(openAirAction.FeedbackMessage, 2.5f, new Color(0.4f, 0.9f, 0.4f));
                                    }
                                    return;
                                case SimItemActionDispatcher.ItemActionOutcomeKind.FluidHandle:
                                    TriggerAlertBanner(openAirAction.FeedbackMessage, 2.5f, new Color(0.4f, 0.8f, 1.0f));
                                    _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Fluid Telemetry:[/color] {openAirAction.FeedbackMessage}");
                                    return;
                            }
                        }
                    }

                    // In-World Dwarven Minecart Mounting & Kinetic Riding Priority (Law IV, VIII, IX)
                    if (_mechanicalPresenter != null && _mechanicalPresenter.IsTargetingMinecart(camPos, camFwd, maxDist, out _))
                    {
                        TriggerToggleMinecartRide();
                        return;
                    }

                    // In-World Mechanical Power Grid Gear Clutch Priority (Law IV, VIII, IX)
                    if (IsTargetingGearClutch(camPos, camFwd, maxDist, out _))
                    {
                        TriggerToggleGearClutch();
                        return;
                    }

                    bool hitFluids = heldArchetype == SimItemArchetypeId.IronBandedWaterBucket ||
                                     heldArchetype == SimItemArchetypeId.VolcanicMagmaCrucible ||
                                     heldArchetype == SimItemArchetypeId.RunicSpringBucket;
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var hit, hitFluids: hitFluids))
                    {
                        // In-World Dark Slab Reading Priority (Law IV & XI)
                        if (IsTargetingNecromancerDeathSlab(hit.VoxelX, hit.VoxelY, hit.VoxelZ, out var matchedSpire))
                        {
                            TriggerReadDarkSlab(in matchedSpire);
                            return;
                        }

                        // In-World Physical Crafting Stations Priority (Law IV, VIII, IX & Tactile Parity)
                        if (_forgeStation.IsTargetingHearth(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerForgeHearthInteraction();
                            return;
                        }
                        if (_forgeStation.IsTargetingTrough(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerForgeQuenchInteraction();
                            return;
                        }
                        if (_forgeStation.IsTargetingAnvil(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerAnvilReforge();
                            return;
                        }
                        if (_forgeStation.IsTargetingGrindstone(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerGrindstoneHoning();
                            return;
                        }
                        if (_blastFurnaceStation.IsTargetingCrucible(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerFurnaceCrucibleInteraction();
                            return;
                        }
                        if (_blastFurnaceStation.IsTargetingBellows(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerFurnaceBellowsInteraction();
                            return;
                        }
                        if (_blastFurnaceStation.IsTargetingTapHole(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerFurnaceTapInteraction();
                            return;
                        }
                        if (_blastFurnaceStation.IsTargetingMoldBed(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerFurnaceMoldBedInteraction();
                            return;
                        }
                        if (_alembicStation.IsTargetingRetort(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerAlembicRetortInteraction();
                            return;
                        }
                        if (_alembicStation.IsTargetingCondenser(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerAlembicCondenserInteraction();
                            return;
                        }
                        if (_alembicStation.IsTargetingFermentVat(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerAlembicVatInteraction();
                            return;
                        }
                        if (_alembicStation.IsTargetingHearth(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerAlembicHearthInteraction();
                            return;
                        }
                        if (MathF.Abs(hit.VoxelX - _tradeDepotState.AnchorPosition.X) <= 2 && MathF.Abs(hit.VoxelZ - _tradeDepotState.AnchorPosition.Z) <= 2 && hit.VoxelY >= _tradeDepotState.AnchorPosition.Y - 1 && hit.VoxelY <= _tradeDepotState.AnchorPosition.Y + 2)
                        {
                            TriggerTradeDepotInteraction();
                            return;
                        }
                        if (MathF.Abs(hit.VoxelX - _sluiceGateState.Position.X) <= 1 && MathF.Abs(hit.VoxelZ - _sluiceGateState.Position.Z) <= 1 && hit.VoxelY >= _sluiceGateState.Position.Y - 1 && hit.VoxelY <= _sluiceGateState.Position.Y + 2)
                        {
                            TriggerSluiceGateInteraction();
                            return;
                        }
                        if ((MathF.Abs(hit.VoxelX - _waterwheelState.Position.X) <= 1 && MathF.Abs(hit.VoxelZ - _waterwheelState.Position.Z) <= 1 && hit.VoxelY >= _waterwheelState.Position.Y - 1 && hit.VoxelY <= _waterwheelState.Position.Y + 2) ||
                            (hit.VoxelX == (int)_waterwheelState.Position.X && hit.VoxelY >= (int)_waterwheelState.Position.Y - 1 && hit.VoxelY <= (int)_waterwheelState.Position.Y + 1 && hit.VoxelZ >= (int)_waterwheelState.Position.Z - 5 && hit.VoxelZ <= (int)_waterwheelState.Position.Z))
                        {
                            TriggerWaterwheelClutchInteraction();
                            return;
                        }
                        var targetStationVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                        if (targetStationVoxel.Material == MaterialId.SoilSilt)
                        {
                            TriggerCropPlantingInteraction(in hit);
                            return;
                        }
                        if (targetStationVoxel.Material == MaterialId.MetalIron)
                        {
                            TriggerAnvilReforge();
                            return;
                        }
                        if (targetStationVoxel.Material == MaterialId.RockSandstone)
                        {
                            TriggerGrindstoneHoning();
                            return;
                        }
                        if (IsTargetingStorageCrate(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            OpenContainerMenu();
                            return;
                        }

                        var verdict = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit);
                        if (verdict != VoxelPlacementRules.PlacementVerdict.Valid)
                        {
                            _lastMiningFeedback = $"Cannot place block: target cell ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}) is {verdict}.";
                            return;
                        }

                        var heroBounds = _snapshotBuffer.Current.HeroKinematicState.Bounds;
                        if (VoxelPlacementRules.CellOverlapsBody(hit.PlaceX, hit.PlaceY, hit.PlaceZ, heroBounds.Min, heroBounds.Max))
                        {
                            _lastMiningFeedback = $"Cannot place block at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}): blocked by hero body!";
                            return;
                        }

                        var (placeX, placeY, placeZ) = hit.PlacementVoxel;

                        // Check Architect Menu selection in Commander Mode first -> dispatch autonomous 3D construction job to PawnJobDriver3D
                        if (_cameraController.Mode == CameraMode.CommanderOrbit &&
                            _architectMenu != null &&
                            _architectMenu.CurrentSelection.Material != MaterialId.None &&
                            !GameManager.IsCreativeMode)
                        {
                            var sel = _architectMenu.CurrentSelection;
                            var order = ArchitectDesignationOrder.CreateConstructStructure(placeX, placeY, placeZ, sel.Material);
                            _pendingArchitectOrders.Enqueue(order);
                            _lastMiningFeedback = $"Architect Construction Order: [{sel.Name}] -> Colonist building at ({placeX}, {placeY}, {placeZ})";
                            return;
                        }

                        // Creative Mode or direct placement
                        MaterialId customMat = MaterialId.None;
                        if (_architectMenu != null && _architectMenu.CurrentSelection.Material != MaterialId.None)
                        {
                            customMat = _architectMenu.CurrentSelection.Material;
                        }
                        else if (GameManager.IsCreativeMode && _creativeEquippedMaterial != MaterialId.None)
                        {
                            customMat = _creativeEquippedMaterial;
                        }

                        if (customMat != MaterialId.None)
                        {
                            _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, customMat, IsMine: false));
                            _placementAudioPlayer?.Play();
                            string matName = MaterialRegistry.GetMaterialName(customMat);
                            _lastMiningFeedback = $"Constructed {matName} at ({placeX}, {placeY}, {placeZ}) [Placement]";
                            return;
                        }

                        // Water Bucket / Runic Spring Bucket with Authentic DF Thermal Quenching (Water + Magma -> Obsidian) and 12L Mass Conservation
                        if (heldArchetype == SimItemArchetypeId.IronBandedWaterBucket || heldArchetype == SimItemArchetypeId.RunicSpringBucket)
                        {
                            var targetV = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                            var placeV = _voxelWorld.GetVoxel(placeX, placeY, placeZ);

                            if (targetV.Material == MaterialId.LiquidWater)
                            {
                                if (_heroWaterBucketState.IsFull)
                                {
                                    TriggerAlertBanner("💧 BUCKET FULL: 12.0L capacity reached (14.50 kg gross mass)!", 2.5f, new Color(0.4f, 0.8f, 1.0f));
                                    return;
                                }

                                if (_heroWaterBucketState.TryScoopFluid(MaterialId.LiquidWater, 285.0f))
                                {
                                    _placementAudioPlayer?.Play();
                                    _lastMiningFeedback = $"💧 BUCKET FILLED: Scooped {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}L spring water (Gross: {_heroWaterBucketState.TotalMassKg:F2} kg)!";
                                    TriggerAlertBanner($"💧 BUCKET FILLED: {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}L water (Gross: {_heroWaterBucketState.TotalMassKg:F2} kg)!", 3.0f, new Color(0.4f, 0.8f, 1.0f));
                                    _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Bucket Refilled:[/color] Scooped {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}L water at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}).");
                                }
                                return;
                            }

                            if (_heroWaterBucketState.IsEmpty)
                            {
                                TriggerAlertBanner("💧 BUCKET EMPTY: Container holds 0.0L water! Scoop from a subterranean water pool first.", 2.5f, new Color(1.0f, 0.4f, 0.4f));
                                _lastMiningFeedback = "💧 BUCKET EMPTY: Cannot pour with an empty bucket.";
                                return;
                            }

                            if (!_heroWaterBucketState.TryDischargeFluid(out var dischargedMat, out float dischargedLiters, out float dischargedTempK))
                            {
                                return;
                            }

                            if (targetV.Material == MaterialId.LiquidMagma)
                            {
                                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                                {
                                    TemperatureKelvin = 1350.0f,
                                    FluidVolumeM3 = 1.0f,
                                    PhaseState = 0
                                };
                                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                                    ref magmaCell,
                                    waterVolumeM3: dischargedLiters / 1000.0f,
                                    waterTemperatureKelvin: dischargedTempK,
                                    contactAreaM2: 1.0f,
                                    dtSeconds: 1.0f / 60.0f,
                                    out float heatJoules,
                                    out float steamM3);

                                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                                    ? MaterialId.RockObsidian
                                    : MaterialId.RockBasalt;

                                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 320));
                                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, solidMat, IsMine: false));
                                _placementAudioPlayer?.Play();
                                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 1.0f, hit.VoxelZ + 0.5f), steamM3);
                                _lastMiningFeedback = $"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat} ({steamM3:F1} m³ flash steam)!";
                                TriggerAlertBanner($"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat}!", 4.0f, new Color(0.85f, 0.4f, 1.0f));
                                _commandChat?.AddLogMessage($"[color=#ba68c8]🌋 Rapid Thermal Quench![/color] {solidMat} formed, {steamM3:F1} m³ flash steam generated ({heatJoules / 1e6f:F1} MJ exchanged)!");
                                _needsRemesh = true;
                                return;
                            }
                            if (placeV.Material == MaterialId.LiquidMagma)
                            {
                                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                                {
                                    TemperatureKelvin = 1350.0f,
                                    FluidVolumeM3 = 1.0f,
                                    PhaseState = 0
                                };
                                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                                    ref magmaCell,
                                    waterVolumeM3: dischargedLiters / 1000.0f,
                                    waterTemperatureKelvin: dischargedTempK,
                                    contactAreaM2: 1.0f,
                                    dtSeconds: 1.0f / 60.0f,
                                    out float heatJoules,
                                    out float steamM3);

                                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                                    ? MaterialId.RockObsidian
                                    : MaterialId.RockBasalt;

                                _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 320));
                                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, solidMat, IsMine: false));
                                _placementAudioPlayer?.Play();
                                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(placeX + 0.5f, placeY + 1.0f, placeZ + 0.5f), steamM3);
                                _lastMiningFeedback = $"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat} ({steamM3:F1} m³ flash steam)!";
                                TriggerAlertBanner($"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat}!", 4.0f, new Color(0.85f, 0.4f, 1.0f));
                                _commandChat?.AddLogMessage($"[color=#ba68c8]🌋 Rapid Thermal Quench![/color] {solidMat} formed, {steamM3:F1} m³ flash steam generated ({heatJoules / 1e6f:F1} MJ exchanged)!");
                                _needsRemesh = true;
                                return;
                            }

                            // Normal Water Placement: 12L poured creates level 7 water cell
                            _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidWater, 285, 7));
                            _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, MaterialId.LiquidWater, IsMine: false));
                            _placementAudioPlayer?.Play();
                            _lastMiningFeedback = $"💧 Water Discharged: {dischargedLiters:F1}L subterranean water poured at ({placeX}, {placeY}, {placeZ})";
                            TriggerAlertBanner($"💧 Water Discharged: {dischargedLiters:F1}L water poured!", 3.0f, new Color(0.4f, 0.8f, 1.0f));
                            _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Water Discharged:[/color] {dischargedLiters:F1}L subterranean water at ({placeX}, {placeY}, {placeZ}).");
                            _needsRemesh = true;
                            return;
                        }

                        // Magma Crucible with Authentic DF Thermal Quenching (Magma + Water -> Basalt) and 12L Mass Conservation
                        if (heldArchetype == SimItemArchetypeId.VolcanicMagmaCrucible)
                        {
                            var targetV = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                            var placeV = _voxelWorld.GetVoxel(placeX, placeY, placeZ);

                            if (targetV.Material == MaterialId.LiquidMagma)
                            {
                                if (_heroMagmaCrucibleState.IsFull)
                                {
                                    TriggerAlertBanner("🔥 CRUCIBLE FULL: 12.0L capacity reached (34.90 kg gross mass)!", 2.5f, new Color(1.0f, 0.5f, 0.2f));
                                    return;
                                }

                                if (_heroMagmaCrucibleState.TryScoopFluid(MaterialId.LiquidMagma, 1350.0f))
                                {
                                    _placementAudioPlayer?.Play();
                                    _lastMiningFeedback = $"🔥 CRUCIBLE FILLED: Scooped {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}L molten basalt lava (Gross: {_heroMagmaCrucibleState.TotalMassKg:F2} kg)!";
                                    TriggerAlertBanner($"🔥 CRUCIBLE FILLED: {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}L magma (Gross: {_heroMagmaCrucibleState.TotalMassKg:F2} kg)!", 3.0f, new Color(1.0f, 0.5f, 0.2f));
                                    _commandChat?.AddLogMessage($"[color=#ff7043]🔥 Crucible Refilled:[/color] Scooped {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}L molten lava at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}).");
                                }
                                return;
                            }

                            if (_heroMagmaCrucibleState.IsEmpty)
                            {
                                TriggerAlertBanner("🔥 CRUCIBLE EMPTY: Holds 0.0L magma! Scoop from a subterranean magma pool first.", 2.5f, new Color(1.0f, 0.4f, 0.4f));
                                _lastMiningFeedback = "🔥 CRUCIBLE EMPTY: Cannot pour with an empty crucible.";
                                return;
                            }

                            if (!_heroMagmaCrucibleState.TryDischargeFluid(out var dischargedMat, out float dischargedLiters, out float dischargedTempK))
                            {
                                return;
                            }

                            if (targetV.Material == MaterialId.LiquidWater)
                            {
                                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                                {
                                    TemperatureKelvin = dischargedTempK,
                                    FluidVolumeM3 = dischargedLiters / 1000.0f,
                                    PhaseState = 0
                                };
                                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                                    ref magmaCell,
                                    waterVolumeM3: 1.0f,
                                    waterTemperatureKelvin: 285.0f,
                                    contactAreaM2: 0.8f,
                                    dtSeconds: 1.0f / 60.0f,
                                    out float heatJoules,
                                    out float steamM3);

                                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                                    ? MaterialId.RockObsidian
                                    : MaterialId.RockBasalt;

                                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 380));
                                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, solidMat, IsMine: false));
                                _placementAudioPlayer?.Play();
                                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 1.0f, hit.VoxelZ + 0.5f), steamM3);
                                _lastMiningFeedback = $"🔥 RAPID THERMAL QUENCH! Molten lava met water -> {solidMat} formed ({steamM3:F1} m³ flash steam)!";
                                TriggerAlertBanner($"🔥 RAPID THERMAL QUENCH! Magma met water -> {solidMat} formed!", 4.0f, new Color(1.0f, 0.5f, 0.2f));
                                _commandChat?.AddLogMessage($"[color=#ff7043]🔥 Rapid Thermal Quench![/color] 1350K basalt lava met water -> {solidMat} solidified ({steamM3:F1} m³ steam produced)!");
                                _needsRemesh = true;
                                return;
                            }
                            if (placeV.Material == MaterialId.LiquidWater)
                            {
                                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                                {
                                    TemperatureKelvin = dischargedTempK,
                                    FluidVolumeM3 = dischargedLiters / 1000.0f,
                                    PhaseState = 0
                                };
                                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                                    ref magmaCell,
                                    waterVolumeM3: 1.0f,
                                    waterTemperatureKelvin: 285.0f,
                                    contactAreaM2: 0.8f,
                                    dtSeconds: 1.0f / 60.0f,
                                    out float heatJoules,
                                    out float steamM3);

                                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                                    ? MaterialId.RockObsidian
                                    : MaterialId.RockBasalt;

                                _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 380));
                                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, solidMat, IsMine: false));
                                _placementAudioPlayer?.Play();
                                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(placeX + 0.5f, placeY + 1.0f, placeZ + 0.5f), steamM3);
                                _lastMiningFeedback = $"🔥 RAPID THERMAL QUENCH! Molten lava met water -> {solidMat} formed ({steamM3:F1} m³ flash steam)!";
                                TriggerAlertBanner($"🔥 RAPID THERMAL QUENCH! Magma met water -> {solidMat} formed!", 4.0f, new Color(1.0f, 0.5f, 0.2f));
                                _commandChat?.AddLogMessage($"[color=#ff7043]🔥 Rapid Thermal Quench![/color] 1350K basalt lava met water -> {solidMat} solidified ({steamM3:F1} m³ steam produced)!");
                                _needsRemesh = true;
                                return;
                            }

                            // Normal Magma Placement: 12L basalt lava fluid (Level 7)
                            _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidMagma, 1350, 7));
                            _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, MaterialId.LiquidMagma, IsMine: false));
                            _placementAudioPlayer?.Play();
                            _lastMiningFeedback = $"🌋 Magma Poured: {dischargedLiters:F1}L basalt lava flowing at ({placeX}, {placeY}, {placeZ})";
                            TriggerAlertBanner($"🌋 Magma Poured: {dischargedLiters:F1}L basalt lava flowing!", 3.0f, new Color(1.0f, 0.4f, 0.1f));
                            _commandChat?.AddLogMessage($"[color=#ff5722]🌋 Magma Poured:[/color] {dischargedLiters:F1}L basalt lava placed at ({placeX}, {placeY}, {placeZ}).");
                            _needsRemesh = true;
                            return;
                        }

                        if (heldArchetype == SimItemArchetypeId.PlumpHelmetMushroom) // Plump Helmet Spores
                        {
                            // Validate subterranean agriculture requirements:
                            // Check floor voxel directly beneath placement coordinate (placeY - 1)
                            var floorVoxel = _voxelWorld.GetVoxel(placeX, placeY - 1, placeZ);
                            bool hasMudSilt = floorVoxel.CustomData.MudSilt >= MudSiltDepth.LightDust;
                            bool isSoil = !floorVoxel.IsAir && MaterialRegistry.GetProperties(floorVoxel.Material).Category == MaterialCategory.Soil;

                            if (hasMudSilt || isSoil)
                            {
                                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, MaterialId.FloraPlumpHelmet, IsMine: false));
                                _placementAudioPlayer?.Play();
                                string floorDesc = hasMudSilt ? $"Mud Silt ({floorVoxel.CustomData.MudSilt})" : $"Soil ({floorVoxel.Material})";
                                _lastMiningFeedback = $"Planted Plump Helmet crop at ({placeX}, {placeY}, {placeZ}) on {floorDesc} floor! [Subterranean Agriculture]";
                                GD.Print($"[Chimera.Agriculture] Planted Plump Helmet at ({placeX},{placeY},{placeZ}) on {floorDesc} floor.");
                            }
                            else
                            {
                                string floorMatName = floorVoxel.IsAir ? "Air" : floorVoxel.Material.ToString();
                                _lastMiningFeedback = $"Cannot plant Plump Helmet: Floor ({floorMatName}) lacks mud silt or soil! Underground crops require silt or soil.";
                                GD.Print($"[Chimera.Agriculture] Planting failed at ({placeX},{placeY},{placeZ}): floor is {floorMatName} with 0 mud silt.");
                            }
                            return;
                        }
                        else
                        {
                            // Select construction material from authoritative SimItemArchetypeRegistry (Law V & Law VIII)
                            var def = SimItemArchetypeRegistry.GetDefinition(heldArchetype);
                            MaterialId buildMat = def.Classification == SimItemClassification.SolidVoxelBlock && def.DefaultMaterial != MaterialId.None
                                ? def.DefaultMaterial
                                : heldKey switch
                                {
                                    "silt_block" => MaterialId.SoilSilt,
                                    "adamantine_wafer" => MaterialId.MetalAdamantine,
                                    _ => MaterialId.RockGranite
                                };

                            if (_mountedSkyCreatureId >= 0 && _mountedSkyCreatureId < _skyCreatureEngine.CreatureCount &&
                                _skyCreatureEngine.Creatures[_mountedSkyCreatureId].Kind == SkyCreatureKind.SkyLeviathan)
                            {
                                float addedMassKg = Math.Max(25f, MaterialRegistry.GetProperties(buildMat).SolidDensity * 0.125f);
                                _skyCreatureEngine.TryExpandNomadDeck(_mountedSkyCreatureId, addedMassKg);
                                _lastMiningFeedback = $"Expanded SkyLeviathan Nomad Deck (+{addedMassKg:F0}kg {buildMat}, EqAlt: {_skyCreatureEngine.Creatures[_mountedSkyCreatureId].TargetCruiseAltitudeM:F1}m)";
                            }
                            else
                            {
                                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, buildMat, IsMine: false));
                                _placementAudioPlayer?.Play();
                                _lastMiningFeedback = $"Constructed {buildMat} at ({placeX}, {placeY}, {placeZ}) [Fortification Construction]";
                            }
                        }
                    }
                }
            }
        }
    }

    private bool HandleZSliceInput(InputEvent @event)
    {
        // 1. Mouse Wheel Z-Slicing with Ctrl (works in both Hero First-Person and Commander Orbit)
        if (@event is InputEventMouseButton mbWheel && mbWheel.Pressed)
        {
            bool isCtrl = mbWheel.CtrlPressed || Input.IsKeyPressed(Key.Ctrl) || Input.IsPhysicalKeyPressed(Key.Ctrl);

            if (isCtrl)
            {
                if (mbWheel.ButtonIndex == MouseButton.WheelUp)
                {
                    StepZSlice(1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                else if (mbWheel.ButtonIndex == MouseButton.WheelDown)
                {
                    StepZSlice(-1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
        }

        // 2. Keyboard Z-Slicing (PageUp/PageDown, Q/E in Commander, Ctrl+Q/E in Hero)
        if (@event is InputEventKey navKey && navKey.Pressed && !navKey.Echo)
        {
            bool isCtrl = navKey.CtrlPressed || Input.IsKeyPressed(Key.Ctrl) || Input.IsPhysicalKeyPressed(Key.Ctrl);

            if (navKey.Keycode == Key.Pageup)
            {
                StepZSlice(1.0f);
                GetViewport().SetInputAsHandled();
                return true;
            }
            else if (navKey.Keycode == Key.Pagedown)
            {
                StepZSlice(-1.0f);
                GetViewport().SetInputAsHandled();
                return true;
            }
            else if (_cameraController?.Mode == CameraMode.CommanderOrbit)
            {
                if (navKey.Keycode == Key.E)
                {
                    StepZSlice(1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                else if (navKey.Keycode == Key.Q)
                {
                    StepZSlice(-1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
            else if (_cameraController?.Mode != CameraMode.CommanderOrbit && isCtrl)
            {
                if (navKey.Keycode == Key.E)
                {
                    StepZSlice(1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                else if (navKey.Keycode == Key.Q)
                {
                    StepZSlice(-1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
        }

        return false;
    }

    private void StepZSlice(float delta)
    {
        if (delta < 0.0f) // Slicing downwards into terrain
        {
            if (_currentSliceY >= 200.0f && _cameraController != null)
            {
                // Anchor to 4 blocks above hero feet (integer snapped) so the roof is sliced while keeping the player visible
                float heroY = _cameraController.HeroPosition.Y;
                _currentSliceY = MathF.Floor(heroY) + 4.0f;
            }
            else
            {
                _currentSliceY = Mathf.Clamp(MathF.Floor(_currentSliceY) - 1.0f, -96.0f, 256.0f);
            }
            _lastMiningFeedback = $"Z-Slice (Down): Y = {_currentSliceY:F0}m [Dwarf Fortress Stratigraphy Cut]";
        }
        else // Slicing upwards
        {
            if (_currentSliceY < 200.0f && _cameraController != null && _currentSliceY >= _cameraController.HeroPosition.Y + 16.0f)
            {
                _currentSliceY = 256.0f;
                _lastMiningFeedback = "Z-Slice: Full Elevation Uncapped (Y = 256m)";
            }
            else
            {
                _currentSliceY = Mathf.Clamp(MathF.Floor(_currentSliceY) + 1.0f, -96.0f, 256.0f);
                _lastMiningFeedback = $"Z-Slice (Up): Y = {_currentSliceY:F0}m [Dwarf Fortress Stratigraphy Cut]";
            }
        }

        _voxelPresentation?.SetSliceY(_currentSliceY);
        if (_voxelPresentation != null && _cameraController != null)
        {
            var capAnchor = _cameraController.Mode == CameraMode.CommanderOrbit
                ? _cameraController.CommanderTarget
                : _cameraController.HeroPosition;
            _voxelPresentation.UpdateSliceCap(_currentSliceY, capAnchor);
        }
        GD.Print($"[Chimera.Slice] Active Z-Slice adjusted to Y = {_currentSliceY:F1}m (delta: {delta:F1}).");
    }
}
