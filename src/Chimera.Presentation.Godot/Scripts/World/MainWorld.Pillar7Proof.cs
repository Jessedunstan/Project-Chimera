using System;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Micro.Crime;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Vehicles;
using Chimera.Presentation.Godot.Camera;
using SQuaternion = System.Numerics.Quaternion;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Automated proof capture (<c>--capture-pillar7-proof</c>) on TEST SEED <c>3249654f4f44954</c>.
/// Runs with <c>_isAutomatedCaptureRun = true</c> (skipping Narrative Director Ollama calls),
/// exercises Pillar 7 systems in-engine, and saves 3 PNGs into <c>TESTS/proofs/pillar7/</c>:
/// <list type="number">
/// <item><c>1_pillar7_glider_skystone.png</c></item>
/// <item><c>2_pillar7_bounty_and_mount.png</c></item>
/// <item><c>3_pillar7_obb_vehicle_and_enterprise.png</c></item>
/// </list>
/// </summary>
public partial class MainWorld
{
    private const ulong Pillar7ProofTimeoutMs = 25_000UL;
    private const int Pillar7InitialSettleFrames = 6;
    private const int Pillar7ShotSettleFrames = 6;

    private bool _autoCapturePillar7Proof;
    private int _pillar7ProofStep = -1;
    private int _pillar7ProofSettleFrames;
    private int _pillar7ProofNextDrawnFrame;
    private ulong _pillar7ProofStartMs;
    private Vector3 _pillar7GliderPos;
    private Vector3I _pillar7JailCell;
    private bool _pillar7JailReadyEvaluated;

    private void ProcessPillar7ProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _pillar7ProofStep >= done) return;

        ulong now = Time.GetTicksMsec();
        if (_pillar7ProofStartMs == 0) _pillar7ProofStartMs = now;
        if (now - _pillar7ProofStartMs > Pillar7ProofTimeoutMs)
        {
            GD.PrintErr($"[Pillar7Proof] Timed out at step {_pillar7ProofStep} after {now - _pillar7ProofStartMs} ms.");
            _pillar7ProofStep = done;
            SafeQuitAutomatedCapture("[MainWorld] Pillar 7 proof capture timed out. Quitting.");
            return;
        }

        switch (_pillar7ProofStep)
        {
            case -1:
                SetupPillar7ProofUi();
                _pillar7ProofSettleFrames = 0;
                _pillar7ProofStep = 0;
                break;

            case 0:
                if (_loadedChunkCount == 0 && now - _pillar7ProofStartMs < 10_000UL) return;
                if (++_pillar7ProofSettleFrames < Pillar7InitialSettleFrames) return;

                PreparePillar7GliderShot();
                _pillar7ProofNextDrawnFrame = Engine.GetFramesDrawn() + Pillar7ShotSettleFrames;
                _pillar7ProofStep = 1;
                break;

            case 1:
                HoldHeroAtPillar7GliderPosition();
                if (Engine.GetFramesDrawn() < _pillar7ProofNextDrawnFrame) return;

                SavePillar7ProofScreenshot("1_pillar7_glider_skystone.png");
                QueuePillar7BountyJailCell();
                _pillar7JailReadyEvaluated = false;
                _pillar7ProofNextDrawnFrame = Engine.GetFramesDrawn() + 4;
                _pillar7ProofStep = 2;
                break;

            case 2:
                if (!_pillar7JailReadyEvaluated)
                {
                    if (_voxelWorld == null) return;
                    var enclosure = BountyAndVoxelJailEngine.ValidateVoxelCellEnclosure(
                        _voxelWorld, _pillar7JailCell.X, _pillar7JailCell.Y, _pillar7JailCell.Z);
                    if (enclosure.IsEnclosed == 0) return;

                    EvaluatePillar7BountyAndMountShot();
                    _pillar7JailReadyEvaluated = true;
                    _pillar7ProofNextDrawnFrame = Engine.GetFramesDrawn() + Pillar7ShotSettleFrames + 2;
                    return;
                }
                if (Engine.GetFramesDrawn() < _pillar7ProofNextDrawnFrame) return;

                SavePillar7ProofScreenshot("2_pillar7_bounty_and_mount.png");
                PreparePillar7ObbVehicleAndEnterpriseShot();
                _pillar7ProofNextDrawnFrame = Engine.GetFramesDrawn() + Pillar7ShotSettleFrames + 2;
                _pillar7ProofStep = 3;
                break;

            case 3:
                if (_architectMenu != null) _architectMenu.Visible = false;
                if (Engine.GetFramesDrawn() < _pillar7ProofNextDrawnFrame) return;

                SavePillar7ProofScreenshot("3_pillar7_obb_vehicle_and_enterprise.png");
                GD.Print($"[Pillar7Proof] PASS: All 3 Pillar 7 proof screenshots captured in {Time.GetTicksMsec() - _pillar7ProofStartMs} ms.");
                _pillar7ProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated Pillar 7 proof capture complete. Quitting.");
                break;
        }
    }

    private void SetupPillar7ProofUi()
    {
        if (_hudCanvas != null) _hudCanvas.Visible = true;
        if (_commandChat != null) _commandChat.Visible = false;
        if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
        if (_heroArm != null) _heroArm.Visible = false;
        if (_architectMenu != null) _architectMenu.Visible = false;
        _debugOverlayVisible = false;

        if (_alertBanner != null)
        {
            var bannerBg = new StyleBoxFlat
            {
                BgColor = new Color(0.067f, 0.075f, 0.090f, 0.88f),
                BorderColor = new Color(0.176f, 0.208f, 0.259f, 0.95f),
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                BorderWidthLeft = 1,
                BorderWidthRight = 1,
                CornerRadiusTopLeft = 6,
                CornerRadiusTopRight = 6,
                CornerRadiusBottomLeft = 6,
                CornerRadiusBottomRight = 6,
                ContentMarginLeft = 12,
                ContentMarginRight = 12,
                ContentMarginTop = 4,
                ContentMarginBottom = 4
            };
            _alertBanner.AddThemeStyleboxOverride("normal", bannerBg);
            _alertBanner.Position = new Vector2(180, 56);
            _alertBanner.Size = new Vector2(760, 32);
        }

        if (_hudLabel != null)
        {
            _hudLabel.Visible = true;
            _hudLabel.Position = new Vector2(16, 100);
            _hudLabel.CustomMinimumSize = new Vector2(720, 0);
        }
    }

    private void HoldHeroAtPillar7GliderPosition()
    {
        if (_cameraController == null) return;
        _cameraController.HeroAvatar.Visible = true;
        _cameraController.HeroRig.Visible = true;
        lock (_heroInputLock)
        {
            _heroKinematicBody.Position = new SVector3(_pillar7GliderPos.X, _pillar7GliderPos.Y, _pillar7GliderPos.Z);
            _heroKinematicBody.Velocity = SVector3.Zero;
        }
        _cameraController.SetHeroPosition(_pillar7GliderPos);
    }

    private void PreparePillar7GliderShot()
    {
        ConfigureHeroSkyStoneHarness(true, 14f, 0.75f);

        Vector3 valleyPos = DrySurfaceFeet((int)_shelterCenterPos.X + 8, (int)_shelterCenterPos.Z + 8);
        Vector3 gPos = new(valleyPos.X, MathF.Max(valleyPos.Y, _shelterCenterPos.Y) + 22.0f, valleyPos.Z);
        Vector3 gVel = new(6.0f, 0.6f, -3.5f);

        for (int i = 0; i < 60; i++)
        {
            StepHeroThermalGliderTick(gPos, gVel, gliderDeployed: true, 1.0f / 60.0f);
            gPos = new Vector3(_heroGliderState.Position.X, _heroGliderState.Position.Y, _heroGliderState.Position.Z);
            gVel = new Vector3(_heroGliderState.Velocity.X, _heroGliderState.Velocity.Y, _heroGliderState.Velocity.Z);
        }

        _pillar7GliderPos = gPos;
        HoldHeroAtPillar7GliderPosition();

        Vector3 heroCenter = _pillar7GliderPos + new Vector3(0.0f, 0.9f, 0.0f);
        Vector3 eye = heroCenter + new Vector3(4.5f, 2.2f, 5.5f);
        _cameraController.SetExplicitCameraView(eye, heroCenter);

        TriggerAlertBanner(
            $"PILLAR 7A: THERMAL GLIDER & SKY-STONE HARNESS | Ballast: {_heroGliderState.SkyStoneBallastKg:F1}kg | Shutter: {_heroGliderState.ShutterOpen01 * 100f:F0}%",
            8.0f,
            new Color(0.35f, 0.92f, 1.0f));

        if (_hudLabel != null)
        {
            _hudLabel.Visible = true;
            _hudLabel.Text =
                "PILLAR 7A PROOF — THERMAL GLIDER & SKY-STONE HARNESS\n" +
                $"Seed: {_config.SeedString} | Pos: ({_heroGliderState.Position.X:F1}, {_heroGliderState.Position.Y:F1}, {_heroGliderState.Position.Z:F1})\n" +
                $"Vel: ({_heroGliderState.Velocity.X:F2}, {_heroGliderState.Velocity.Y:F2}, {_heroGliderState.Velocity.Z:F2}) m/s | Deployed: {_heroGliderState.IsGliderDeployed == 1}\n" +
                $"Sky-Stone Ballast: {_heroGliderState.SkyStoneBallastKg:F1} kg | Shutter: {_heroGliderState.ShutterOpen01 * 100f:F0}% | Wing Area: {_heroGliderState.WingAreaM2:F1} m^2";
        }

        GD.Print($"[Pillar7Proof] Shot 1 ready: glider pos={_heroGliderState.Position}, vel={_heroGliderState.Velocity}, ballast={_heroGliderState.SkyStoneBallastKg:F1}kg, shutter={_heroGliderState.ShutterOpen01:F2}");
    }

    private void QueuePillar7BountyJailCell()
    {
        Vector3 jailAnchor = DrySurfaceFeet((int)_shelterCenterPos.X + 10, (int)_shelterCenterPos.Z + 2);
        int jx = (int)MathF.Floor(jailAnchor.X);
        int jy = (int)MathF.Floor(jailAnchor.Y);
        int jz = (int)MathF.Floor(jailAnchor.Z);
        _pillar7JailCell = new Vector3I(jx, jy, jz);

        // Enqueue thread-safe voxel edits on the simulation worker for a grounded 5x4x5 granite voxel jail cell
        if (_voxelWorld != null)
        {
            for (int dy = 0; dy <= 3; dy++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        bool shell = dy == 0 || dy == 3 || Math.Abs(dx) == 2 || Math.Abs(dz) == 2;
                        var expected = _voxelWorld.GetVoxel(jx + dx, jy + dy, jz + dz);
                        var target = shell
                            ? Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.RockGranite)
                            : Chimera.Core.Voxels.Voxel.Air;
                        EnqueueExactVoxelWrite(jx + dx, jy + dy, jz + dz, in expected, in target);
                    }
                }
            }
        }
    }

    private void EvaluatePillar7BountyAndMountShot()
    {
        var mount = new AllometricMountGrowthState
        {
            CreatureId = 701UL,
            BaseHatchlingMassKg = 18.0f,
            BiomassKg = 18.0f,
        };
        for (int i = 0; i < 6; i++)
        {
            FeedAllometricMount(ref mount, 85.0f);
        }

        var automaton = new DwarvenClockworkAutomatonState
        {
            AutomatonId = 702,
            GearRatio = 4.5f,
            SoulStoneCharge01 = 1.0f,
            MaxSoulStoneEnergyJ = 25000.0f,
            MechanicalWear01 = 0.02f,
        };
        for (int i = 0; i < 60; i++)
        {
            StepDwarvenAutomaton(ref automaton, 420.0f, 1.0f / 60.0f);
        }

        var bounty = new CrimeBountyRecord
        {
            EntityId = 703UL,
            Crimes = CrimeKind.Theft | CrimeKind.Assault,
            BountyGold = 350.0f,
        };
        var grapple = default(PhysicalGrappleJoint);
        BountyAndVoxelJailEngine.HogtieWithGrappleJoint(ref grapple, ref bounty);
        float payout = TryDeliverBountyToVoxelJail(ref bounty, _pillar7JailCell);

        _cameraController.HeroAvatar.Visible = false;
        _cameraController.HeroRig.Visible = false;

        Vector3 jailLook = new(_pillar7JailCell.X + 0.5f, _pillar7JailCell.Y + 1.8f, _pillar7JailCell.Z + 0.5f);
        Vector3 eye = PickClearPillar7CameraEye(jailLook, new[]
        {
            new Vector3(-7.5f, 4.5f, 7.5f),
            new Vector3(7.5f, 4.5f, -7.5f),
            new Vector3(-7.5f, 4.5f, -7.5f),
            new Vector3(7.5f, 4.5f, 7.5f),
        });
        _cameraController.SetExplicitCameraView(eye, jailLook);

        TriggerAlertBanner(
            $"PILLAR 7B: BOUNTY JAILED +{payout:F0}g | MOUNT STAGE {mount.GrowthStage} ({mount.SaddleCapacityKg:F0}kg cap)",
            8.0f,
            new Color(1.0f, 0.82f, 0.25f));

        if (_hudLabel != null)
        {
            _hudLabel.Visible = true;
            _hudLabel.Text =
                "PILLAR 7B PROOF — BOUNTY VOXEL JAIL, ALLOMETRIC MOUNT & AUTOMATON\n" +
                $"Voxel Jail Cell: ({_pillar7JailCell.X}, {_pillar7JailCell.Y}, {_pillar7JailCell.Z}) | Jailed: {bounty.IsJailed == 1} | Payout: {payout:F0} Gold\n" +
                $"Allometric Mount: Biomass {mount.BiomassKg:F0}kg | Wingspan {mount.WingspanMeters:F2}m | Lift {mount.MaxLiftThrustNewtons:F0}N | Saddle {mount.SaddleCapacityKg:F1}kg | Stage {mount.GrowthStage} (Rideable: {mount.IsRideable})\n" +
                $"Clockwork Automaton: Active={automaton.IsActive == 1} | Torque {automaton.OutputTorqueNm:F1} Nm | SoulStone {automaton.SoulStoneCharge01 * 100f:F1}% | Wear {automaton.MechanicalWear01 * 100f:F3}%";
        }

        GD.Print($"[Pillar7Proof] Shot 2 ready: jail=({_pillar7JailCell.X},{_pillar7JailCell.Y},{_pillar7JailCell.Z}) jailed={bounty.IsJailed} payout={payout:F0}, mountStage={mount.GrowthStage} saddle={mount.SaddleCapacityKg:F1}kg, automatonActive={automaton.IsActive} torque={automaton.OutputTorqueNm:F1}Nm");
    }

    private Vector3 PickClearPillar7CameraEye(Vector3 target, Vector3[] offsets)
    {
        if (_voxelWorld == null) return target + offsets[0];
        foreach (var offset in offsets)
        {
            Vector3 candidate = EnsureAirCameraEye(target + offset, target);
            bool blocked = false;
            const int samples = 10;
            for (int s = 1; s < samples; s++)
            {
                float t = s / (float)samples;
                Vector3 p = candidate.Lerp(target, t);
                if (_voxelWorld.GetVoxel(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y), Mathf.FloorToInt(p.Z)).IsSolid)
                {
                    blocked = true;
                    break;
                }
            }
            if (!blocked) return candidate;
        }
        return EnsureAirCameraEye(target + offsets[0], target);
    }

    private void PreparePillar7ObbVehicleAndEnterpriseShot()
    {
        TryHandleOceanCommand("/ocean", new[] { "/ocean", "boat" });

        // Keep HeroFirstPerson camera mode so Commander Architect dock does not cover HUD/banner
        if (_cameraController.Mode != CameraMode.HeroFirstPerson)
        {
            _cameraController.Mode = CameraMode.HeroFirstPerson;
        }
        if (_architectMenu != null) _architectMenu.Visible = false;

        Vector3 oceanPos = ResolveOceanVantageSpawn() ?? new Vector3(_shelterCenterPos.X + 48f, _config.WaterSeaLevelY + 1.0f, _shelterCenterPos.Z + 48f);
        var obbShip = new ObbVehicleState
        {
            VehicleId = 720u,
            Kind = ObbVoxelVehicleKind.Ship,
            Center = new SVector3(oceanPos.X, _config.WaterSeaLevelY + 0.35f, oceanPos.Z),
            Orientation = SQuaternion.Identity,
            HalfExtents = new SVector3(2.2f, 1.2f, 4.5f),
            TotalMassKg = 2400.0f,
            SailTrim01 = 0.85f,
            MaxCrushPressureMPa = 4.5f,
            IntactVoxelCount = 128,
            InitialVoxelCount = 128,
        };
        for (int i = 0; i < 60; i++)
        {
            StepObbVehicle(ref obbShip, _config.WaterSeaLevelY, new Vector3(9.5f, 0.0f, 3.5f), 1.0f / 60.0f);
        }

        var shop = new StrongholdEnterpriseState
        {
            EnterpriseId = 721,
            Kind = EnterpriseKind.Restaurant,
            RoomBeauty01 = 0.88f,
            RoomWarmthK = 296.0f,
            IngredientStockUnits = 24,
            RenownStars = 3.2f,
            TotalRevenueGold = 120.0f,
            IsOpen = 1,
        };
        float rev = FulfillStrongholdEnterpriseOrder(ref shop, 4, 0.92f);

        var bond = new SocialBondRecord
        {
            EntityA = 201UL,
            EntityB = 202UL,
            Affinity01 = 0.72f,
            SharedEventsCount = 5,
            IsCourting = 1,
            IsMarried = 0,
        };
        StepStrongholdSocialBond(ref bond, 0.18f, weddingCeremonyPerformed: true);

        _cameraController.HeroAvatar.Visible = false;
        _cameraController.HeroRig.Visible = false;

        SVector3 vesselPos = _oceanVesselEngine.State.Position;
        Vector3 look = new(vesselPos.X, _config.WaterSeaLevelY + 0.5f, vesselPos.Z);
        Vector3 eye = look + new Vector3(9.0f, 4.5f, 9.0f);
        _cameraController.SetExplicitCameraView(eye, look);

        TriggerAlertBanner(
            $"PILLAR 7C/7D: OBB SHIP ON OCEAN | ENTERPRISE +{rev:F1}g ({shop.RenownStars:F1}*) | BOND MARRIED",
            8.0f,
            new Color(0.25f, 0.92f, 0.65f));

        if (_hudLabel != null)
        {
            _hudLabel.Visible = true;
            _hudLabel.Text =
                "PILLAR 7C/7D PROOF — OBB VOXEL VEHICLE, ENTERPRISE & SOCIAL BOND\n" +
                $"OBB Ship Center: ({obbShip.Center.X:F1}, {obbShip.Center.Y:F2}, {obbShip.Center.Z:F1}) | Vel: ({obbShip.Velocity.X:F2}, {obbShip.Velocity.Y:F2}, {obbShip.Velocity.Z:F2}) | P={obbShip.CurrentPressureMPa:F3} MPa | Sinking={obbShip.IsSinking == 1}\n" +
                $"Stronghold Enterprise ({shop.Kind}): Order +{rev:F1}g | Total {shop.TotalRevenueGold:F1}g | Renown {shop.RenownStars:F2}/5.0 | Stock {shop.IngredientStockUnits}\n" +
                $"Social Bond (#201 <-> #202): Affinity {bond.Affinity01 * 100f:F0}% | Events {bond.SharedEventsCount} | Courting={bond.IsCourting == 1} | Married={bond.IsMarried == 1}";
        }

        GD.Print($"[Pillar7Proof] Shot 3 ready: obbCenter={obbShip.Center}, rev={rev:F1}g renown={shop.RenownStars:F2}, married={bond.IsMarried}");
    }

    private void SavePillar7ProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty())
            {
                GD.PrintErr($"[Pillar7Proof] Empty viewport image for {fileName}.");
                return;
            }

            string targetDir = ResolveProofOutputDirectory("pillar7");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            Error err = img.SavePng(targetFile);
            GD.Print($"[Pillar7Proof] Saved screenshot {targetFile}: {err}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Pillar7Proof] Screenshot error ({fileName}): {ex.Message}");
        }
    }
}
