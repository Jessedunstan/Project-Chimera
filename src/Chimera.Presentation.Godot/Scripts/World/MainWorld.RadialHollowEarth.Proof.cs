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

    private SVector3 _radialProofTargetDir = -SVector3.UnitY;
    private SVector3 _radialProofPrevPos;
    private bool _hasRadialProofPrevPos;
    private ulong _radialProofStageWaitStartMs;
    private int _radialProofUiClearWaitFrames;

    private void ProcessRadialHollowEarthProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _radialProofStep >= done) return;

        if (_autoCaptureRadialBiomeProof)
        {
            HideRadialBossNodesForBiomeProof();
        }

        if (IsRadialProofPauseOrModalVisible())
        {
            ForceUnpauseAndHideModalsForRadialProof();
            _radialProofUiClearWaitFrames = 2;
        }

        ulong now = Time.GetTicksMsec();
        if (_radialProofWaitStartMs == 0) _radialProofWaitStartMs = now;
        if (now - _radialProofWaitStartMs > 60_000UL)
        {
            GD.PrintErr($"[RadialHollowEarthProof] Timed out at step {_radialProofStep}.");
            _radialProofFailed++;
            _radialProofStep = done;
            SafeQuitAutomatedCapture("[RadialHollowEarthProof] Timed out. Quitting.");
            return;
        }

        switch (_radialProofStep)
        {
            case -1:
                ForceUnpauseAndHideModalsForRadialProof();
                if (_cameraController.Mode != CameraMode.HeroFirstPerson)
                {
                    _cameraController.Mode = CameraMode.HeroFirstPerson;
                }
                if (_heroArm != null) _heroArm.Visible = true;
                _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: _autoCaptureRadialBiomeProof ? 0.30f : 0.92f);
                if (_cameraController.Camera != null) _cameraController.Camera.Fov = 92.0f;
                _radialProofSettleFrames = 0;
                _radialProofUiClearWaitFrames = 2;
                _hasRadialProofPrevPos = false;
                if (_autoCaptureRadialBiomeProof)
                {
                    SetRadialTerrainBiomeTint(new GVector3(0.58f, 0.18f, 0.06f), 0.38f, 0.0f);
                    SVector3 mesaDir = FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.SunlitMesa);
                    QueueRadialProofTeleport(mesaDir, nextStep: 10, now);
                }
                else
                {
                    SetRadialTerrainBiomeTint(new GVector3(0.14f, 0.38f, 0.16f), 0.45f, 0.0f);
                    _radialProofTargetDir = -SVector3.UnitY;
                    _radialProofStageWaitStartMs = now;
                    _radialProofStep = 0;
                }
                break;

            case 0: // Stage 0: Floor (-Y)
                if (++_radialProofSettleFrames < 20) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                VerifyAndCaptureRadialStage(
                    stageName: "floor",
                    expectedUp: GVector3.Up,
                    fileName: "radial_hollow_earth_floor.png");
                QueueRadialProofTeleport(SVector3.UnitX, nextStep: 1, now);
                break;

            case 1: // Stage 1: Wall (+X)
                if (!WaitUntilMovedToTargetHemisphere("wall", now, done)) return;
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.92f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 92.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                VerifyAndCaptureRadialStage(
                    stageName: "wall",
                    expectedUp: GVector3.Left,
                    fileName: "radial_hollow_earth_wall.png");
                QueueRadialProofTeleport(SVector3.UnitY, nextStep: 2, now);
                break;

            case 2: // Stage 2: Ceiling (+Y)
                if (!WaitUntilMovedToTargetHemisphere("ceiling", now, done)) return;
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.92f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 92.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                VerifyAndCaptureRadialStage(
                    stageName: "ceiling",
                    expectedUp: GVector3.Down,
                    fileName: "radial_hollow_earth_ceiling.png");
                GD.Print($"[RadialHollowEarthProof] SUMMARY: passed={_radialProofPassed}, failed={_radialProofFailed}");
                _radialProofStep = done;
                SafeQuitAutomatedCapture("[RadialHollowEarthProof] Automated floor/wall/ceiling capture complete. Quitting.");
                break;

            case 10: // Biome Stage 0: SunlitMesa
                SetRadialTerrainBiomeTint(new GVector3(0.58f, 0.18f, 0.06f), 0.38f, 0.0f);
                if (!WaitUntilMovedToTargetHemisphere("biome_mesa", now, done)) return;
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.30f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 90.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                VerifyAndCaptureRadialStage(
                    stageName: "biome_mesa",
                    expectedUp: new GVector3(-_radialProofTargetDir.X, -_radialProofTargetDir.Y, -_radialProofTargetDir.Z),
                    fileName: "radial_biome_mesa.png",
                    pitchRad: 0.30f);
                SetRadialTerrainBiomeTint(new GVector3(0.04f, 0.04f, 0.06f), 0.25f, 0.0f);
                QueueRadialProofTeleport(FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.VolcanicBasalt), nextStep: 11, now);
                break;

            case 11: // Biome Stage 1: VolcanicBasalt
                SetRadialTerrainBiomeTint(new GVector3(0.04f, 0.04f, 0.06f), 0.25f, 0.0f);
                if (!WaitUntilMovedToTargetHemisphere("biome_volcanic", now, done)) return;
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.30f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 90.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                VerifyAndCaptureRadialStage(
                    stageName: "biome_volcanic",
                    expectedUp: new GVector3(-_radialProofTargetDir.X, -_radialProofTargetDir.Y, -_radialProofTargetDir.Z),
                    fileName: "radial_biome_volcanic.png",
                    pitchRad: 0.30f);
                SetRadialTerrainBiomeTint(new GVector3(0.20f, 0.08f, 0.42f), 0.0f, 1.0f);
                QueueRadialProofTeleport(FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.AmethystCrystalGrove), nextStep: 12, now);
                break;

            case 12: // Biome Stage 2: AmethystCrystalGrove
                SetRadialTerrainBiomeTint(new GVector3(0.20f, 0.08f, 0.42f), 0.0f, 1.0f);
                if (!WaitUntilMovedToTargetHemisphere("biome_amethyst", now, done)) return;
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.30f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 90.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                VerifyAndCaptureRadialStage(
                    stageName: "biome_amethyst",
                    expectedUp: new GVector3(-_radialProofTargetDir.X, -_radialProofTargetDir.Y, -_radialProofTargetDir.Z),
                    fileName: "radial_biome_amethyst.png",
                    pitchRad: 0.30f);
                GD.Print($"[RadialHollowEarthProof] SUMMARY: passed={_radialProofPassed}, failed={_radialProofFailed}");
                _radialProofStep = done;
                SafeQuitAutomatedCapture("[RadialHollowEarthProof] Automated biome landmark capture complete. Quitting.");
                break;
        }
    }

    private void QueueRadialProofTeleport(SVector3 targetDir, int nextStep, ulong nowMs)
    {
        lock (_radialHollowLock)
        {
            _radialProofPrevPos = _radialHollowSnapshot.PlayerBody.Position;
            _hasRadialProofPrevPos = true;
        }
        _radialProofTargetDir = targetDir.LengthSquared() > 1e-6f ? SVector3.Normalize(targetDir) : -SVector3.UnitY;
        lock (_radialInputLock)
        {
            _radialPendingHemisphereSpawn = _radialProofTargetDir;
        }
        _radialProofSettleFrames = 0;
        _radialProofStageWaitStartMs = nowMs;
        _radialProofStep = nextStep;
    }

    private bool WaitUntilMovedToTargetHemisphere(string stageName, ulong nowMs, int doneStep)
    {
        RadialHollowSnapshotState snap;
        lock (_radialHollowLock)
        {
            snap = _radialHollowSnapshot;
        }

        SVector3 currentPos = snap.PlayerBody.Position;
        SVector3 offset = currentPos - _radialHollowConfig.SphereCenter;
        float dirDot = offset.LengthSquared() > 1e-6f
            ? SVector3.Dot(SVector3.Normalize(offset), _radialProofTargetDir)
            : -1.0f;

        bool movedFromPrev = true;
        if (_hasRadialProofPrevPos)
        {
            SVector3 prevOffset = _radialProofPrevPos - _radialHollowConfig.SphereCenter;
            bool sameDirectionAsPrev = prevOffset.LengthSquared() > 1e-6f &&
                SVector3.Dot(SVector3.Normalize(prevOffset), _radialProofTargetDir) > 0.98f;
            movedFromPrev = sameDirectionAsPrev || SVector3.DistanceSquared(currentPos, _radialProofPrevPos) > 25.0f;
        }

        if (dirDot > 0.96f && movedFromPrev)
        {
            return true;
        }

        if ((nowMs - _radialProofStageWaitStartMs) > 25_000UL)
        {
            _radialProofFailed++;
            GD.PrintErr(
                $"[RadialHollowEarthProof] FAIL-CLOSED {stageName}: PlayerBody did not reach target hemisphere/biome " +
                $"within timeout (pos=({currentPos.X:F2},{currentPos.Y:F2},{currentPos.Z:F2}), " +
                $"targetDir=({_radialProofTargetDir.X:F3},{_radialProofTargetDir.Y:F3},{_radialProofTargetDir.Z:F3}), dirDot={dirDot:F3}).");
            GD.Print($"[RadialHollowEarthProof] SUMMARY: passed={_radialProofPassed}, failed={_radialProofFailed}");
            _radialProofStep = doneStep;
            SafeQuitAutomatedCapture($"[RadialHollowEarthProof] Fail-closed on {stageName}. Quitting.");
        }
        return false;
    }

    private static SVector3 FindSunlitBiomeDirection(in HollowSphereConfig config, HollowBiomeKind targetBiome)
    {
        const int samples = 4096;
        const float goldenAngle = 2.39996323f;
        float waterTableR = config.InnerRadius + 0.25f;
        SVector3 fallback = -SVector3.UnitY;
        bool hasFallback = false;
        SVector3 dryFallback = -SVector3.UnitY;
        bool hasDryFallback = false;
        SVector3 nearFlatDryFallback = -SVector3.UnitY;
        bool hasNearFlatDryFallback = false;
        SVector3 interiorNearFlatDryFallback = -SVector3.UnitY;
        bool hasInteriorNearFlatDryFallback = false;
        float interiorStep = 45.0f / MathF.Max(1.0f, config.InnerRadius);

        for (int i = 0; i < samples; i++)
        {
            float t = (i + 0.5f) / samples;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
            float phi = i * goldenAngle;
            SVector3 dir = SVector3.Normalize(new SVector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));
            if (MathF.Abs(dir.Y) > 0.78f) continue;
            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in config, dir, out _, out _, out _);
            if (biome != targetBiome) continue;

            SVector3 refAxis = MathF.Abs(dir.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
            SVector3 tangentA = SVector3.Normalize(SVector3.Cross(refAxis, dir));
            SVector3 tangentB = SVector3.Normalize(SVector3.Cross(dir, tangentA));
            bool deepInterior =
                HollowSphereGenerator.EvaluateBiomeAt(in config, SVector3.Normalize(dir + (tangentA * interiorStep)), out _, out _, out _) == targetBiome &&
                HollowSphereGenerator.EvaluateBiomeAt(in config, SVector3.Normalize(dir - (tangentA * interiorStep)), out _, out _, out _) == targetBiome &&
                HollowSphereGenerator.EvaluateBiomeAt(in config, SVector3.Normalize(dir + (tangentB * interiorStep)), out _, out _, out _) == targetBiome &&
                HollowSphereGenerator.EvaluateBiomeAt(in config, SVector3.Normalize(dir - (tangentB * interiorStep)), out _, out _, out _) == targetBiome;

            float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            SVector3 pos = config.SphereCenter + (dir * localR);
            SVector3 up = -dir;
            SVector3 sdfNormal = HollowSphereGenerator.EvaluateSdfNormal(pos, in config);
            float slope = 1.0f - Math.Clamp(SVector3.Dot(sdfNormal, up), 0.0f, 1.0f);
            float headroomSdf = HollowSphereGenerator.EvaluateSdf(pos + (up * 2.5f), in config);

            if (deepInterior && localR <= waterTableR && slope < 0.14f && headroomSdf > 0.5f)
            {
                float r0 = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize((dir * localR) + (tangentA * 4.0f)));
                float r1 = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize((dir * localR) - (tangentA * 4.0f)));
                float r2 = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize((dir * localR) + (tangentB * 4.0f)));
                float r3 = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize((dir * localR) - (tangentB * 4.0f)));
                bool flatPlateau =
                    MathF.Abs(r0 - localR) <= 1.2f &&
                    MathF.Abs(r1 - localR) <= 1.2f &&
                    MathF.Abs(r2 - localR) <= 1.2f &&
                    MathF.Abs(r3 - localR) <= 1.2f;
                if (flatPlateau)
                {
                    return dir;
                }
            }
            if (deepInterior && localR <= waterTableR && slope < 0.22f && headroomSdf > 0.5f && !hasInteriorNearFlatDryFallback)
            {
                interiorNearFlatDryFallback = dir;
                hasInteriorNearFlatDryFallback = true;
            }
            if (localR <= waterTableR && slope < 0.22f && headroomSdf > 0.5f && !hasNearFlatDryFallback)
            {
                nearFlatDryFallback = dir;
                hasNearFlatDryFallback = true;
            }
            if (localR <= waterTableR && !hasDryFallback)
            {
                dryFallback = dir;
                hasDryFallback = true;
            }
            if (!hasFallback)
            {
                fallback = dir;
                hasFallback = true;
            }
        }

        if (!hasFallback)
        {
            // Full-sphere fallback in case a biome lies exclusively at high latitudes on a given seed.
            for (int i = 0; i < samples; i++)
            {
                float t = (i + 0.5f) / samples;
                float y = 1.0f - (2.0f * t);
                float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
                float phi = i * goldenAngle;
                SVector3 dir = SVector3.Normalize(new SVector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));
                if (HollowSphereGenerator.EvaluateBiomeAt(in config, dir, out _, out _, out _) == targetBiome)
                {
                    fallback = dir;
                    hasFallback = true;
                    break;
                }
            }
        }

        return hasInteriorNearFlatDryFallback
            ? interiorNearFlatDryFallback
            : (hasNearFlatDryFallback ? nearFlatDryFallback : (hasDryFallback ? dryFallback : fallback));
    }

    private void HideRadialBossNodesForBiomeProof()
    {
        if (_radialBossCoreInst != null && IsInstanceValid(_radialBossCoreInst)) _radialBossCoreInst.Visible = false;
        if (_radialBossCrystalInst != null && IsInstanceValid(_radialBossCrystalInst)) _radialBossCrystalInst.Visible = false;
        if (_radialBossShockwaveInst != null && IsInstanceValid(_radialBossShockwaveInst)) _radialBossShockwaveInst.Visible = false;
    }

    private void SetRadialTerrainBiomeTint(GVector3 tint, float strength, float amethystMist = 0.0f)
    {
        if (_radialTerrainMaterial == null || !IsInstanceValid(_radialTerrainMaterial)) return;
        _radialTerrainMaterial.SetShaderParameter("u_biome_tint", tint);
        _radialTerrainMaterial.SetShaderParameter("u_biome_tint_strength", strength);
        _radialTerrainMaterial.SetShaderParameter("u_amethyst_mist", amethystMist);
    }

    private bool IsRadialProofPauseOrModalVisible()
    {
        if (_isPaused) return true;
        if (_pauseMenu != null && IsInstanceValid(_pauseMenu) && (_pauseMenu.Visible || _pauseMenu.IsVisibleInTree())) return true;
        if (_commandChat != null && IsInstanceValid(_commandChat) && _commandChat.IsOpen) return true;
        if (_scenarioNavigator != null && IsInstanceValid(_scenarioNavigator) && _scenarioNavigator.IsOpen) return true;
        if (_creativeMenu != null && IsInstanceValid(_creativeMenu) && _creativeMenu.IsOpen) return true;
        if (_heroInventoryMenu != null && IsInstanceValid(_heroInventoryMenu) && _heroInventoryMenu.IsOpen) return true;
        if (_containerStorageMenu != null && IsInstanceValid(_containerStorageMenu) && _containerStorageMenu.IsOpen) return true;
        if (_multiplayerPortalModal != null && IsInstanceValid(_multiplayerPortalModal) && _multiplayerPortalModal.IsOpen) return true;
        if (_testSeedOverlay != null && IsInstanceValid(_testSeedOverlay) && _testSeedOverlay.IsModalOpen) return true;
        if (_architectMenu != null && IsInstanceValid(_architectMenu) && _architectMenu.IsChronicleOpen) return true;
        if (_histomapOverlay != null && IsInstanceValid(_histomapOverlay) && _histomapOverlay.IsOpen) return true;
        if (_cameraController != null && _cameraController.IsUiModalOpen) return true;
        return false;
    }

    private void ForceUnpauseAndHideModalsForRadialProof()
    {
        if (_isPaused)
        {
            TogglePause();
        }
        _isPaused = false;

        if (_pauseMenu != null && IsInstanceValid(_pauseMenu))
        {
            _pauseMenu.Visible = false;
        }
        if (_weatherParticles != null && IsInstanceValid(_weatherParticles))
        {
            _weatherParticles.SpeedScale = 1.0f;
        }
        if (_commandChat != null && IsInstanceValid(_commandChat))
        {
            if (_commandChat.IsOpen) _commandChat.CloseChat();
            _commandChat.Visible = false;
        }
        if (_scenarioNavigator != null && IsInstanceValid(_scenarioNavigator) && _scenarioNavigator.IsOpen)
        {
            _scenarioNavigator.Close();
        }
        if (_creativeMenu != null && IsInstanceValid(_creativeMenu) && _creativeMenu.IsOpen)
        {
            _creativeMenu.Close();
        }
        if (_heroInventoryMenu != null && IsInstanceValid(_heroInventoryMenu) && _heroInventoryMenu.IsOpen)
        {
            _heroInventoryMenu.Close();
        }
        if (_containerStorageMenu != null && IsInstanceValid(_containerStorageMenu) && _containerStorageMenu.IsOpen)
        {
            _containerStorageMenu.Close();
        }
        if (_multiplayerPortalModal != null && IsInstanceValid(_multiplayerPortalModal) && _multiplayerPortalModal.IsOpen)
        {
            _multiplayerPortalModal.Close();
        }
        if (_testSeedOverlay != null && IsInstanceValid(_testSeedOverlay) && _testSeedOverlay.IsModalOpen)
        {
            _testSeedOverlay.CloseAllModals();
        }
        if (_architectMenu != null && IsInstanceValid(_architectMenu) && _architectMenu.IsChronicleOpen)
        {
            _architectMenu.CloseChroniclePanel();
        }
        if (_histomapOverlay != null && IsInstanceValid(_histomapOverlay) && _histomapOverlay.IsOpen)
        {
            _histomapOverlay.HideOverlay();
        }
        if (_alertBanner != null && IsInstanceValid(_alertBanner))
        {
            _alertBanner.Visible = false;
            _alertBannerTimer = 0f;
        }
        if (_hudLabel != null && IsInstanceValid(_hudLabel))
        {
            _hudLabel.Visible = false;
        }
        if (_beaconManager != null && IsInstanceValid(_beaconManager))
        {
            _beaconManager.BeaconsVisible = false;
        }
        if (_cameraController != null)
        {
            _cameraController.IsUiModalOpen = false;
            if (_cameraController.Mode != CameraMode.CommanderOrbit)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
        }
    }

    private bool EnsureRadialProofUnpausedAndReadyToCapture()
    {
        if (IsRadialProofPauseOrModalVisible())
        {
            ForceUnpauseAndHideModalsForRadialProof();
            _radialProofUiClearWaitFrames = 2;
            return false;
        }

        if (_radialProofUiClearWaitFrames > 0)
        {
            _radialProofUiClearWaitFrames--;
            return false;
        }

        return true;
    }

    private void VerifyAndCaptureRadialStage(string stageName, GVector3 expectedUp, string fileName, float pitchRad = 0.92f)
    {
        if (_cameraController == null || _cameraController.Camera == null) return;

        bool uiModalClear = !IsRadialProofPauseOrModalVisible();
        if (!uiModalClear)
        {
            bool pauseMenuVisible = _pauseMenu != null && IsInstanceValid(_pauseMenu) && (_pauseMenu.Visible || _pauseMenu.IsVisibleInTree());
            GD.PrintErr(
                $"[RadialHollowEarthProof] FAIL-CLOSED {stageName}: Pause & Settings or blocking UI modal is visible " +
                $"(_isPaused={_isPaused}, pauseMenuVisible={pauseMenuVisible}, uiModalOpen={_cameraController.IsUiModalOpen}). " +
                $"Refusing occluded capture for {fileName}.");
            System.Diagnostics.Debug.Assert(uiModalClear, $"[RadialHollowEarthProof] Pause/blocking modal visible during {stageName} capture.");
            _radialProofFailed++;
            return;
        }

        if (_autoCaptureRadialBiomeProof)
        {
            HideRadialBossNodesForBiomeProof();
        }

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

        bool pass = uiModalClear &&
                    snap.PlayerBody.IsGrounded &&
                    inwardClear2Blocks &&
                    upAlignment > 0.90f &&
                    basisDet > 0.90f &&
                    viewmodelAligned &&
                    multiMeshesRightHanded;

        if (pass) _radialProofPassed++; else _radialProofFailed++;

        GD.Print($"[RadialHollowEarthProof] {(pass ? "PASS" : "FAIL")} {stageName}: " +
                 $"pos=({snap.PlayerBody.Position.X:F2},{snap.PlayerBody.Position.Y:F2},{snap.PlayerBody.Position.Z:F2}), " +
                 $"up=({camUp.X:F2},{camUp.Y:F2},{camUp.Z:F2}), upAlign={upAlignment:F3}, grounded={snap.PlayerBody.IsGrounded}, " +
                 $"inward2mClear={inwardClear2Blocks}, camDet={basisDet:F3}, viewmodelOk={viewmodelAligned}, mmDetOk={multiMeshesRightHanded}, modalClear={uiModalClear}, sunDot={snap.PlayerSun.SunDot:F2}");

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
            if (IsRadialProofPauseOrModalVisible())
            {
                bool pauseMenuVisible = _pauseMenu != null && IsInstanceValid(_pauseMenu) && (_pauseMenu.Visible || _pauseMenu.IsVisibleInTree());
                GD.PrintErr(
                    $"[RadialHollowEarthProof] FAIL-CLOSED screenshot aborted for {fileName}: Pause & Settings or blocking UI modal is visible " +
                    $"(_isPaused={_isPaused}, pauseMenuVisible={pauseMenuVisible}, uiModalOpen={(_cameraController?.IsUiModalOpen ?? false)}).");
                System.Diagnostics.Debug.Assert(false, $"[RadialHollowEarthProof] Pause/blocking modal visible before GetImage for {fileName}.");
                _radialProofFailed++;
                return;
            }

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
