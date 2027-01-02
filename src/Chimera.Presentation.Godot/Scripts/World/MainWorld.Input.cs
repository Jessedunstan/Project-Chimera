using System;
using Godot;
using Chimera.Core.Macro.Items;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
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

        if (TryHandleHeroSuperJumpInput(@event))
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

        if (TryHandleDirectionalMeleeInput(@event))
        {
            GetViewport().SetInputAsHandled();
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

                bool hollowArcaneRightClick = IsRadialHollowEarthActive &&
                    mb.ButtonIndex == MouseButton.Right &&
                    (_arcaneHotbarController?.IsArcaneModeActive == true);
                if (!hollowArcaneRightClick && TryHandleRadialHollowEarthMouseInput(mb, cam))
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

                    if (IsRadialHollowEarthActive)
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
        if (_cameraController?.Mode != CameraMode.CommanderOrbit)
        {
            return false;
        }

        // 1. Mouse Wheel Z-Slicing with Ctrl (Commander Orbit only)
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

        // 2. Keyboard Z-Slicing (PageUp/PageDown, Q/E in Commander Orbit only)
        if (@event is InputEventKey navKey && navKey.Pressed && !navKey.Echo)
        {
            if (navKey.Keycode == Key.Pageup || navKey.Keycode == Key.E)
            {
                StepZSlice(1.0f);
                GetViewport().SetInputAsHandled();
                return true;
            }
            else if (navKey.Keycode == Key.Pagedown || navKey.Keycode == Key.Q)
            {
                StepZSlice(-1.0f);
                GetViewport().SetInputAsHandled();
                return true;
            }
        }

        return false;
    }

    private void StepZSlice(float delta)
    {
        if (_cameraController?.Mode != CameraMode.CommanderOrbit)
        {
            return;
        }

        if (delta < 0.0f) // Slicing downwards into terrain
        {
            if (_currentSliceY >= VoxelSliceCapRenderer.SliceDisabledSentinel)
            {
                // Anchor to 2 blocks above commander target (integer snapped)
                float targetY = _cameraController.CommanderTarget.Y;
                _currentSliceY = Mathf.Clamp(MathF.Floor(targetY) + 2.0f, -96.0f, 256.0f);
            }
            else
            {
                _currentSliceY = Mathf.Clamp(MathF.Floor(_currentSliceY) - 1.0f, -96.0f, 256.0f);
            }
            _lastMiningFeedback = $"Z-Slice (Down): Y = {_currentSliceY:F0}m [Dwarf Fortress Stratigraphy Cut]";
        }
        else // Slicing upwards
        {
            if (_currentSliceY >= VoxelSliceCapRenderer.SliceDisabledSentinel)
            {
                _currentSliceY = VoxelSliceCapRenderer.SliceDisabledSentinel;
                _lastMiningFeedback = "Z-Slice: Full Elevation Uncapped";
            }
            else
            {
                float nextSliceY = MathF.Floor(_currentSliceY) + 1.0f;
                if (nextSliceY > 256.0f)
                {
                    _currentSliceY = VoxelSliceCapRenderer.SliceDisabledSentinel;
                    _lastMiningFeedback = "Z-Slice: Full Elevation Uncapped";
                }
                else
                {
                    _currentSliceY = Mathf.Max(nextSliceY, -96.0f);
                    _lastMiningFeedback = $"Z-Slice (Up): Y = {_currentSliceY:F0}m [Dwarf Fortress Stratigraphy Cut]";
                }
            }
        }

        _voxelPresentation?.SetSliceY(_currentSliceY);
        _miningOverlay?.SetSliceY(_currentSliceY);
        _voxelPresentation?.UpdateSliceCap(_currentSliceY, _cameraController.CommanderTarget);
        GD.Print($"[Chimera.Slice] Active Z-Slice adjusted to Y = {(_currentSliceY >= VoxelSliceCapRenderer.SliceDisabledSentinel ? "Uncapped" : $"{_currentSliceY:F1}m")} (delta: {delta:F1}).");
    }

    // --- 1-Minute Charged Super-Jump Self-Spell (Aether-Vault) Input Hooks ---

    private bool _overworldSuperJumpPolledInPhysics;
    private bool _overworldSuperJumpFallbackCharging;
    private ulong _overworldSuperJumpChargeStartMsec;

    public bool IsHeroSuperJumpBuffActive => GetHeroSuperJumpState().IsActive;

    public float HeroSuperJumpBuffRemainingSeconds => GetHeroSuperJumpState().RemainingSeconds;

    public bool IsHeroSuperJumpCharging => GetHeroSuperJumpState().IsCharging || _overworldSuperJumpFallbackCharging;

    public float HeroSuperJumpCharge01 => GetHeroSuperJumpState().ChargeRatio;

    public bool IsHeroSuperJumpFallDampingActive => GetHeroSuperJumpState().IsLandingCushionActive;

    /// <summary>
    /// Activates or refreshes the 1-minute Charged Super-Jump self-spell buff (<c>Aether-Vault</c>).
    /// </summary>
    public void ActivateHeroSuperJumpBuff(float durationSeconds = SuperJumpBuffEngine.DefaultDurationSeconds)
    {
        ActivateHeroAetherVault(durationSeconds);
    }

    /// <summary>
    /// Overworld 60Hz integration hook for <c>MainWorld.HeroPhysics.cs</c>:
    /// delegates directly to <see cref="StepHeroSuperJump"/> (<c>MainWorld.Spells.cs</c>) to
    /// suppress normal jump while charging, launch skyward along +Y on release, and damp falls.
    /// </summary>
    public KinematicInput FilterOverworldHeroSuperJumpStep(
        in KinematicInput intent,
        ref KinematicBodyState body,
        float dtSeconds)
    {
        _overworldSuperJumpPolledInPhysics = true;
        _overworldSuperJumpFallbackCharging = false;

        SuperJumpStepResult res = StepHeroSuperJump(
            dtSeconds,
            intent.Jump && !_heroSubmersion.IsSubmerged,
            body.IsGrounded,
            body.Position,
            ref body.Velocity,
            intent.Gravity,
            intent.JumpVelocity,
            useRadialGravity: false);

        if (res.ShouldLaunch)
        {
            body.Flags &= ~KinematicCollisionFlags.Grounded;
        }

        if (!res.SuppressNormalJump)
        {
            return intent;
        }

        return new KinematicInput(
            moveDirection: intent.MoveDirection,
            jump: false,
            dive: intent.Dive,
            moveSpeed: intent.MoveSpeed,
            jumpVelocity: intent.JumpVelocity,
            gravity: intent.Gravity,
            terminalVelocity: intent.TerminalVelocity);
    }

    /// <summary>
    /// Fallback Overworld _UnhandledInput Space press/release hook when <see cref="FilterOverworldHeroSuperJumpStep"/>
    /// is not yet driven by _PhysicsProcess.
    /// </summary>
    private bool TryHandleHeroSuperJumpInput(InputEvent @event)
    {
        if (IsRadialHollowEarthActive || _overworldSuperJumpPolledInPhysics)
        {
            return false;
        }

        if (@event is not InputEventKey key || key.Keycode != Key.Space)
        {
            return false;
        }

        if (_cameraController == null ||
            _cameraController.Mode != CameraMode.HeroFirstPerson ||
            _cameraController.IsUiModalOpen ||
            _isPaused)
        {
            return false;
        }

        float baseJumpSpeed = _cameraController.HeroJumpVelocity;

        if (key.Pressed && !key.Echo)
        {
            var sj = GetHeroSuperJumpState();
            if (sj.IsActive &&
                !_overworldSuperJumpFallbackCharging &&
                _heroKinematicBody.IsGrounded &&
                !_heroSubmersion.IsSubmerged)
            {
                _overworldSuperJumpFallbackCharging = true;
                _overworldSuperJumpChargeStartMsec = Time.GetTicksMsec();
                lock (_heroInputLock)
                {
                    StepHeroSuperJump(
                        1.0f / 60.0f,
                        jumpHeld: true,
                        isGrounded: true,
                        _heroKinematicBody.Position,
                        ref _heroKinematicBody.Velocity,
                        CameraController.DefaultGravity,
                        baseJumpSpeed,
                        useRadialGravity: false);
                }
            }
            return false;
        }

        if (!key.Pressed && _overworldSuperJumpFallbackCharging)
        {
            _overworldSuperJumpFallbackCharging = false;
            float elapsedSec = Math.Clamp(
                (Time.GetTicksMsec() - _overworldSuperJumpChargeStartMsec) / 1000.0f,
                1.0f / 60.0f,
                SuperJumpBuffEngine.DefaultChargeDurationSeconds);

            lock (_heroInputLock)
            {
                float remaining = elapsedSec;
                while (remaining > 1e-4f)
                {
                    float stepDt = MathF.Min(0.1f, remaining);
                    StepHeroSuperJump(
                        stepDt,
                        jumpHeld: true,
                        isGrounded: _heroKinematicBody.IsGrounded,
                        _heroKinematicBody.Position,
                        ref _heroKinematicBody.Velocity,
                        CameraController.DefaultGravity,
                        baseJumpSpeed,
                        useRadialGravity: false);
                    remaining -= stepDt;
                }

                SuperJumpStepResult releaseRes = StepHeroSuperJump(
                    1.0f / 60.0f,
                    jumpHeld: false,
                    isGrounded: _heroKinematicBody.IsGrounded,
                    _heroKinematicBody.Position,
                    ref _heroKinematicBody.Velocity,
                    CameraController.DefaultGravity,
                    baseJumpSpeed,
                    useRadialGravity: false);

                if (releaseRes.ShouldLaunch)
                {
                    _heroKinematicBody.Flags &= ~KinematicCollisionFlags.Grounded;
                }
            }
        }

        return false;
    }
}
