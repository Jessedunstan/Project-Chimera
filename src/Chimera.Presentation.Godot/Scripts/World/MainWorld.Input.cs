using Godot;
using Chimera.Core.Macro.Items;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Player input: _UnhandledInput (keys, mouse, hotbar, interactions) and the Z-slice controls.
/// </summary>
public partial class MainWorld
{
    public override void _UnhandledInput(InputEvent @event)
    {
        if (TryHandleModalAndPauseInput(@event))
        {
            return;
        }

        HandleSimBotObserverExitOnMovementInput(@event);

        if (TryHandleGlobalShortcutInput(@event))
        {
            return;
        }

        if (TryHandleFateInput(@event)) // [H] healing touch, [G] host; a body that cannot act takes no tool input
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (TryHandleHotbarKeyInput(@event))
        {
            return;
        }

        if (TryHandleGrappleInput(@event))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (TryHandleCommanderDragMotionInput(@event))
        {
            return;
        }

        if (TryHandlePossessionInput(@event))
        {
            return;
        }

        // 1. Interactive Voxel Mining & Placing in 3D / Commander Multi-Block Drag Designations
        if (@event is InputEventMouseButton mb)
        {
            if (_cameraController?.Camera != null)
            {
                var cam = _cameraController!.Camera;
                if (TryHandleCommanderMouseButtonInput(mb, cam))
                {
                    return;
                }

                if (TryHandleHeroReleaseAndWheelInput(mb))
                {
                    return;
                }

                if (TryHandleRadialHollowEarthMouseInput(mb, cam))
                {
                    GetViewport().SetInputAsHandled();
                    return;
                }

                var camPos = cam.GlobalPosition;
                var camFwd = -cam.GlobalTransform.Basis.Z;

                SVector3 origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
                SVector3 dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);
                float maxDist = 10.0f;

                // Left Click -> Mine Voxel via Universal Kinetic Striker (or Dispatch Architect Designation in Commander Mode)
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (TryHandleLeftClickInput(origin, dir, maxDist))
                    {
                        return;
                    }
                }
                // Right Click -> Talk to Colonist Pawn, or Place Voxel / Plant Subterranean Seed
                else if (mb.ButtonIndex == MouseButton.Right)
                {
                    _cameraController.TriggerHeroActionSwing();
                    _heroArm?.TriggerSwing(0.18f);

                    if (TryHandleArcaneSpellCastInput(origin, dir))
                    {
                        return;
                    }

                    if (TryHandleSkyIslandClick(origin, dir, maxDist))
                    {
                        return;
                    }

                    if (TryHandleCrabDeckClick(origin, dir, maxDist))
                    {
                        return;
                    }

                    // Social Interaction, Medical Treatment & Tribal Barter Priority: If targeting an entity within 4m
                    bool isTroglodyte = _targetedEntityId >= 301 && _targetedEntityId <= 303;
                    string heldKey = _tactileHotbarHud != null ? _tactileHotbarHud.ActiveItem.Key : "";
                    var heldArchetype = GetActiveHeldSimItemArchetype();

                    if (TryHandleEntityAndItemTargetInput(isTroglodyte, heldArchetype, origin, dir, maxDist, camPos, camFwd))
                    {
                        return;
                    }

                    bool hitFluids = heldArchetype == SimItemArchetypeId.IronBandedWaterBucket ||
                                     heldArchetype == SimItemArchetypeId.VolcanicMagmaCrucible ||
                                     heldArchetype == SimItemArchetypeId.RunicSpringBucket;
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var hit, hitFluids: hitFluids))
                    {
                        if (TryHandleRuneTableInput(hit))
                        {
                            return;
                        }

                        if (TryHandleStationInteractionInput(hit))
                        {
                            return;
                        }

                        if (TryHandlePlacementBlockedInput(hit))
                        {
                            return;
                        }

                        var (placeX, placeY, placeZ) = hit.PlacementVoxel;

                        if (TryHandleArchitectOrMaterialPlacementInput(placeX, placeY, placeZ))
                        {
                            return;
                        }

                        if (TryHandleWaterBucketInput(hit, placeX, placeY, placeZ, heldArchetype))
                        {
                            return;
                        }

                        if (TryHandleMagmaCrucibleInput(hit, placeX, placeY, placeZ, heldArchetype))
                        {
                            return;
                        }

                        if (TryHandleCropOrBlockPlacementInput(placeX, placeY, placeZ, heldArchetype, heldKey))
                        {
                            return;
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
