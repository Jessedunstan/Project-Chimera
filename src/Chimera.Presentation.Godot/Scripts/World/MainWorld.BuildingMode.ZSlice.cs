using System;
using Godot;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Unified [V] Commander Z-slice stepping and domain camera focus helpers split out of MainWorld.BuildingMode.cs.
/// </summary>
public partial class MainWorld
{
    private void ApplyUnifiedZSliceRenderState(Vector3 capFocusTarget)
    {
        _voxelPresentation?.SetSliceY(_currentSliceY);
        _miningOverlay?.SetSliceY(_currentSliceY);
        _voxelPresentation?.UpdateSliceCap(_currentSliceY, capFocusTarget);
    }

    private void StepUnifiedZSlice(float delta, bool uncap = false)
    {
        if (_cameraController?.Mode != CameraMode.CommanderOrbit)
        {
            return;
        }

        if (uncap)
        {
            _currentSliceY = VoxelSliceCapRenderer.SliceDisabledSentinel;
        }
        else if (delta < 0.0f && _currentSliceY >= VoxelSliceCapRenderer.SliceDisabledSentinel)
        {
            _currentSliceY = Mathf.Clamp(MathF.Floor(_cameraController.CommanderTarget.Y) + 2.0f, -96.0f, 256.0f);
        }
        else if (_currentSliceY >= VoxelSliceCapRenderer.SliceDisabledSentinel)
        {
            _currentSliceY = VoxelSliceCapRenderer.SliceDisabledSentinel;
        }
        else
        {
            float next = MathF.Floor(_currentSliceY) + delta;
            _currentSliceY = next > 256.0f
                ? VoxelSliceCapRenderer.SliceDisabledSentinel
                : Mathf.Max(next, -96.0f);
        }

        ApplyUnifiedZSliceRenderState(_cameraController.CommanderTarget);
        _lastMiningFeedback = _currentSliceY >= VoxelSliceCapRenderer.SliceDisabledSentinel
            ? "Z-Slice: Uncapped"
            : $"Z-Slice: Y = {_currentSliceY:F0}m";
    }

    private void FocusActiveCommanderDomain()
    {
        if (_cameraController == null) return;
        if (_activeCommanderDomain == CommanderDomain.DwarvenFortress)
            _cameraController.SetCommanderOrbitView(_shelterCenterPos, 28.0f);
        else if (_activeCommanderDomain == CommanderDomain.ElvenTreehouse && _elvenSettlement != null)
        {
            _cameraController.SetCommanderOrbitView(_elvenHeartTalanPos, 32.0f);
            _currentSliceY = MathF.Floor(_elvenHeartTalanPos.Y) + 3.0f;
            ApplyUnifiedZSliceRenderState(_elvenHeartTalanPos);
        }
        else if (_activeCommanderDomain == CommanderDomain.CrimsonSkyIsland)
        {
            if (_skyIslandReplica == null) SpawnSkyIslandNearHero(out _);
            if (_skyIslandReplica == null) return;
            SVector3 p = SkyIslandBoardPointWorld();
            var target = new Vector3(p.X, p.Y, p.Z);
            _cameraController.SetCommanderOrbitView(target, 30.0f);
            _currentSliceY = MathF.Floor(p.Y) + 4.0f;
            ApplyUnifiedZSliceRenderState(target);
        }
    }
}
