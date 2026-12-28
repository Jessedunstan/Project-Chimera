using Godot;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for hero input, minecart riding, fluid and cave-in events, and the cutaway slice.
/// </summary>
public partial class MainWorld
{
    /// <summary>Sends the hero input intent to the simulation worker.</summary>
    private void ProcessHeroInputIntent()
    {
        // 1. Capture Player Input Intent from CameraController and stream to Sim Worker
        if (_cameraController != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            lock (_heroInputLock)
            {
                _heroInput = intent;
            }
        }
    }

    /// <summary>Locks the hero to the minecart and applies the cart push controls.</summary>
    private void ProcessMinecartRiding(double delta)
    {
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
    }

    /// <summary>Plays fluid splashes and shows the cave-in alert from the snapshot.</summary>
    private void ProcessHeroFluidAndCaveInEvents()
    {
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

            ProcessPressurizedHydrologyPresentation(snapshot);

            // Cave-In Telemetry & Alert Banner
            if (snapshot.CaveInEvents.Count > 0)
            {
                bool emitClasts = snapshot.MicroTickIndex != _lastFluidVfxCaveInTick;
                _lastFluidVfxCaveInTick = snapshot.MicroTickIndex;
                var heroClastPos = _cameraController?.HeroPosition ?? new Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z);
                float totalJoules = 0;
                for (int i = 0; i < snapshot.CaveInEvents.Count; i++)
                {
                    var ev = snapshot.CaveInEvents[i];
                    totalJoules += ev.KineticEnergyJoules;
                    if (emitClasts)
                    {
                        _fluidVfxSite?.EmitCaveInRockfall(in ev, heroClastPos);
                    }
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
    }

    /// <summary>Updates the roof cutaway focus and the Z-slice.</summary>
    private void UpdateCutawayAndSlice()
    {
        // 3. Update Bayer-Dithered Ray Roof Cutaway Uniforms & Z-Slice Isolation
        if (_voxelPresentation != null && _cameraController != null)
        {
            _focusAlpha = 0.0f;
            var focusPos = _cameraController.HeroPosition;
            var camPos = _cameraController.Camera?.GlobalPosition ?? focusPos;
            _voxelPresentation.SetCutawayFocus(focusPos, _focusAlpha, radius: 12.0f, height: 10.0f, camPos);

            if (_cameraController.Mode != CameraMode.CommanderOrbit)
            {
                _currentSliceY = VoxelSliceCapRenderer.SliceDisabledSentinel;
            }

            _voxelPresentation.SetSliceY(_currentSliceY);
            _miningOverlay?.SetSliceY(_currentSliceY);

            var capAnchor = _cameraController.Mode == CameraMode.CommanderOrbit
                ? _cameraController.CommanderTarget
                : _cameraController.HeroPosition;
            float effectiveSliceY = _currentSliceY < VoxelSliceCapRenderer.SliceDisabledSentinel
                ? _currentSliceY
                : VoxelSliceCapRenderer.SliceDisabledSentinel;
            _voxelPresentation.UpdateSliceCap(effectiveSliceY, capAnchor);
        }
    }
}
