using System;
using Chimera.Core.HollowEarthRadial;
using Chimera.Presentation.Godot.Camera;
using Godot;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    // ------------------------------------------------------------------
    // Automated Proof Capture: --capture-radial-hollow-earth-proof
    // Captures floor (-Y), wall (+X), and ceiling (+Y) in TESTS/proofs/51_radial_hollow_earth/
    // ------------------------------------------------------------------

    private void ProcessRadialHollowEarthProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _radialProofStep >= done) return;

        ulong now = Time.GetTicksMsec();
        if (_radialProofWaitStartMs == 0) _radialProofWaitStartMs = now;
        if (now - _radialProofWaitStartMs > 60_000UL)
        {
            GD.PrintErr($"[RadialHollowEarthProof] Timed out at step {_radialProofStep}.");
            _radialProofStep = done;
            SafeQuitAutomatedCapture("[RadialHollowEarthProof] Timed out. Quitting.");
            return;
        }

        switch (_radialProofStep)
        {
            case -1:
                if (_commandChat != null) _commandChat.Visible = false;
                if (_alertBanner != null) { _alertBanner.Visible = false; _alertBannerTimer = 0f; }
                if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
                if (_cameraController.Mode != CameraMode.HeroFirstPerson)
                {
                    _cameraController.Mode = CameraMode.HeroFirstPerson;
                }
                if (_heroArm != null) _heroArm.Visible = true;
                _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: _autoCaptureRadialBiomeProof ? 0.30f : 0.92f);
                if (_cameraController.Camera != null) _cameraController.Camera.Fov = 92.0f;
                _radialProofSettleFrames = 0;
                if (_autoCaptureRadialBiomeProof)
                {
                    SVector3 mesaDir = FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.SunlitMesa);
                    lock (_radialInputLock)
                    {
                        _radialPendingHemisphereSpawn = mesaDir;
                    }
                    _radialProofStep = 10;
                }
                else
                {
                    _radialProofStep = 0;
                }
                break;

            case 0: // Stage 0: Floor (-Y)
                if (++_radialProofSettleFrames < 20) return;
                VerifyAndCaptureRadialStage(
                    stageName: "floor",
                    expectedUp: GVector3.Up,
                    fileName: "radial_hollow_earth_floor.png");
                lock (_radialInputLock)
                {
                    _radialPendingHemisphereSpawn = SVector3.UnitX;
                }
                _radialProofSettleFrames = 0;
                _radialProofStep = 1;
                break;

            case 1: // Stage 1: Wall (+X)
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.92f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 92.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                VerifyAndCaptureRadialStage(
                    stageName: "wall",
                    expectedUp: GVector3.Left,
                    fileName: "radial_hollow_earth_wall.png");
                lock (_radialInputLock)
                {
                    _radialPendingHemisphereSpawn = SVector3.UnitY;
                }
                _radialProofSettleFrames = 0;
                _radialProofStep = 2;
                break;

            case 2: // Stage 2: Ceiling (+Y)
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.92f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 92.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                VerifyAndCaptureRadialStage(
                    stageName: "ceiling",
                    expectedUp: GVector3.Down,
                    fileName: "radial_hollow_earth_ceiling.png");
                GD.Print($"[RadialHollowEarthProof] SUMMARY: passed={_radialProofPassed}, failed={_radialProofFailed}");
                _radialProofStep = done;
                SafeQuitAutomatedCapture("[RadialHollowEarthProof] Automated floor/wall/ceiling capture complete. Quitting.");
                break;

            case 10: // Biome Stage 0: SunlitMesa
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.30f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 90.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                VerifyAndCaptureRadialStage(
                    stageName: "biome_mesa",
                    expectedUp: _cameraController.RadialUp,
                    fileName: "radial_biome_mesa.png",
                    pitchRad: 0.30f);
                lock (_radialInputLock)
                {
                    _radialPendingHemisphereSpawn = FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.VolcanicBasalt);
                }
                _radialProofSettleFrames = 0;
                _radialProofStep = 11;
                break;

            case 11: // Biome Stage 1: VolcanicBasalt
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.30f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 90.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                VerifyAndCaptureRadialStage(
                    stageName: "biome_volcanic",
                    expectedUp: _cameraController.RadialUp,
                    fileName: "radial_biome_volcanic.png",
                    pitchRad: 0.30f);
                lock (_radialInputLock)
                {
                    _radialPendingHemisphereSpawn = FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.AmethystCrystalGrove);
                }
                _radialProofSettleFrames = 0;
                _radialProofStep = 12;
                break;

            case 12: // Biome Stage 2: AmethystCrystalGrove
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.30f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 90.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                VerifyAndCaptureRadialStage(
                    stageName: "biome_amethyst",
                    expectedUp: _cameraController.RadialUp,
                    fileName: "radial_biome_amethyst.png",
                    pitchRad: 0.30f);
                GD.Print($"[RadialHollowEarthProof] SUMMARY: passed={_radialProofPassed}, failed={_radialProofFailed}");
                _radialProofStep = done;
                SafeQuitAutomatedCapture("[RadialHollowEarthProof] Automated biome landmark capture complete. Quitting.");
                break;
        }
    }

    private static SVector3 FindSunlitBiomeDirection(in HollowSphereConfig config, HollowBiomeKind targetBiome)
    {
        const int samples = 2048;
        const float goldenAngle = 2.39996323f;
        float waterTableR = config.InnerRadius + 0.25f;
        SVector3 fallback = -SVector3.UnitY;
        bool hasFallback = false;

        for (int i = 0; i < samples; i++)
        {
            float t = (i + 0.5f) / samples;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
            float phi = i * goldenAngle;
            SVector3 dir = SVector3.Normalize(new SVector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));
            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in config, dir, out _, out _, out _);
            if (biome != targetBiome) continue;

            float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            if (localR <= waterTableR)
            {
                return dir;
            }
            if (!hasFallback)
            {
                fallback = dir;
                hasFallback = true;
            }
        }

        return fallback;
    }

    private void VerifyAndCaptureRadialStage(string stageName, GVector3 expectedUp, string fileName, float pitchRad = 0.92f)
    {
        if (_cameraController == null || _cameraController.Camera == null) return;

        // Frame foreground terrain, oriented viewmodel, and central Dragon Sun cleanly
        _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: pitchRad);
        _cameraController.Camera.Fov = 92.0f;

        RadialHollowSnapshotState snap;
        bool inwardClear2Blocks = true;
        lock (_radialHollowLock)
        {
            snap = _radialHollowSnapshot;
            if (_radialHollowLoop != null)
            {
                SVector3 feet = snap.PlayerBody.Position;
                SVector3 up = snap.PlayerBody.Up;
                for (int k = 1; k <= 4; k++)
                {
                    SVector3 probe = feet + (up * (k * 0.5f));
                    int wx = (int)MathF.Floor(probe.X);
                    int wy = (int)MathF.Floor(probe.Y);
                    int wz = (int)MathF.Floor(probe.Z);
                    if (_radialHollowLoop.World.GetVoxel(wx, wy, wz).IsSolid)
                    {
                        inwardClear2Blocks = false;
                    }
                }
            }
        }

        GVector3 camUp = _cameraController.RadialUp;
        float upAlignment = camUp.Dot(expectedUp.Normalized());
        float basisDet = _cameraController.Camera.GlobalBasis.Determinant();
        bool viewmodelAligned = _heroArm != null && _heroArm.Visible &&
            _heroArm.GlobalBasis.Determinant() > 0.5f;
        bool multiMeshesRightHanded =
            CheckMultiMeshRightHanded(_radialTreeTrunkMultiMesh) &&
            CheckMultiMeshRightHanded(_radialTreeCanopyMultiMesh) &&
            CheckMultiMeshRightHanded(_radialMushroomCapMultiMesh) &&
            CheckMultiMeshRightHanded(_radialFernMultiMesh) &&
            CheckMultiMeshRightHanded(_radialHangingVineMultiMesh) &&
            CheckMultiMeshRightHanded(_radialPineCanopyMultiMesh) &&
            CheckMultiMeshRightHanded(_radialRedwoodCrownMultiMesh) &&
            CheckMultiMeshRightHanded(_radialCactusMultiMesh) &&
            CheckMultiMeshRightHanded(_radialBasaltVentMultiMesh) &&
            CheckMultiMeshRightHanded(_radialCrystalSpireMultiMesh) &&
            CheckMultiMeshRightHanded(_radialPlungePoolMultiMesh) &&
            CheckMultiMeshRightHanded(_radialWaterfallSourceRockMultiMesh) &&
            CheckMultiMeshRightHanded(_radialFloatingMonolithRockMultiMesh) &&
            CheckMultiMeshRightHanded(_radialFloatingMonolithMossMultiMesh) &&
            CheckMultiMeshRightHanded(_radialCloudStrataMultiMesh) &&
            CheckMultiMeshRightHanded(_radialFluidMultiMesh) &&
            CheckMultiMeshRightHanded(_radialSkyMantaMultiMesh) &&
            CheckMultiMeshRightHanded(_radialPlanetoidWfMultiMesh) &&
            CheckMultiMeshRightHanded(_radialManaBreachJetMultiMesh) &&
            CheckMultiMeshRightHanded(_radialSluiceGateMultiMesh) &&
            CheckMultiMeshRightHanded(_radialHydroPlateMultiMesh) &&
            CheckMultiMeshRightHanded(_radialBossCrystalMultiMesh);

        bool pass = snap.PlayerBody.IsGrounded &&
                    inwardClear2Blocks &&
                    upAlignment > 0.90f &&
                    basisDet > 0.90f &&
                    viewmodelAligned &&
                    multiMeshesRightHanded;

        if (pass) _radialProofPassed++; else _radialProofFailed++;

        GD.Print($"[RadialHollowEarthProof] {(pass ? "PASS" : "FAIL")} {stageName}: " +
                 $"pos=({snap.PlayerBody.Position.X:F2},{snap.PlayerBody.Position.Y:F2},{snap.PlayerBody.Position.Z:F2}), " +
                 $"up=({camUp.X:F2},{camUp.Y:F2},{camUp.Z:F2}), upAlign={upAlignment:F3}, grounded={snap.PlayerBody.IsGrounded}, " +
                 $"inward2mClear={inwardClear2Blocks}, camDet={basisDet:F3}, viewmodelOk={viewmodelAligned}, mmDetOk={multiMeshesRightHanded}, sunDot={snap.PlayerSun.SunDot:F2}");

        SaveRadialHollowEarthProofScreenshot(fileName);
    }

    private static bool CheckMultiMeshRightHanded(MultiMesh? mm)
    {
        if (mm == null) return true;
        int vis = Math.Min(mm.VisibleInstanceCount, mm.InstanceCount);
        for (int i = 0; i < vis; i++)
        {
            if (mm.GetInstanceTransform(i).Basis.Determinant() <= 0.0f)
            {
                return false;
            }
        }
        return true;
    }

    private void SaveRadialHollowEarthProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("51_radial_hollow_earth");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            if (img.SavePng(targetFile) == Error.Ok)
            {
                GD.Print($"[RadialHollowEarthProof] Saved screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[RadialHollowEarthProof] Screenshot error: {ex.Message}");
        }
    }
}
