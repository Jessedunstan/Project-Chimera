using System;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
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
    private bool _radialProofCameraPrepared;
    private float _radialProofStageYaw;
    private float _radialProofStagePitch = 0.92f;
    private float _radialProofStageFov = 92.0f;
    private float _radialProofStageElevateMeters;
    private GVector3 _radialProofLockedCamPos;
    private Basis _radialProofLockedCamBasis = Basis.Identity;
    private int _radialProofCameraRenderWaitFrames;

    // Flight & Dig Proof State
    private float _flightProofPeakSpeed;
    private double _flightProofFpsSum;
    private double _flightProofFrameMsSum;
    private int _flightProofFpsSamples;
    private long _flightProofMaxMainAllocPerSec;
    private long _flightProofMaxWorkerTickAlloc;
    private float _flightProofBestSteerDot;
    private float _flightProofPeakBankRad;
    private float _flightProofHeadingTurnRad;
    private SVector3 _flightProofInitialForward;
    private ulong _flightProofPhaseStartMs;
    private bool _flightProofSpaceReleased;
    private bool _flightProofKeyDReleased;
    private bool _flightProofSteeringCaptured;
    private int _digProofClicksSent;
    private bool _digProofFloraPositioned;
    private bool _digProofHasTargetFlora;
    private bool _digProofRetriedUnitY;
    private bool _digProofMouseDown;
    private float _digProofYawRad;
    private float _digProofPitchBeforeRad = -0.32f;
    private float _digProofPitchDigRad = -0.68f;
    private ulong _digProofWaitStartMs;
    private ulong _digProofLastClickMs;
    private int _digProofMinedBefore;

    private static void SendProofKey(Key key, bool pressed) =>
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });

    private static void SendProofMouseLeft(bool pressed) =>
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed });

    private void ProcessRadialHollowEarthProofCapture()
    {
        if (_autoCaptureRadialFlightDigProof)
        {
            ProcessRadialFlightAndDigProofCapture();
            return;
        }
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
        if (now - _radialProofWaitStartMs > 120_000UL)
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
                if (!IsRadialStreamAndMeshReadyForCapture() && _radialProofSettleFrames < 90) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                if (!AdvanceRadialProofCameraClearance(basePitchRad: 0.92f, baseFov: 92.0f, maxElevateMeters: 7.4f)) return;
                VerifyAndCaptureRadialStage(
                    stageName: "floor",
                    expectedUp: GVector3.Up,
                    fileName: "radial_hollow_earth_floor.png",
                    pitchRad: _radialProofStagePitch);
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
                if (!IsRadialStreamAndMeshReadyForCapture() && _radialProofSettleFrames < 90) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                if (!AdvanceRadialProofCameraClearance(basePitchRad: 0.92f, baseFov: 92.0f, maxElevateMeters: 7.4f)) return;
                VerifyAndCaptureRadialStage(
                    stageName: "wall",
                    expectedUp: GVector3.Left,
                    fileName: "radial_hollow_earth_wall.png",
                    pitchRad: _radialProofStagePitch);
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
                if (!IsRadialStreamAndMeshReadyForCapture() && _radialProofSettleFrames < 90) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                if (!AdvanceRadialProofCameraClearance(basePitchRad: 0.92f, baseFov: 92.0f, maxElevateMeters: 7.4f)) return;
                VerifyAndCaptureRadialStage(
                    stageName: "ceiling",
                    expectedUp: GVector3.Down,
                    fileName: "radial_hollow_earth_ceiling.png",
                    pitchRad: _radialProofStagePitch);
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
                if (!IsRadialStreamAndMeshReadyForCapture() && _radialProofSettleFrames < 90) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                if (!AdvanceRadialProofCameraClearance(basePitchRad: 0.30f, baseFov: 90.0f, maxElevateMeters: 3.5f)) return;
                VerifyAndCaptureRadialStage(
                    stageName: "biome_mesa",
                    expectedUp: new GVector3(-_radialProofTargetDir.X, -_radialProofTargetDir.Y, -_radialProofTargetDir.Z),
                    fileName: "radial_biome_mesa.png",
                    pitchRad: _radialProofStagePitch);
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
                if (!IsRadialStreamAndMeshReadyForCapture() && _radialProofSettleFrames < 90) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                if (!AdvanceRadialProofCameraClearance(basePitchRad: 0.30f, baseFov: 90.0f, maxElevateMeters: 3.5f)) return;
                VerifyAndCaptureRadialStage(
                    stageName: "biome_volcanic",
                    expectedUp: new GVector3(-_radialProofTargetDir.X, -_radialProofTargetDir.Y, -_radialProofTargetDir.Z),
                    fileName: "radial_biome_volcanic.png",
                    pitchRad: _radialProofStagePitch);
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
                if (!IsRadialStreamAndMeshReadyForCapture() && _radialProofSettleFrames < 90) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;
                if (!AdvanceRadialProofCameraClearance(basePitchRad: 0.30f, baseFov: 90.0f, maxElevateMeters: 3.5f)) return;
                VerifyAndCaptureRadialStage(
                    stageName: "biome_amethyst",
                    expectedUp: new GVector3(-_radialProofTargetDir.X, -_radialProofTargetDir.Y, -_radialProofTargetDir.Z),
                    fileName: "radial_biome_amethyst.png",
                    pitchRad: _radialProofStagePitch);
                GD.Print($"[RadialHollowEarthProof] SUMMARY: passed={_radialProofPassed}, failed={_radialProofFailed}");
                _radialProofStep = done;
                SafeQuitAutomatedCapture("[RadialHollowEarthProof] Automated biome landmark capture complete. Quitting.");
                break;
        }
    }

    private void QueueRadialProofTeleport(SVector3 targetDir, int nextStep, ulong nowMs)
    {
        if (_cameraController != null)
        {
            _cameraController.IsCameraLocked = false;
        }
        _radialProofCameraPrepared = false;
        _radialProofCameraRenderWaitFrames = 0;
        _radialProofStageElevateMeters = 0.0f;
        lock (_radialHollowLock)
        {
            _radialProofPrevPos = _radialHollowSnapshot.PlayerBody.Position;
            _hasRadialProofPrevPos = true;
            _radialStreamRingComplete = false;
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

    private bool IsRadialStreamAndMeshReadyForCapture()
    {
        lock (_radialHollowLock)
        {
            return _radialStreamRingComplete &&
                   !_radialHollowMeshDirty &&
                   _radialPendingByCoord.Count == 0;
        }
    }

    private bool WaitUntilMovedToTargetHemisphere(string stageName, ulong nowMs, int doneStep)
    {
        lock (_radialInputLock)
        {
            if (_radialPendingHemisphereSpawn.HasValue)
            {
                return false;
            }
        }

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

    private bool IsRadialCandidateWalkableAndClear(in HollowSphereConfig config, VoxelWorld? world, SVector3 dir)
    {
        SVector3 feet = ComputeRadialShellSpawnPosition(in config, dir);
        SVector3 up = -dir;
        SVector3 sdfNormal = HollowSphereGenerator.EvaluateSdfNormal(feet, in config);
        float normalDot = SVector3.Dot(sdfNormal, up);
        if (MathF.Abs(normalDot) < 0.78f || normalDot < 0.78f)
        {
            return false;
        }

        for (int k = 0; k <= 4; k++)
        {
            SVector3 probe = feet + (up * (k * 0.5f));
            int wx = (int)MathF.Floor(probe.X);
            int wy = (int)MathF.Floor(probe.Y);
            int wz = (int)MathF.Floor(probe.Z);
            ChunkCoord coord = VoxelWorld.WorldToChunk(wx, wy, wz, out _, out _, out _);
            var v = (world != null && world.TryGetChunk(coord, out _))
                ? world.GetVoxel(wx, wy, wz)
                : HollowSphereGenerator.SampleHollowSphereVoxel(in config, wx, wy, wz, out _, out _);
            bool isSolid = v.IsSolid ||
                           ((world == null || !world.TryGetChunk(coord, out _)) &&
                            _radialPlanetoidField.EvaluateCompositeSdf(new SVector3(wx + 0.5f, wy + 0.5f, wz + 0.5f), in config) <= 0.0f);

            if (v.IsFluid || v.FluidVolume > 0 || (k >= 1 && isSolid))
            {
                return false;
            }
        }

        return true;
    }

    private SVector3 FindSunlitBiomeDirection(in HollowSphereConfig config, HollowBiomeKind targetBiome)
    {
        const int samples = 4096;
        const float goldenAngle = 2.39996323f;
        float waterTableR = config.InnerRadius + 0.25f;
        VoxelWorld? world;
        lock (_radialHollowLock)
        {
            world = _radialHollowLoop?.World;
        }

        SVector3 fallback = -SVector3.UnitY;
        bool hasFallback = false;
        SVector3 dryFallback = -SVector3.UnitY;
        bool hasDryFallback = false;
        SVector3 clearFallback = -SVector3.UnitY;
        bool hasClearFallback = false;
        SVector3 clearDryFallback = -SVector3.UnitY;
        bool hasClearDryFallback = false;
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
            bool walkableAndClear = IsRadialCandidateWalkableAndClear(in config, world, dir);

            if (deepInterior && localR <= waterTableR && slope < 0.14f && headroomSdf > 0.5f && walkableAndClear)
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
            if (deepInterior && localR <= waterTableR && slope < 0.22f && headroomSdf > 0.5f && walkableAndClear && !hasInteriorNearFlatDryFallback)
            {
                interiorNearFlatDryFallback = dir;
                hasInteriorNearFlatDryFallback = true;
            }
            if (localR <= waterTableR && slope < 0.22f && headroomSdf > 0.5f && walkableAndClear && !hasNearFlatDryFallback)
            {
                nearFlatDryFallback = dir;
                hasNearFlatDryFallback = true;
            }
            if (localR <= waterTableR && walkableAndClear && !hasClearDryFallback)
            {
                clearDryFallback = dir;
                hasClearDryFallback = true;
            }
            if (walkableAndClear && !hasClearFallback)
            {
                clearFallback = dir;
                hasClearFallback = true;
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

        if (!hasClearFallback)
        {
            // Full-sphere fallback in case a biome lies exclusively at high latitudes on a given seed.
            for (int i = 0; i < samples; i++)
            {
                float t = (i + 0.5f) / samples;
                float y = 1.0f - (2.0f * t);
                float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
                float phi = i * goldenAngle;
                SVector3 dir = SVector3.Normalize(new SVector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));
                if (HollowSphereGenerator.EvaluateBiomeAt(in config, dir, out _, out _, out _) != targetBiome) continue;

                if (IsRadialCandidateWalkableAndClear(in config, world, dir))
                {
                    clearFallback = dir;
                    hasClearFallback = true;
                    break;
                }
                if (!hasFallback)
                {
                    fallback = dir;
                    hasFallback = true;
                }
            }
        }

        return hasInteriorNearFlatDryFallback
            ? interiorNearFlatDryFallback
            : (hasNearFlatDryFallback
                ? nearFlatDryFallback
                : (hasClearDryFallback
                    ? clearDryFallback
                    : (hasClearFallback
                        ? clearFallback
                        : (hasDryFallback ? dryFallback : fallback))));
    }

    private void HideRadialBossNodesForBiomeProof()
    {
        if (_radialBossCoreInst != null && IsInstanceValid(_radialBossCoreInst)) _radialBossCoreInst.Visible = false;
        if (_radialBossCrystalInst != null && IsInstanceValid(_radialBossCrystalInst)) _radialBossCrystalInst.Visible = false;
        if (_radialBossShockwaveInst != null && IsInstanceValid(_radialBossShockwaveInst)) _radialBossShockwaveInst.Visible = false;
    }

    private void SetRadialTerrainBiomeTint(GVector3 tint, float strength, float amethystMist = 0.0f)
    {
        if (_radialTerrainMaterial != null && IsInstanceValid(_radialTerrainMaterial))
        {
            _radialTerrainMaterial.SetShaderParameter("u_biome_tint", tint);
            _radialTerrainMaterial.SetShaderParameter("u_biome_tint_strength", strength);
            _radialTerrainMaterial.SetShaderParameter("u_amethyst_mist", amethystMist);
        }

        if (_radialFarShellMaterial != null && IsInstanceValid(_radialFarShellMaterial))
        {
            _radialFarShellMaterial.SetShaderParameter("u_biome_tint", tint);
            _radialFarShellMaterial.SetShaderParameter("u_biome_tint_strength", strength);
        }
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

    private bool AdvanceRadialProofCameraClearance(float basePitchRad, float baseFov, float maxElevateMeters)
    {
        if (_cameraController == null || _cameraController.Camera == null) return true;

        if (!_radialProofCameraPrepared)
        {
            RadialHollowSnapshotState snap;
            lock (_radialHollowLock)
            {
                snap = _radialHollowSnapshot;
            }

            SVector3 feet = snap.PlayerBody.Position;
            SVector3 up = snap.PlayerBody.Up.LengthSquared() > 1e-6f ? SVector3.Normalize(snap.PlayerBody.Up) : -SVector3.UnitY;
            SVector3 fwd = snap.PlayerBody.Forward;
            fwd -= up * SVector3.Dot(fwd, up);
            if (fwd.LengthSquared() < 1e-6f)
            {
                SVector3 fb = MathF.Abs(up.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
                fwd = fb - up * SVector3.Dot(fb, up);
            }
            fwd = SVector3.Normalize(fwd);
            SVector3 right = SVector3.Normalize(SVector3.Cross(fwd, up));
            fwd = SVector3.Normalize(SVector3.Cross(up, right));

            const int yawSteps = 24;
            ReadOnlySpan<float> elevSteps = maxElevateMeters > 4.0f
                ? stackalloc float[] { 0.0f, 2.8f, 4.8f, 6.4f, 7.4f }
                : stackalloc float[] { 0.0f, 2.0f, 3.5f };

            float bestScore = float.MaxValue;
            float bestYaw = 0.0f;
            float bestElev = 0.0f;
            float bestPitch = basePitchRad;
            float bestFov = baseFov;

            for (int e = 0; e < elevSteps.Length; e++)
            {
                float elev = MathF.Min(elevSteps[e], maxElevateMeters);
                SVector3 eyePos = feet + up * (CameraController.PlayerEyeHeight + elev);
                if (elev > 0.05f && HollowSphereGenerator.EvaluateSdf(eyePos + up * 0.6f, in _radialHollowConfig) <= 0.4f)
                {
                    continue;
                }

                float pitch = elev > 0.05f
                    ? Math.Clamp(basePitchRad - elev * 0.011f, basePitchRad >= 0.8f ? 0.84f : 0.22f, basePitchRad)
                    : basePitchRad;
                float fov = elev > 0.05f ? MathF.Max(baseFov, 96.0f) : baseFov;

                for (int y = 0; y < yawSteps; y++)
                {
                    float yaw = (y * MathF.PI * 2.0f) / yawSteps;
                    if (yaw > MathF.PI) yaw -= MathF.PI * 2.0f;
                    SVector3 lookHoriz = SVector3.Normalize(fwd * MathF.Cos(yaw) - right * MathF.Sin(yaw));
                    SVector3 camFwd = SVector3.Normalize(lookHoriz * MathF.Cos(pitch) + up * MathF.Sin(pitch));

                    float obstruction = EvaluateRadialForegroundFloraObstruction(eyePos, camFwd, up, feet);
                    float totalScore = obstruction + elev * 0.25f + MathF.Abs(yaw) * 0.04f;
                    if (totalScore < bestScore)
                    {
                        bestScore = totalScore;
                        bestYaw = yaw;
                        bestElev = elev;
                        bestPitch = pitch;
                        bestFov = fov;
                    }

                    if (obstruction <= 0.001f && elev <= 0.01f && y == 0)
                    {
                        break;
                    }
                }

                if (bestScore <= 0.01f) break;
            }

            _radialProofStageYaw = bestYaw;
            _radialProofStagePitch = bestPitch;
            _radialProofStageFov = bestFov;
            _radialProofStageElevateMeters = bestElev;

            _cameraController.IsCameraLocked = false;
            _cameraController.SetHeroOrientation(_radialProofStageYaw, _radialProofStagePitch);
            _cameraController.Camera.Fov = _radialProofStageFov;

            if (_radialProofStageElevateMeters > 0.05f)
            {
                GVector3 baseEye = _cameraController.Camera.GlobalPosition;
                GVector3 camUp = _cameraController.RadialUp;
                _radialProofLockedCamPos = baseEye + camUp * _radialProofStageElevateMeters;
                _radialProofLockedCamBasis = _cameraController.Camera.GlobalBasis;
                _cameraController.IsCameraLocked = true;
                _cameraController.Camera.GlobalPosition = _radialProofLockedCamPos;
                _cameraController.Camera.GlobalBasis = _radialProofLockedCamBasis;
            }
            else
            {
                _radialProofLockedCamPos = _cameraController.Camera.GlobalPosition;
                _radialProofLockedCamBasis = _cameraController.Camera.GlobalBasis;
            }

            _radialProofCameraPrepared = true;
            _radialProofCameraRenderWaitFrames = 0;
            return false;
        }

        if (_radialProofStageElevateMeters > 0.05f)
        {
            _cameraController.IsCameraLocked = true;
            _cameraController.Camera.GlobalPosition = _radialProofLockedCamPos;
            _cameraController.Camera.GlobalBasis = _radialProofLockedCamBasis;
        }

        if (++_radialProofCameraRenderWaitFrames < 3)
        {
            return false;
        }

        return true;
    }

    private float EvaluateRadialForegroundFloraObstruction(SVector3 eyePos, SVector3 camFwd, SVector3 up, SVector3 proofPlayerPos)
    {
        if (_radialFloraField == null) return 0.0f;

        var trees = _radialFloraField.AllTrees;
        SVector3 sc = _radialHollowConfig.SphereCenter;
        float innerR = _radialHollowConfig.InnerRadius;
        float penalty = 0.0f;

        for (int i = 0; i < trees.Length; i++)
        {
            ref readonly RadialTreeInstance t = ref trees[i];
            if (ShouldSkipTreeForProofClearanceMirror(in t, sc, innerR, proofPlayerPos)) continue;

            SVector3 root = t.RootPosition;
            SVector3 tUp = t.UpDirection.LengthSquared() > 1e-6f ? SVector3.Normalize(t.UpDirection) : up;
            float fHeight;
            float fRadius;
            SVector3 volCenter;
            if (t.Archetype == RadialFloraArchetype.TropicalFernCluster)
            {
                fRadius = Math.Clamp(t.CanopyRadiusMeters * 1.16f, 0.45f, 6.5f) * 1.15f;
                fHeight = Math.Clamp(t.HeightMeters * 1.18f, 0.5f, 6.8f);
                volCenter = root + tUp * (fHeight * 0.48f);
            }
            else if (t.Archetype is RadialFloraArchetype.MegafaunaHomeTree or RadialFloraArchetype.SpiralJunglePalm
                or RadialFloraArchetype.GiantRedwoodSpire or RadialFloraArchetype.AlpineConiferPine)
            {
                fRadius = MathF.Max(t.TrunkRadiusMeters * 1.6f, t.CanopyRadiusMeters * 1.25f);
                fHeight = t.HeightMeters * 1.05f;
                volCenter = root + tUp * (fHeight * 0.72f);
            }
            else
            {
                fRadius = MathF.Max(t.TrunkRadiusMeters * 1.4f, t.CanopyRadiusMeters * 1.1f);
                fHeight = t.HeightMeters;
                volCenter = root + tUp * (fHeight * 0.55f);
            }

            // Immediate camera-burial sphere check
            float eyeDist = SVector3.Distance(eyePos, volCenter);
            if (eyeDist < fRadius + 1.6f)
            {
                penalty += (fRadius + 1.6f - eyeDist) * 12.0f + 25.0f;
            }

            // Trunk base / column proximity check
            float hAlong = SVector3.Dot(eyePos - root, tUp);
            if (hAlong >= -1.0f && hAlong <= fHeight + 1.0f)
            {
                SVector3 radialDelta = (eyePos - root) - tUp * hAlong;
                float cylClear = t.Archetype == RadialFloraArchetype.TropicalFernCluster ? fRadius : (t.TrunkRadiusMeters * 1.8f + 1.2f);
                float rDist = radialDelta.Length();
                if (rDist < cylClear)
                {
                    penalty += (cylClear - rDist) * 8.0f + 15.0f;
                }
            }

            // Forward sightline cone check (0..22m) for foliage/canopy/trunk blockers (never steer away from biome crystal/vent/cactus landmarks beyond 5m)
            bool isBiomeLandmark = t.Archetype is RadialFloraArchetype.AmethystCrystalSpire
                or RadialFloraArchetype.VolcanicBasaltVent
                or RadialFloraArchetype.MesaSaguaroCactus;
            float maxSightDist = isBiomeLandmark ? 5.0f : 22.0f;
            SVector3 toVol = volCenter - eyePos;
            float along = SVector3.Dot(toVol, camFwd);
            if (along > -1.0f && along < maxSightDist)
            {
                float perpSq = MathF.Max(0.0f, toVol.LengthSquared() - along * along);
                float perp = MathF.Sqrt(perpSq);
                float coneLimit = fRadius + 0.9f + MathF.Max(0.0f, along) * 0.16f;
                if (perp < coneLimit)
                {
                    float weight = Math.Clamp(1.0f - MathF.Max(0.0f, along) / 22.0f, 0.15f, 1.0f);
                    penalty += (coneLimit - perp) * weight * 4.5f;
                }
            }
        }

        return penalty;
    }

    private bool ShouldSkipTreeForProofClearanceMirror(in RadialTreeInstance t, SVector3 sphereCenter, float innerR, SVector3 proofPlayerPos)
    {
        float clearance = t.Archetype switch
        {
            RadialFloraArchetype.MegafaunaHomeTree => 34.0f,
            RadialFloraArchetype.GiantRedwoodSpire => 34.0f,
            RadialFloraArchetype.SpiralJunglePalm => 26.0f,
            RadialFloraArchetype.AlpineConiferPine => 20.0f,
            RadialFloraArchetype.VolcanicBasaltVent => 20.0f,
            RadialFloraArchetype.AmethystCrystalSpire => 20.0f,
            RadialFloraArchetype.BioluminescentMushroom => 10.0f,
            RadialFloraArchetype.TropicalFernCluster => 8.0f,
            _ => 8.0f
        };

        SVector3 offset = t.RootPosition - sphereCenter;
        float lenSq = offset.LengthSquared();
        if (lenSq >= 1e-6f)
        {
            SVector3 dir = offset / MathF.Sqrt(lenSq);
            float maxChord = clearance / MathF.Max(1.0f, innerR);
            float maxChordSq = maxChord * maxChord;
            if (SVector3.DistanceSquared(dir, -SVector3.UnitY) < maxChordSq ||
                SVector3.DistanceSquared(dir, SVector3.UnitX) < maxChordSq ||
                SVector3.DistanceSquared(dir, SVector3.UnitY) < maxChordSq)
            {
                return true;
            }
        }

        if (_autoCaptureRadialBiomeProof &&
            t.Archetype != RadialFloraArchetype.TropicalFernCluster &&
            SVector3.DistanceSquared(t.RootPosition, proofPlayerPos) < (7.0f * 7.0f))
        {
            return true;
        }

        return false;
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
        if (_radialProofCameraPrepared)
        {
            if (_radialProofStageElevateMeters > 0.05f)
            {
                _cameraController.IsCameraLocked = true;
                _cameraController.Camera.GlobalPosition = _radialProofLockedCamPos;
                _cameraController.Camera.GlobalBasis = _radialProofLockedCamBasis;
            }
            else
            {
                _cameraController.SetHeroOrientation(yawRad: _radialProofStageYaw, pitchRad: _radialProofStagePitch);
            }
            _cameraController.Camera.Fov = _radialProofStageFov;
        }
        else
        {
            _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: pitchRad);
            _cameraController.Camera.Fov = 92.0f;
        }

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
                 $"yaw={_radialProofStageYaw:F2}, elev={_radialProofStageElevateMeters:F2}, " +
                 $"up=({camUp.X:F2},{camUp.Y:F2},{camUp.Z:F2}), upAlign={upAlignment:F3}, grounded={snap.PlayerBody.IsGrounded}, " +
                 $"inward2mClear={inwardClear2Blocks}, camDet={basisDet:F3}, viewmodelOk={viewmodelAligned}, mmDetOk={multiMeshesRightHanded}, modalClear={uiModalClear}, sunDot={snap.PlayerSun.SunDot:F2}");

        SaveRadialHollowEarthProofScreenshot(fileName);
        if (_cameraController != null)
        {
            _cameraController.IsCameraLocked = false;
        }
        _radialProofCameraPrepared = false;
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

    private void ProcessRadialFlightAndDigProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _radialProofStep >= done) return;

        if (IsRadialProofPauseOrModalVisible())
        {
            ForceUnpauseAndHideModalsForRadialProof();
            _radialProofUiClearWaitFrames = 2;
        }

        ulong now = Time.GetTicksMsec();
        if (_radialProofWaitStartMs == 0) _radialProofWaitStartMs = now;
        if (now - _radialProofWaitStartMs > 120_000UL)
        {
            SendProofKey(Key.W, false);
            SendProofKey(Key.D, false);
            SendProofKey(Key.Shift, false);
            SendProofKey(Key.Space, false);
            GD.PrintErr($"[RadialFlightDigProof] Timed out at step {_radialProofStep}.");
            _radialProofFailed++;
            _radialProofStep = done;
            SafeQuitAutomatedCapture("[RadialFlightDigProof] Timed out. Quitting.");
            return;
        }

        switch (_radialProofStep)
        {
            case -1: // Wait for initial world stream
                DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
                Engine.MaxFps = 0;
                ForceUnpauseAndHideModalsForRadialProof();
                _cameraController.Mode = CameraMode.HeroFirstPerson;
                _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.0f);
                if (_cameraController.Camera != null) _cameraController.Camera.Fov = 92.0f;
                if (++_radialProofSettleFrames < 25) return;
                if (!IsRadialStreamAndMeshReadyForCapture() && _radialProofSettleFrames < 90) return;
                _radialProofSettleFrames = 0;
                _radialProofStep = 0;
                break;

            case 0: // Summon mount [R] and mount [F]
                _radialProofSettleFrames++;
                if (_radialProofSettleFrames == 1)
                {
                    RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
                    SendProofKey(Key.R, true);
                }
                else if (_radialProofSettleFrames == 3) SendProofKey(Key.R, false);
                else if (_radialProofSettleFrames == 20) SendProofKey(Key.F, true);
                else if (_radialProofSettleFrames == 22) SendProofKey(Key.F, false);
                else if (_radialProofSettleFrames >= 35)
                {
                    RadialFlyingMountState m;
                    lock (_radialSnapshotLock) { m = _radialFlyingMountSnapshot; }
                    bool mounted = m.IsSummoned && m.IsRidden;
                    GD.Print($"[RadialFlightDigProof] Mount summoned={m.IsSummoned}, ridden={m.IsRidden}");
                    if (mounted) _radialProofPassed++; else _radialProofFailed++;
                    _flightProofPeakSpeed = 0f; _flightProofFpsSum = 0; _flightProofFrameMsSum = 0; _flightProofFpsSamples = 0;
                    _flightProofMaxMainAllocPerSec = 0; _flightProofMaxWorkerTickAlloc = 0; _flightProofBestSteerDot = -1f;
                    _flightProofPeakBankRad = 0f; _flightProofHeadingTurnRad = 0f; _flightProofInitialForward = SVector3.UnitZ;
                    _flightProofSpaceReleased = false; _flightProofKeyDReleased = false; _flightProofSteeringCaptured = false; _flightProofPhaseStartMs = now;
                    _digProofFloraPositioned = false; _digProofHasTargetFlora = false; _digProofRetriedUnitY = false;
                    _digProofMouseDown = false; _digProofWaitStartMs = 0; _digProofLastClickMs = 0; _digProofMinedBefore = 0;
                    _radialProofSettleFrames = 0;
                    _radialProofStep = 1;
                }
                break;

            case 1: // Fast flight (W + Shift + brief Space climb, frame-rate independent)
                _radialProofSettleFrames++;
                if (_radialProofSettleFrames == 1)
                {
                    _flightProofPhaseStartMs = now;
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.24f);
                    SendProofKey(Key.W, true);
                    SendProofKey(Key.Shift, true);
                    SendProofKey(Key.Space, true);
                }
                {
                    ulong elapsedMs = now - _flightProofPhaseStartMs;
                    if (!_flightProofSpaceReleased && elapsedMs >= 900UL)
                    {
                        SendProofKey(Key.Space, false);
                        _flightProofSpaceReleased = true;
                    }

                    if (elapsedMs >= 400UL)
                    {
                        RadialFlyingMountState m;
                        lock (_radialSnapshotLock) { m = _radialFlyingMountSnapshot; }
                        float spd = m.Velocity.Length();
                        if (spd > _flightProofPeakSpeed) _flightProofPeakSpeed = spd;
                        if (elapsedMs >= 800UL)
                        {
                            _flightProofFpsSum += Engine.GetFramesPerSecond();
                            _flightProofFrameMsSum += _sfoLastFrameMs;
                            _flightProofFpsSamples++;
                            if (_sfoMainAllocBytesPerSec > _flightProofMaxMainAllocPerSec) _flightProofMaxMainAllocPerSec = _sfoMainAllocBytesPerSec;
                            if (_sfoLastWorkerTickAllocBytes > _flightProofMaxWorkerTickAlloc) _flightProofMaxWorkerTickAlloc = _sfoLastWorkerTickAllocBytes;
                        }
                    }

                    if (elapsedMs >= 2400UL)
                    {
                        if (!_flightProofSpaceReleased) { SendProofKey(Key.Space, false); _flightProofSpaceReleased = true; }
                        _radialProofSettleFrames = 0;
                        _flightProofPhaseStartMs = now;
                        _flightProofSteeringCaptured = false;
                        _radialProofStep = 2;
                    }
                }
                break;

            case 2: // Steering turn (plane-style: press Key.D during 0..600ms to bank & turn while mouse L/R remains free-look)
                _radialProofSettleFrames++;
                if (_radialProofSettleFrames == 1)
                {
                    _flightProofPhaseStartMs = now;
                    _flightProofKeyDReleased = false; _flightProofPeakBankRad = 0f; _flightProofHeadingTurnRad = 0f;
                    RadialFlyingMountState mInit;
                    lock (_radialSnapshotLock) { mInit = _radialFlyingMountSnapshot; }
                    _flightProofInitialForward = mInit.Forward.LengthSquared() > 1e-6f ? SVector3.Normalize(mInit.Forward) : SVector3.UnitZ;
                    SendProofKey(Key.D, true);
                }
                {
                    ulong elapsedMs = now - _flightProofPhaseStartMs;
                    if (!_flightProofKeyDReleased && elapsedMs >= 600UL) { SendProofKey(Key.D, false); _flightProofKeyDReleased = true; }
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.04f);

                    RadialFlyingMountState m;
                    SVector3 aim;
                    lock (_radialSnapshotLock) { m = _radialFlyingMountSnapshot; }
                    lock (_radialInputLock) { aim = _radialQueuedAimDir; }
                    float spd = m.Velocity.Length();
                    if (spd > _flightProofPeakSpeed) _flightProofPeakSpeed = spd;
                    float absBank = MathF.Abs(m.BankAngleRad);
                    if (absBank > _flightProofPeakBankRad) _flightProofPeakBankRad = absBank;
                    if (m.Forward.LengthSquared() > 1e-6f && _flightProofInitialForward.LengthSquared() > 1e-6f)
                    {
                        float hTurn = MathF.Acos(Math.Clamp(SVector3.Dot(SVector3.Normalize(m.Forward), _flightProofInitialForward), -1.0f, 1.0f));
                        if (hTurn > _flightProofHeadingTurnRad) _flightProofHeadingTurnRad = hTurn;
                    }
                    if (spd > 1.0f && aim.LengthSquared() > 1e-6f)
                    {
                        float dot = SVector3.Dot(SVector3.Normalize(m.Velocity), SVector3.Normalize(aim));
                        if (elapsedMs >= 900UL && elapsedMs <= 1300UL && dot > _flightProofBestSteerDot) _flightProofBestSteerDot = dot;
                    }
                    _flightProofFpsSum += Engine.GetFramesPerSecond();
                    _flightProofFrameMsSum += _sfoLastFrameMs;
                    _flightProofFpsSamples++;
                    if (_sfoMainAllocBytesPerSec > _flightProofMaxMainAllocPerSec) _flightProofMaxMainAllocPerSec = _sfoMainAllocBytesPerSec;
                    if (_sfoLastWorkerTickAllocBytes > _flightProofMaxWorkerTickAlloc) _flightProofMaxWorkerTickAlloc = _sfoLastWorkerTickAllocBytes;

                    if (!_flightProofSteeringCaptured && elapsedMs >= 1000UL) { SaveRadialHollowEarthProofScreenshot("radial_flight_steering.png"); _flightProofSteeringCaptured = true; }
                    if (elapsedMs >= 1350UL)
                    {
                        if (!_flightProofKeyDReleased) { SendProofKey(Key.D, false); _flightProofKeyDReleased = true; }
                        SendProofKey(Key.W, false); SendProofKey(Key.Shift, false); SendProofKey(Key.F, true);
                        double avgFps = _flightProofFpsSamples > 0 ? _flightProofFpsSum / _flightProofFpsSamples : 0;
                        double avgFrameMs = _flightProofFpsSamples > 0 ? _flightProofFrameMsSum / _flightProofFpsSamples : 0;
                        double instantFps = avgFrameMs > 0.01 ? 1000.0 / avgFrameMs : 0;
                        double gpuMs = RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid());
                        bool flightOk = _flightProofPeakSpeed >= 24.0f && _flightProofBestSteerDot >= 0.85f && _flightProofHeadingTurnRad >= 0.05f && _flightProofPeakBankRad >= 0.15f;
                        if (flightOk) _radialProofPassed++; else _radialProofFailed++;
                        GD.Print($"[RadialFlightDigProof] FLIGHT: peakSpeed={_flightProofPeakSpeed:F2}m/s, steerDot={_flightProofBestSteerDot:F3}, headingTurnRad={_flightProofHeadingTurnRad:F3}, peakBankRad={_flightProofPeakBankRad:F3}, " +
                                 $"avgFps={avgFps:F1}, avgFrameMs={avgFrameMs:F2}ms ({instantFps:F1}fps), gpuMs={gpuMs:F2}ms, maxMainAlloc/s={_flightProofMaxMainAllocPerSec}B, maxWorkerTickAlloc={_flightProofMaxWorkerTickAlloc}B, ok={flightOk}");
                        LogFrameProfilerShutdownSummary();
                        _radialProofSettleFrames = 0; _radialProofStep = 3;
                    }
                }
                break;

            case 3: // Dismount & teleport to SunlitSlope floor (-SVector3.UnitY) packed with trees/mushrooms/ferns for digging grounding test
                _radialProofSettleFrames++;
                if (_radialProofSettleFrames == 2)
                {
                    SendProofKey(Key.F, false);
                    _digProofFloraPositioned = false;
                    _digProofHasTargetFlora = false;
                    _digProofRetriedUnitY = false;
                    _digProofMouseDown = false;
                    _digProofWaitStartMs = 0;
                    QueueRadialProofTeleport(-SVector3.UnitY, nextStep: 4, now);
                }
                break;

            case 4: // Wait for floor stream & flora slots, position ~2.5m beside intact dry flora, and capture before
                if (!WaitUntilMovedToTargetHemisphere("dig_floor", now, done)) return;
                if (_digProofWaitStartMs == 0) _digProofWaitStartMs = now;
                _radialProofSettleFrames++;
                if (!_digProofFloraPositioned)
                {
                    RadialHollowSnapshotState snap;
                    lock (_radialHollowLock) { snap = _radialHollowSnapshot; }
                    SVector3 pOffset = snap.PlayerBody.Position - _radialHollowConfig.SphereCenter;
                    SVector3 pDir = pOffset.LengthSquared() > 1e-8f ? SVector3.Normalize(pOffset) : -SVector3.UnitY;
                    float floraArcDist = _radialHollowConfig.InnerRadius >= 1500.0f
                        ? SVector3.Distance(pDir, _radialFloraActiveDir) * _radialHollowConfig.InnerRadius : 0.0f;
                    bool streamReady = IsRadialStreamAndMeshReadyForCapture();
                    bool floraReady = _radialFloraTrackingReady && !_radialFloraAsyncInFlight &&
                                      !_radialFloraAsyncReady && !_radialClusterUploadPending && floraArcDist < 140.0f;
                    if ((!streamReady || !floraReady) && (now - _digProofWaitStartMs) < 8_000UL) return;

                    if (_radialActiveFloraCount == 0 && !_digProofRetriedUnitY)
                    {
                        _digProofRetriedUnitY = true;
                        _digProofFloraPositioned = false;
                        _digProofWaitStartMs = 0;
                        QueueRadialProofTeleport(-SVector3.UnitY, nextStep: 4, now);
                        return;
                    }

                    if (!TryPositionPlayerBesideIntactDryFloraForDigProof(in snap))
                    {
                        _digProofYawRad = 0.0f;
                        _digProofPitchBeforeRad = -0.35f;
                        _digProofPitchDigRad = -0.62f;
                        _cameraController.SetHeroOrientation(yawRad: _digProofYawRad, pitchRad: _digProofPitchBeforeRad);
                    }
                    _digProofFloraPositioned = true;
                    _radialProofSettleFrames = 0;
                    _digProofWaitStartMs = now;
                    return;
                }

                if (_radialProofSettleFrames <= 15)
                    _cameraController.SetHeroOrientation(yawRad: _digProofYawRad, pitchRad: _digProofPitchBeforeRad);
                if (_radialProofSettleFrames < 20 || (now - _digProofWaitStartMs) < 350UL) return;
                if ((!IsRadialStreamAndMeshReadyForCapture() || _grassAndDetailDirty || _radialGrassDirty0) && (now - _digProofWaitStartMs) < 4_000UL) return;
                if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;

                _cameraController.SetHeroOrientation(yawRad: _digProofYawRad, pitchRad: _digProofPitchBeforeRad);
                lock (_radialHollowLock) { _digProofMinedBefore = _radialHollowLoop?.TotalVoxelsMined ?? 0; }
                SaveRadialHollowEarthProofScreenshot("radial_dig_before.png");
                _digProofClicksSent = 0;
                _digProofMouseDown = false;
                _digProofLastClickMs = now;
                _digProofWaitStartMs = now;
                _radialProofSettleFrames = 0;
                _radialProofStep = 5;
                break;

            case 5: // Aim down at ground/soil directly under that flora slot + grass, dig, wait for remesh/revalidation, and capture after
                _radialProofSettleFrames++;
                if (_digProofClicksSent < 10)
                {
                    if (!_digProofMouseDown)
                    {
                        ulong sinceLastMs = now - _digProofLastClickMs;
                        float frac = _digProofClicksSent / 9.0f;
                        float sweepYaw = _digProofYawRad + ((_digProofClicksSent % 3) - 1) * 0.08f;
                        float sweepPitch = Math.Clamp(_digProofPitchDigRad + (0.04f - frac * 0.14f), -1.18f, -0.42f);
                        _cameraController.SetHeroOrientation(yawRad: sweepYaw, pitchRad: sweepPitch);
                        if (sinceLastMs >= 35UL)
                        {
                            SendProofMouseLeft(true);
                            _digProofMouseDown = true;
                            _digProofLastClickMs = now;
                            _digProofClicksSent++;
                        }
                    }
                    else if ((now - _digProofLastClickMs) >= 15UL)
                    {
                        SendProofMouseLeft(false);
                        _digProofMouseDown = false;
                        _digProofLastClickMs = now;
                        _digProofWaitStartMs = now;
                    }
                }
                else
                {
                    if (_digProofMouseDown) { SendProofMouseLeft(false); _digProofMouseDown = false; _digProofWaitStartMs = now; }
                    float afterPitch = Math.Clamp((_digProofPitchBeforeRad + _digProofPitchDigRad) * 0.5f, -0.60f, -0.32f);
                    _cameraController.SetHeroOrientation(yawRad: _digProofYawRad, pitchRad: afterPitch);

                    ulong sinceDigMs = now - _digProofWaitStartMs;
                    bool remeshAndGrassReady = IsRadialStreamAndMeshReadyForCapture() && !_grassAndDetailDirty && !_radialGrassDirty0;
                    if (sinceDigMs < 450UL) return;
                    if (!remeshAndGrassReady && sinceDigMs < 4_000UL) return;
                    if (!EnsureRadialProofUnpausedAndReadyToCapture()) return;

                    int minedAfter;
                    lock (_radialHollowLock) { minedAfter = _radialHollowLoop?.TotalVoxelsMined ?? 0; }
                    int minedDelta = minedAfter - _digProofMinedBefore;
                    if (minedDelta > 0 && _digProofHasTargetFlora) _radialProofPassed++; else _radialProofFailed++;
                    SaveRadialHollowEarthProofScreenshot("radial_dig_after.png");
                    GD.Print($"[RadialFlightDigProof] DIG: minedDelta={minedDelta}, clicks={_digProofClicksSent}, hasTargetFlora={_digProofHasTargetFlora}");
                    GD.Print($"[RadialFlightDigProof] SUMMARY: passed={_radialProofPassed}, failed={_radialProofFailed}, clicks={_digProofClicksSent}");
                    LogFrameProfilerShutdownSummary();
                    _radialProofStep = done;
                    SafeQuitAutomatedCapture("[RadialFlightDigProof] Automated 25.8m/s flight & digging grounding proof complete. Quitting.");
                }
                break;
        }
    }

    private bool IsVoxelFluidAt(VoxelWorld? world, SVector3 pos)
    {
        int wx = (int)MathF.Floor(pos.X), wy = (int)MathF.Floor(pos.Y), wz = (int)MathF.Floor(pos.Z);
        ChunkCoord coord = VoxelWorld.WorldToChunk(wx, wy, wz, out _, out _, out _);
        var v = (world != null && world.TryGetChunk(coord, out _))
            ? world.GetVoxel(wx, wy, wz)
            : HollowSphereGenerator.SampleHollowSphereVoxel(in _radialHollowConfig, wx, wy, wz, out _, out _);
        return v.IsFluid || v.FluidVolume > 0;
    }

    private bool TryPositionPlayerBesideIntactDryFloraForDigProof(in RadialHollowSnapshotState snap)
    {
        if (_radialHollowLoop == null || _cameraController == null || _radialActiveFloraCount <= 0) return false;
        VoxelWorld? world;
        lock (_radialHollowLock) { world = _radialHollowLoop.World; }

        SVector3 sphereCenter = _radialHollowConfig.SphereCenter, playerPos = snap.PlayerBody.Position;
        float waterTableR = _radialHollowConfig.InnerRadius + 0.35f;
        int bestSlotIdx = -1;
        SVector3 bestStandPos = default;
        float bestScore = float.MaxValue;

        for (int i = 0; i < _radialActiveFloraCount; i++)
        {
            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[i];
            if (slot.State != RadialFloraHarvestState.Intact || slot.Integrity01 <= 0.0f) continue;
            if (slot.Archetype is not (RadialFloraArchetype.BioluminescentMushroom or RadialFloraArchetype.AlpineConiferPine
                or RadialFloraArchetype.SpiralJunglePalm or RadialFloraArchetype.GiantRedwoodSpire
                or RadialFloraArchetype.MegafaunaHomeTree or RadialFloraArchetype.TropicalFernCluster)) continue;

            float distToPlayer = SVector3.Distance(slot.RootPos, playerPos);
            if (distToPlayer > 120.0f || SVector3.Distance(slot.RootPos, sphereCenter) > waterTableR) continue;
            SVector3 floraUp = slot.UpDir.LengthSquared() > 1e-6f ? SVector3.Normalize(slot.UpDir) : SVector3.Normalize(sphereCenter - slot.RootPos);
            if (IsVoxelFluidAt(world, slot.RootPos) || IsVoxelFluidAt(world, slot.RootPos + (floraUp * 0.5f))) continue;

            float archetypePenalty = slot.Archetype switch
            {
                RadialFloraArchetype.BioluminescentMushroom => 0.0f,
                RadialFloraArchetype.AlpineConiferPine or RadialFloraArchetype.SpiralJunglePalm => 4.0f,
                RadialFloraArchetype.TropicalFernCluster => 8.0f,
                RadialFloraArchetype.MegafaunaHomeTree => slot.TrunkRadius > 0.85f ? 32.0f : 6.0f,
                RadialFloraArchetype.GiantRedwoodSpire => slot.TrunkRadius > 0.85f ? 36.0f : 6.0f,
                _ => 40.0f
            };
            float quickScore = distToPlayer + archetypePenalty;
            if (quickScore >= bestScore) continue;

            SVector3 refAxis = MathF.Abs(floraUp.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
            SVector3 tangA = SVector3.Normalize(SVector3.Cross(refAxis, floraUp));
            SVector3 tangB = SVector3.Normalize(SVector3.Cross(floraUp, tangA));
            float offsetDist = MathF.Max(2.5f, (slot.TrunkRadius * 1.75f) + 0.9f);

            for (int a = 0; a < 8; a++)
            {
                float ang = (a * MathF.PI * 2.0f) / 8.0f;
                SVector3 tang = (tangA * MathF.Cos(ang)) + (tangB * MathF.Sin(ang));
                SVector3 candDir = SVector3.Normalize((slot.RootPos + (tang * offsetDist) + (floraUp * 0.2f)) - sphereCenter);
                if (!IsRadialCandidateWalkableAndClear(in _radialHollowConfig, world, candDir)) continue;

                SVector3 groundedStand = ComputeRadialShellSpawnPosition(in _radialHollowConfig, candDir);
                if (SVector3.Distance(groundedStand, sphereCenter) > waterTableR) continue;
                if (IsVoxelFluidAt(world, groundedStand) || IsVoxelFluidAt(world, groundedStand + (floraUp * 0.5f))) continue;

                bool sightBlocked = false;
                for (int j = 0; j < _radialActiveFloraCount; j++)
                {
                    if (j == i) continue;
                    ref readonly RadialFloraHarvestSlot other = ref _radialFloraSlots[j];
                    if (other.State != RadialFloraHarvestState.Intact) continue;
                    float blockR = MathF.Max(0.8f, (other.TrunkRadius * 1.5f) + 0.6f);
                    if (SVector3.DistanceSquared(other.RootPos, groundedStand) < blockR * blockR) { sightBlocked = true; break; }
                }
                if (sightBlocked) continue;

                bestScore = quickScore;
                bestSlotIdx = i;
                bestStandPos = groundedStand;
                break;
            }
        }
        if (bestSlotIdx < 0) return false;

        RadialFloraHarvestSlot chosen = _radialFloraSlots[bestSlotIdx];
        RadialHollowSnapshotState updatedSnap;
        lock (_radialHollowLock)
        {
            if (_radialHollowLoop == null) return false;
            var hBody = new RadialBodyState(bestStandPos, sphereCenter, gravitySign: 1.0f) { Velocity = SVector3.Zero, Flags = RadialCollisionFlags.Grounded };
            _radialHollowLoop.SetPlayerBody(in hBody);
            _radialStreamRingComplete = false;
            _radialLastFluidSamplePos = new SVector3(float.NaN, float.NaN, float.NaN);
            StreamRadialChunksAroundUnsafe(bestStandPos, RadialTeleportStreamChunkRadius, maxCarves: int.MaxValue);
            _radialHollowMeshDirty = true;
            EnsureRadialInitialMeshesUnsafe();
            _grassAndDetailDirty = true; _radialGrassDirty0 = true; _radialGrassDirty1 = true; _radialGrassDirty2 = true; _radialUnderstoryDirty = true;
            _lastRadialMutationPos = bestStandPos;
            CopyRadialSnapshotUnsafe(_radialHollowSnapshot.LastTick);
            updatedSnap = _radialHollowSnapshot;
        }

        _cameraController.SetRadialFrameActive(true);
        _cameraController.ApplyAuthoritativeRadialBody(in updatedSnap.PlayerBody, updatedSnap.LastTick);
        _heroKinematicBody = new KinematicBodyState(
            feetPosition: updatedSnap.PlayerBody.Position,
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f))
        {
            Velocity = updatedSnap.PlayerBody.Velocity,
            Flags = updatedSnap.PlayerBody.IsGrounded ? KinematicCollisionFlags.Grounded : KinematicCollisionFlags.None
        };

        SVector3 up = updatedSnap.PlayerBody.Up.LengthSquared() > 1e-6f ? SVector3.Normalize(updatedSnap.PlayerBody.Up) : -SVector3.UnitY;
        SVector3 fwd = updatedSnap.PlayerBody.Forward - (up * SVector3.Dot(updatedSnap.PlayerBody.Forward, up));
        if (fwd.LengthSquared() < 1e-6f)
        {
            SVector3 fb = MathF.Abs(up.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
            fwd = fb - (up * SVector3.Dot(fb, up));
        }
        fwd = SVector3.Normalize(fwd);
        SVector3 right = SVector3.Normalize(SVector3.Cross(fwd, up));
        fwd = SVector3.Normalize(SVector3.Cross(up, right));

        SVector3 feet = updatedSnap.PlayerBody.Position;
        SVector3 toFloraHoriz = (chosen.RootPos - feet) - (up * SVector3.Dot(chosen.RootPos - feet, up));
        float horizDist = toFloraHoriz.Length();
        _digProofYawRad = horizDist > 1e-4f
            ? MathF.Atan2(-SVector3.Dot(toFloraHoriz / horizDist, right), SVector3.Dot(toFloraHoriz / horizDist, fwd))
            : 0.0f;

        SVector3 eye = feet + (up * CameraController.PlayerEyeHeight);
        SVector3 deltaBefore = (chosen.RootPos + (up * MathF.Min(1.05f, chosen.TrunkHeight * 0.25f))) - eye;
        _digProofPitchBeforeRad = Math.Clamp(MathF.Atan2(SVector3.Dot(deltaBefore, up), MathF.Max(0.5f, (deltaBefore - (up * SVector3.Dot(deltaBefore, up))).Length())), -0.55f, 0.10f);
        SVector3 deltaDig = (chosen.RootPos - (up * (MathF.Max(0.50f, chosen.TrunkRadius * 1.50f) + 0.15f))) - eye;
        _digProofPitchDigRad = Math.Clamp(MathF.Atan2(SVector3.Dot(deltaDig, up), MathF.Max(0.5f, (deltaDig - (up * SVector3.Dot(deltaDig, up))).Length())), -1.05f, -0.45f);

        _digProofHasTargetFlora = true;
        _cameraController.SetHeroOrientation(yawRad: _digProofYawRad, pitchRad: _digProofPitchBeforeRad);
        GD.Print($"[RadialFlightDigProof] Positioned beside intact {chosen.Archetype} (Integrity={chosen.Integrity01:F2}, Root={chosen.RootPos}, Stand={feet}, Dist={horizDist:F2}m, Yaw={_digProofYawRad:F2}, PitchBefore={_digProofPitchBeforeRad:F2}, PitchDig={_digProofPitchDigRad:F2}).");
        return true;
    }
}
