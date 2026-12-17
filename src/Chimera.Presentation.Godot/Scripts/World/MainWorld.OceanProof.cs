using System;
using Godot;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Automated proof capture (--capture-ocean-proof) for storm ocean waves, Wooden Boat,
/// Dwarven Bathyscaphe, Beer-Lambert abyssal optics, and live marine creatures.
/// </summary>
public partial class MainWorld
{
    private bool _autoCaptureOceanProof;
    private int _oceanProofStep;
    private int _oceanProofFrames;
    private readonly FlyingPhotographerEngine _flyingPhotographer = new();

    private void ProcessOceanProofCapture()
    {
        const int done = 99;
        if (_oceanProofStep == done) return;

        switch (_oceanProofStep)
        {
            case 0:
                if (_loadedChunkCount == 0 && _oceanProofFrames < 900)
                {
                    _oceanProofFrames++;
                    return;
                }
                if (++_oceanProofFrames < 30) return;

                // Step 1: Launch Wooden Boat on storm swells
                TryHandleOceanCommand("/ocean", new[] { "/ocean", "storm" });
                TryHandleOceanCommand("/ocean", new[] { "/ocean", "boat" });
                _oceanProofFrames = 0;
                _oceanProofStep = 1;
                break;

            case 1:
                if (++_oceanProofFrames < 40) return;
                SaveOceanProofScreenshot("1_ocean_storm_boat.png");

                // Step 2: Launch Dwarven Bathyscaphe in open water column with marine pods, vents, boids & bio-scan
                TryHandleOceanCommand("/ocean", new[] { "/ocean", "sub" });
                TryHandleOceanCommand("/ocean", new[] { "/ocean", "ballast", "10" });
                var subPos = _oceanVesselEngine.State.Position;
                var podCenter = new SVector3(subPos.X, _config.WaterSeaLevelY, subPos.Z - 14f);
                _marineEcology.SpawnDefaultMarineEcosystem(podCenter, _config.WaterSeaLevelY, _config.Seed);
                _hydrothermalVents.SpawnDefaultVents(podCenter, _config.WaterSeaLevelY, _config.Seed);
                _boidSchool.SpawnSchool(podCenter, _config.WaterSeaLevelY, _config.Seed, 128);
                TryHandleOceanCommand("/scan", new[] { "/scan" });
                _oceanProofFrames = 0;
                _oceanProofStep = 2;
                break;

            case 2:
                if (++_oceanProofFrames < 45) return;
                SaveOceanProofScreenshot("2_abyss_bathyscaphe_dive.png");

                // Step 3: Collision-free FlyingPhotographerEngine 3rd-person 3/4 hero close-up of Bathyscaphe
                var target = _oceanVesselEngine.State.Position;
                _flyingPhotographer.ResetAt(target + new SVector3(4.5f, 2.2f, 4.5f));
                for (int i = 0; i < 20; i++)
                {
                    _flyingPhotographer.StepMicroTick(target, 5.2f, 1.8f, p =>
                        _voxelWorld != null && _voxelWorld.GetVoxel((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z)).IsSolid);
                }
                if (_cameraController?.Camera != null)
                {
                    var camPos = _flyingPhotographer.Position;
                    _cameraController.Camera.GlobalPosition = new Vector3(camPos.X, camPos.Y, camPos.Z);
                    _cameraController.Camera.LookAt(new Vector3(target.X, target.Y, target.Z), Vector3.Up);
                }
                _oceanProofFrames = 0;
                _oceanProofStep = 3;
                break;

            case 3:
                if (++_oceanProofFrames < 10) return;
                SaveOceanProofScreenshot("3_bathyscaphe_3rd_person_closeup.png");
                _oceanProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated Ocean & Abyssal Vessels proof capture complete. Quitting.");
                break;
        }
    }

    private void SaveOceanProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("ocean_abyss_vessels");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            if (img.SavePng(targetFile) == Error.Ok)
            {
                GD.Print($"[MainWorld] Saved Ocean proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Ocean proof screenshot error: {ex.Message}");
        }
    }
}
