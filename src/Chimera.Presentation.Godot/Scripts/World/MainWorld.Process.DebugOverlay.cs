using System;
using System.IO;
using System.Text.Json;
using Godot;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Navigation;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.UI;
using Chimera.Staging.MagicSliders;
using Chimera.Staging.ProceduralMagicSliders;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for the F3 debug overlay text, Software-for-One telemetry, and Walkability slice overlay.
/// </summary>
public partial class MainWorld
{
    private const int WalkabilitySliceCells = 48;
    private const int WalkabilityDisplayPx = 192; // 48 * 4 (multiple of 8)
    private const ulong DebugOverlayRefreshIntervalMs = 170; // <= 6 Hz text & walkability refresh

    private PanelContainer? _walkabilityOverlayPanel;
    private TextureRect? _walkabilityTextureRect;
    private Label? _walkabilityLegendLabel;
    private readonly byte[] _walkabilityRgbaBuffer = new byte[WalkabilitySliceCells * WalkabilitySliceCells * 4];
    private global::Godot.Image? _walkabilityImage;
    private ImageTexture? _walkabilityTexture;
    private WalkabilitySliceSummary _lastWalkabilitySummary;
    private int _lastWalkabilityHeroX = int.MinValue;
    private int _lastWalkabilityHeroY = int.MinValue;
    private int _lastWalkabilityHeroZ = int.MinValue;
    private ulong _lastWalkabilityRefreshTick;
    private ulong _lastDebugOverlayRefreshMs;
    private bool _wasDebugOverlayVisible;
    private readonly System.Text.StringBuilder _debugHotbarSb = new(512);
    private string? _cachedStudioRadarStage;

    /// <summary>Creates the 8px-grid Walkability Debug Overlay widget inside the HUD CanvasLayer (hidden until F3).</summary>
    private void SetupWalkabilityOverlay(CanvasLayer canvas)
    {
        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.067f, 0.075f, 0.090f, 0.90f), // #111317
            BorderColor = new Color(0.176f, 0.208f, 0.259f, 1.0f), // #2D3542
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 16,
            ContentMarginBottom = 16
        };

        _walkabilityOverlayPanel = new PanelContainer
        {
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -(WalkabilityDisplayPx + 48),
            OffsetRight = -16,
            OffsetTop = 240,
            OffsetBottom = 240 + WalkabilityDisplayPx + 80,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _walkabilityOverlayPanel.AddThemeStyleboxOverride("panel", panelStyle);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 8);
        _walkabilityOverlayPanel.AddChild(vbox);

        var title = new Label
        {
            Text = "WALKABILITY SLICE [F3]"
        };
        title.AddThemeFontSizeOverride("font_size", 12);
        title.AddThemeColorOverride("font_color", new Color(0.929f, 0.937f, 0.949f)); // #EDEFF2
        vbox.AddChild(title);

        _walkabilityImage = global::Godot.Image.CreateEmpty(WalkabilitySliceCells, WalkabilitySliceCells, false, global::Godot.Image.Format.Rgba8);
        _walkabilityTexture = ImageTexture.CreateFromImage(_walkabilityImage);
        _walkabilityTextureRect = new TextureRect
        {
            Texture = _walkabilityTexture,
            CustomMinimumSize = new Vector2(WalkabilityDisplayPx, WalkabilityDisplayPx),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        vbox.AddChild(_walkabilityTextureRect);

        _walkabilityLegendLabel = new Label
        {
            Text = "Green: Passable | Red: Blocked"
        };
        _walkabilityLegendLabel.AddThemeFontSizeOverride("font_size", 11);
        _walkabilityLegendLabel.AddThemeColorOverride("font_color", new Color(0.604f, 0.643f, 0.698f)); // #9AA4B2
        vbox.AddChild(_walkabilityLegendLabel);

        canvas.AddChild(_walkabilityOverlayPanel);
    }

    /// <summary>Evaluates the 2D walkability slice around the hero and updates the GPU texture when needed.</summary>
    private void UpdateWalkabilityOverlay(bool forceRefresh = false)
    {
        if (_voxelWorld == null || _cameraController == null) return;

        int heroX = (int)MathF.Floor(_cameraController.HeroPosition.X);
        int heroFloorY = (int)MathF.Floor(_cameraController.HeroPosition.Y) - 1;
        int heroZ = (int)MathF.Floor(_cameraController.HeroPosition.Z);
        ulong curTick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;

        bool moved = heroX != _lastWalkabilityHeroX || heroFloorY != _lastWalkabilityHeroY || heroZ != _lastWalkabilityHeroZ;
        if (!forceRefresh && !moved && (curTick - _lastWalkabilityRefreshTick) < 30)
        {
            return;
        }

        _lastWalkabilityHeroX = heroX;
        _lastWalkabilityHeroY = heroFloorY;
        _lastWalkabilityHeroZ = heroZ;
        _lastWalkabilityRefreshTick = curTick;

        _lastWalkabilitySummary = WalkabilitySliceExporter.ExportSliceRgba(
            _voxelWorld,
            heroX,
            heroFloorY,
            heroZ,
            WalkabilitySliceCells,
            WalkabilitySliceCells,
            _walkabilityRgbaBuffer,
            verticalSearchRadius: 2);

        if (_walkabilityImage != null && _walkabilityTexture != null)
        {
            _walkabilityImage.SetData(WalkabilitySliceCells, WalkabilitySliceCells, false, global::Godot.Image.Format.Rgba8, _walkabilityRgbaBuffer);
            _walkabilityTexture.Update(_walkabilityImage);
        }

        if (_walkabilityLegendLabel != null)
        {
            string centerTag = _lastWalkabilitySummary.CenterPassable ? "CENTER OK" : "CENTER TRAPPED";
            _walkabilityLegendLabel.Text = $"Passable: {_lastWalkabilitySummary.PassableCells}/{_lastWalkabilitySummary.TotalCells} | {centerTag}";
            _walkabilityLegendLabel.AddThemeColorOverride(
                "font_color",
                _lastWalkabilitySummary.CenterPassable
                    ? new Color(0.247f, 0.639f, 0.486f) // #3FA37C
                    : new Color(0.851f, 0.325f, 0.310f)); // #D9534F
        }
    }

    private string GetStudioRadarStageCached()
    {
        if (_cachedStudioRadarStage != null) return _cachedStudioRadarStage;
        try
        {
            string globalRes = ProjectSettings.GlobalizePath("res://");
            string radarPath = Path.GetFullPath(Path.Combine(globalRes, "../../docs/STUDIO_RADAR.json"));
            if (File.Exists(radarPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(radarPath));
                if (doc.RootElement.TryGetProperty("stage", out var stageEl))
                {
                    _cachedStudioRadarStage = stageEl.GetString() ?? "UNKNOWN";
                    return _cachedStudioRadarStage;
                }
            }
        }
        catch
        {
        }
        _cachedStudioRadarStage = "UNAVAILABLE";
        return _cachedStudioRadarStage;
    }

    /// <summary>Builds the F3 debug overlay text.</summary>
    private void UpdateDebugOverlay(string activeName, StrikerGeometry activeStriker, float condPct, float pristineSharpness, float massPct, float pristineMass)
    {
        if (_walkabilityOverlayPanel != null && _walkabilityOverlayPanel.Visible != _debugOverlayVisible)
        {
            _walkabilityOverlayPanel.Visible = _debugOverlayVisible;
        }

        if (!_debugOverlayVisible || _hudLabel == null || _snapshotBuffer == null)
        {
            _wasDebugOverlayVisible = false;
            return;
        }

        ulong nowMs = Time.GetTicksMsec();
        if (_wasDebugOverlayVisible && (nowMs - _lastDebugOverlayRefreshMs) < DebugOverlayRefreshIntervalMs)
        {
            return;
        }
        _wasDebugOverlayVisible = true;
        _lastDebugOverlayRefreshMs = nowMs;

        if (_walkabilityOverlayPanel != null && _walkabilityOverlayPanel.Visible)
        {
            UpdateWalkabilityOverlay();
        }
        if (true)
        {
            int fps = (int)Engine.GetFramesPerSecond();
            string modeStr = _cameraController != null ? _cameraController.Mode.ToString() : "N/A";
            var env = _snapshotBuffer.Current.Environment;

            string hazardStatus = env.LethalCrushingRainActive
                ? "LETHAL DOWNPOUR (>15,000 N CRUSH)"
                : _hazardCycle != null ? _hazardCycle.CurrentPhase.ToString() : "N/A";

            string lockStatus = _hazardCycle != null && _hazardCycle.SheltersLocked
                ? "LOCKED / SEALED"
                : "OPEN";

            int occupants = _surfaceDen != null ? _surfaceDen.Occupants.Count : 0;
            int maxCap = _surfaceDen != null ? _surfaceDen.MaxCapacity : 0;

            string predState = _agentStates != null && _agentStates.Length > 0 ? _agentStates[0].ToString() : "N/A";
            string prey1State = _agentStates != null && _agentStates.Length > 1 ? _agentStates[1].ToString() : "N/A";
            string prey2State = _agentStates != null && _agentStates.Length > 2 ? _agentStates[2].ToString() : "N/A";
            string scavState = _agentStates != null && _agentStates.Length > 3 ? _agentStates[3].ToString() : "N/A";
            string colonistBreak = _colonistMental != null && _colonistMental.IsInMentalBreak
                ? _colonistMental.CurrentDirective.Kind.ToString()
                : "None";

            var currentSnap = _snapshotBuffer?.Current;
            var subState = currentSnap?.HeroSubmersionState ?? default;
            string fluidStr = subState.IsInMagma
                ? (subState.IsSubmerged ? $" [MAGMA DROWN! Burn: {subState.BurnDamageAccumulator:F0}]" : $" [MAGMA! Burn: {subState.BurnDamageAccumulator:F0}]")
                : subState.IsDrowning
                    ? $" [DROWNING! Dmg: {subState.DrowningDamageAccumulator:F0}]"
                    : subState.IsSubmerged
                        ? $" [SUBMERGED (Breath: {subState.BreathRemainingSeconds:F1}s)]"
                        : subState.IsInFluid
                            ? " [SWIMMING]"
                            : "";

            int heroX = (int)MathF.Floor(_cameraController?.HeroPosition.X ?? 0);
            int heroY = (int)MathF.Floor(_cameraController?.HeroPosition.Y ?? 0);
            int heroZ = (int)MathF.Floor(_cameraController?.HeroPosition.Z ?? 0);
            int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(heroX, heroZ) : 64;

            string zoneStr;
            if (heroY >= surfY)
            {
                zoneStr = $"Surface (Elev {heroY}m)";
            }
            else
            {
                int cavernSampleY = heroY + CavernRegionCarver.DefaultCavernDepthOffset;
                var cavernBiome = _cavernGen != null ? _cavernGen.GetCavernBiomeAtElevation(cavernSampleY) : DfCavernBiomeType.None;
                string biomeName = cavernBiome switch
                {
                    DfCavernBiomeType.SporeForest => "Cavern 1: Spore Forest",
                    DfCavernBiomeType.SunkenSea => $"Cavern 2: Sunken Sea [Predator: {_sunkenSeaPredator.State}] [Flow: {_sunkenSeaHydraulics.ActiveRegime}, {_sunkenSeaHydraulics.AccumulatedFloorSiltKg:F0}kg Silt]",
                    DfCavernBiomeType.AdamantineAbyss => "Cavern 3: Adamantine Abyss",
                    _ => cavernSampleY <= 15 ? "The Magma Sea" : "Deep Crust"
                };
                zoneStr = $"Subterranean [{biomeName}] ({surfY - heroY}m depth, Y={heroY})";
            }

            string sprintStr = Input.IsKeyPressed(Key.Shift) ? " [SPRINT]" : "";
            string heroKinematics = _cameraController != null
                ? $"Hero: Pos ({_cameraController.HeroPosition.X:F1}, {_cameraController.HeroPosition.Y:F1}, {_cameraController.HeroPosition.Z:F1}) | Zone: {zoneStr} | Vel: ({_cameraController.HeroVelocity.X:F1}, {_cameraController.HeroVelocity.Y:F1}, {_cameraController.HeroVelocity.Z:F1}){sprintStr}{fluidStr} | Grounded: {_cameraController.IsGrounded} | Sim Authority: 60Hz Core"
                : "Hero: N/A";

            string hotbarStr;
            string strikerTelemetry;

            UpdateDebugHotbarTelemetry(activeName, activeStriker, condPct, pristineSharpness, massPct, pristineMass, out hotbarStr, out strikerTelemetry);

            string weatherDesc = ((DfPrecipitationType)env.PrecipitationType).ToString();
            ref var oroCell = ref _orographicWeatherEngine.GetCell(8, 2, 8);
            string weatherTelemetry = $"Weather: {weatherDesc} (Intensity: {env.RainIntensity * 100:F0}%, Film: {env.SurfaceAccumulationMm:F1}mm) | Orographic: {oroCell.Phenomenon} ({oroCell.TemperatureCelsius:F1}°C, Rain: {oroCell.PrecipitationRateMmHr:F1} mm/hr, Cloud: {oroCell.CloudDensity * 100:F0}%, Wind: {oroCell.WindVelocity.X:F1} m/s) [/weather in chat]";

            var airshipSnap = LatestCoopAirshipAndGateSnapshot;
            string airshipGateLine = airshipSnap != null && airshipSnap.Initialized
                ? $"Airship Crew & Gate Sync: Boarded={airshipSnap.AirshipControl.BoardedCrewCount} | Manned={airshipSnap.AirshipControl.MannedStationCount}/{airshipSnap.StationCount} | Center=({airshipSnap.DeckTransform.WorldCenter.X:F1},{airshipSnap.DeckTransform.WorldCenter.Y:F1},{airshipSnap.DeckTransform.WorldCenter.Z:F1}) | Sail={airshipSnap.AirshipControl.SailTrim01:F2} | Broadside={airshipSnap.AirshipControl.BroadsideReadyRatio01:P0} | Caravan={airshipSnap.CaravanSync.TotalLocalMassKg:F0}kg (Settled:{airshipSnap.CaravanSync.SettledInboundCount}, Dup:{airshipSnap.CaravanSync.RejectedDuplicateCount})"
                : "Airship Crew & Gate Sync: Offline";

            var beaconSnap = LatestSkyMirrorBeaconSnapshot;
            string skyMirrorBeaconLine = "Sky Mirror Beacon: Offline";
            if (beaconSnap != null && beaconSnap.Initialized)
            {
                int lockedCount = 0;
                float skySnr = 0f;
                float skyPll = 0f;
                for (int r = 0; r < beaconSnap.ReceiverCount; r++)
                {
                    ref readonly var rx = ref beaconSnap.Receivers[r];
                    if (rx.IsLocked) lockedCount++;
                    if (rx.ReceiverId == SkyshipReceiverId)
                    {
                        skySnr = rx.SnrDb;
                        skyPll = rx.PhaseLockQuality01;
                    }
                }
                skyMirrorBeaconLine = $"Sky Mirror Beacon: Beacons={beaconSnap.BeaconCount} | Locked={lockedCount}/{beaconSnap.ReceiverCount} | Skyship Clarity={skySnr:F1} | Bind={skyPll:F2} [/skymirror]";
            }

            var seismicSnap = LatestTectonicSeismicSnapshot;
            string tectonicSeismicLine = seismicSnap != null
                ? $"Earth-Pulse Loom: Active={seismicSnap.ActiveCellCount} | PeakAmp={seismicSnap.PeakWaveAmplitude:F3}m | PeakShear={seismicSnap.PeakShearStressPa / 1_000_000.0f:F2} | PeakAccel={seismicSnap.PeakGroundAccelerationMs2:F2} m/s² | Tremors={seismicSnap.TotalTremorEvents} (Scale {seismicSnap.MaxMagnitudeMw:F1}) | CaveIns={seismicSnap.TotalCaveInsTriggered} [/earthloom]"
                : "Earth-Pulse Loom: Offline";

            var lodestoneMinecartRailSnap = LatestLodestoneMinecartRailSnapshot;
            string lodestoneMinecartRailLine = (lodestoneMinecartRailSnap != null && lodestoneMinecartRailSnap.Initialized)
                ? $"Lodestone Minecart Rail: Cars={lodestoneMinecartRailSnap.Summary.CarCount} (Coupled={lodestoneMinecartRailSnap.Summary.CoupledPairCount}) | Track={lodestoneMinecartRailSnap.Summary.TotalTrackLengthM:F1}m ({lodestoneMinecartRailSnap.Summary.PoweredNodeCount}/{lodestoneMinecartRailSnap.Summary.TrackNodeCount} warded) | LeadSpeed={lodestoneMinecartRailSnap.Summary.LeadCarSpeedMps:F2} m/s | MeanGap={lodestoneMinecartRailSnap.Summary.MeanLevitationGapMm:F1}mm | PeakCoupler={lodestoneMinecartRailSnap.Summary.PeakCouplerForceN:F0}N [/lodestonerail]"
                : "Lodestone Minecart Rail: Offline";

            var sonarSnap = LatestAbyssalSoundingHornSnapshot;
            string abyssalSonarLine = sonarSnap.Initialized
                ? $"Abyssal Sounding Horn: Submerged={(sonarSnap.Summary.IsEmitterSubmerged != 0 ? "Yes" : "No")} | Depth={sonarSnap.Summary.SubmersionDepthMeters:F1}m | Speed={sonarSnap.Summary.LocalSoundSpeedMps:F0} m/s | Echoes={sonarSnap.EchoCount} | Soundings={sonarSnap.Summary.ValidBathymetryCellCount}/1024 | Nearest={sonarSnap.Summary.MinDetectedRangeMeters:F1}m ({sonarSnap.Summary.NearestMaterialId}) [/soundinghorn]"
                : "Abyssal Sounding Horn: Offline";

            var turbineSnap = LatestMagmaVentPressureWheelSnapshot;
            string magmaVentPressureWheelsLine = (turbineSnap != null && turbineSnap.Initialized)
                ? $"Magma Vent Pressure Wheels: Active={turbineSnap.Summary.ActiveTurbineCount} | Draw={turbineSnap.Summary.TotalPowerOutputKw:F1} | PeakSpin={turbineSnap.Summary.PeakRotorRpm:F0} (Target={turbineSnap.GovernorTargetRpm:F0}) | PeakP={turbineSnap.Summary.PeakSteamPressureKpa:F0} kPa | Cond={turbineSnap.Summary.MeanCondenserTempK:F1} K | Trips={turbineSnap.Summary.OverspeedTripCount} [/ventwheel]"
                : "Magma Vent Pressure Wheels: Offline";

            var myceliumSnap = LatestSporeWhisperVineSnapshot;
            string myceliumTelegraphLine = (myceliumSnap != null && myceliumSnap.Initialized)
                ? $"Spore Whisper Vine: Nodes={myceliumSnap.Summary.ActiveNodeCount}/{myceliumSnap.Nodes.Length} | Pulses={myceliumSnap.Summary.ActiveWaveCount} | Moisture={myceliumSnap.Summary.MeanMoisture01:P0} | PeakPulse={myceliumSnap.Summary.PeakMembranePotentialMv:F1} | Sent={myceliumSnap.Summary.TotalImpulsesFired} | Heard={myceliumSnap.Summary.TotalImpulsesDelivered} [/whispervine]"
                : "Spore Whisper Vine: Offline";

            string cryoBrineLine = GetFrostLineBrineConduitsDebugLine();
            string singingQuartzResonatorLine = BuildSingingQuartzResonatorsDebugOverlayLine();
            string sootWardRuneLine = GetSootWardRunesDebugLine();
            string acousticCavernSonarLine = GetStoneEchoHornDebugLine();
            string frostRuneChillersLine = GetFrostRuneChillersDebugLine();
            string sporeLanternsLine = GetBioluminescentSporeLanternsDebugLine();
            string mhdBrinePumpsLine = GetLodestoneBrineSiphonsDebugLine();
            string baroWhistlesLine = GetBarometricCavernWhistlesDebugLine();
            string maglevLine = GetAetherLevitationAnchorDebugLine();
            string precipitatorLine = GetAlchemicalBrineCrystallizersDebugLine();
            string magnetocaloricLine = GetLodestoneChillWheelsDebugLine();
            string triboLine = GetFrictionRuneHarvestersDebugLine();
            string thermoacousticLine = GetResonantFrostChimesDebugLine();
            string piezoDamperLine = GetLodestonePillarWardsDebugLine();
            string mrArrestorLine = GetQuicksilverRuneGasketsDebugLine();
            string tbcLine = GetEmberBrineRuneCellsDebugLine();
            string magnetoPumpLine = GetSingingLodestonePumpsDebugLine();
            string superfluidHeatpipeLine = GetGlacialAetherConduitsDebugLine();
            string aetherStormSailsLine = GetAetherStormSailsDebugLine();
            string lodestoneHeatValvesLine = GetLodestoneHeatValvesDebugLine();
            string runicLeylineAccumulatorsLine = GetRunicLeylineAccumulatorsDebugLine();
            string astralTideChronometersLine = GetAstralTideChronometersDebugLine();
            string wyrmfireBellowsForgesLine = GetWyrmfireBellowsForgeDebugText();
            string starlightPrismaticBeaconsLine = GetStarlightPrismaticBeaconDebugText();
            string mithrilAqueductSiphonsLine = GetMithrilAqueductSiphonsDebugLine();
            string sylvanAmberResonatorsLine = GetSylvanAmberResonatorsDebugLine();
            string obsidianPrismGatesLine = GetObsidianPrismGatesDebugLine();
            string glacierBrineWaterwheelsLine = GetGlacierBrineWaterwheelsDebugLine();
            string basaltBellowsOrgansLine = BuildBasaltBellowsOrgansDebugLine();
            string moonstoneDewCondensersLine = BuildMoonstoneDewCondensersDebugLine();
            string cinderCrucibleKilnsLine = BuildCinderCrucibleKilnsDebugLine();
            string starIronAstrolabesLine = BuildStarIronAstrolabesDebugLine();
            string runestoneTideWeirsLine = BuildRunestoneTideWeirsDebugLine();
            string amberFumeAlembicsLine = BuildAmberFumeAlembicsDebugLine();
            string quicksilverPendulumClocksLine = BuildQuicksilverPendulumClocksDebugLine();
            string basaltSlagGranulatorsLine = BuildBasaltSlagGranulatorsDebugLine();
            string obsidianTuningMonolithsLine = BuildObsidianTuningMonolithsDebugLine();
            string mithrilBellowsPumpsLine = BuildMithrilBellowsPumpsDebugLine();
            string runeforgeSteamHammersLine = BuildRuneforgeSteamHammersDebugLine();
            string glacialBrineSluicesLine = BuildGlacialBrineSluicesDebugLine();
            string aetherKilnRetortsLine = BuildAetherKilnRetortsDebugLine();
            string basaltUpdraftVanesLine = BuildBasaltUpdraftVanesDebugLine();
        string magmaSiphonWheelsLine = BuildMagmaSiphonWheelsDebugLine();
            string runestoneResonanceBellsLine = BuildRunestoneResonanceBellsDebugLine();
            var toeField = currentSnap?.UnifiedFieldTelemetry ?? default;
            var heroSomatic = currentSnap?.HeroSomaticSummary ?? UnifiedSomaticState.CreateDefault();
            string toeFieldLine = $"World-Ether Field: Chunks={toeField.ActiveChunkCount} | H={toeField.TotalThermalEnthalpyJ:F0} J | Fluid={toeField.TotalFluidAndSiltMassKg:F0} kg | Trophic={toeField.TotalTrophicBiomassKg:F1} kg | CFL={toeField.CflSubstepsThisTick} ({toeField.AppliedCflSubstepDt * 1000f:F2}ms) | Mood01={heroSomatic.Mood01:F2}";

            string radarStage = GetStudioRadarStageCached();
            _hudLabel.Text =
                $"Software for One | SimTick: {_sfoLastWorkerTickMs:F2}ms (Worker GC Δ: {_sfoLastWorkerTickAllocBytes} B/tick) | Frame: {_sfoLastFrameMs:F2}ms ({fps} FPS) | Main GC Δ: {_sfoMainAllocBytesPerSec} B/s (G0:{_sfoGen0DeltaPerSec}, G2:{_sfoGen2DeltaPerSec})\n" +
                $"Radar: {radarStage} | Walkability: {_lastWalkabilitySummary.PassableCells}/{_lastWalkabilitySummary.TotalCells} ({(_lastWalkabilitySummary.CenterPassable ? "OK" : "BLOCKED")})\n" +
                $"Coprime (gcd=1): Torch[97s:{_coprimeAmbientScheduler.Torch.AudioPhase01:F2}/44s:{_coprimeAmbientScheduler.Torch.VisualPhase01:F2}] | Campfire[89s:{_coprimeAmbientScheduler.Campfire.AudioPhase01:F2}/37s:{_coprimeAmbientScheduler.Campfire.VisualPhase01:F2}] | Waterfall[103s:{_coprimeAmbientScheduler.Waterfall.AudioPhase01:F2}/53s:{_coprimeAmbientScheduler.Waterfall.VisualPhase01:F2}]\n" +
                $"Project Chimera — Infinite 3D Voxel Engine & Realized Ecosystem (Seed: {_config.SeedString} [0x{_config.Seed:X16}])\n" +
                $"FPS: {fps} | Camera: {modeStr} (Press [V] or [F5] to toggle) | Active Chunks: {_loadedChunkCount} (r={_config.RenderDistanceChunks})\n" +
                $"Greedy Quads: {_totalQuads:N0} | Triangles: {_totalTriangles:N0} | Z-Slice: {_currentSliceY:F0} (Q/E or Ctrl+Wheel) | Fog of War: {_fogOfWar.DiscoveredChunkCount}/{_loadedChunkCount} Chunks Discovered ({_fogOfWar.ActiveVoxelCount} LOS Voxels)\n" +
                $"{heroKinematics}\n" +
                $"{weatherTelemetry}\n" +
                $"Hazard Phase: {hazardStatus} | Rain Force: {_hazardCycle?.KineticCrushForceNewtons ?? 0:F0} N | Time to Lethal: {env.HazardTimeRemainingSeconds:F0}s\n" +
                $"Shelter Den Alpha: {lockStatus} ({occupants}/{maxCap} occupants)\n" +
                $"Cavern Lizards: Red Apex [{_redApexLizard.Behavior} (Bite: {_redApexLizard.JawBiteForceNewtons:F0}N, Latched: {_redApexLizard.IsBiteLatched == 1})] | Pink [{_pinkClimberLizard.Behavior} (Climb: {_pinkClimberLizard.IsWallClimbing == 1})] | {DescribeWhiteLizardForOverlay()} | Cyan Jet [{_cyanLizardJet.State} ({_cyanLizardJet.ChamberPressure:F2} MPa)]\n" +
                $"Timber Framing: Cantilever Beam [{_timberCrossBeam.BendingMomentNm:F0} N·m (SF: {_timberCrossBeam.SafetyFactor:F1})] | Arch Keystone [{_keystoneArchJoint.CompressionLoadNewtons:F0} N (SF: {_keystoneArchJoint.SafetyFactor:F1})]\n" +
                $"Mechanical Network: Pressure Plate [{(_entrancePressurePlate.IsTripped ? "TRIPPED" : "ARMED")} ({_entrancePressurePlate.CurrentLoadMassKg:F0}kg)] | Spike Trap [{(_perimeterSpikeTrap.IsTripped ? "DISCHARGED" : "ARMED")} ({_perimeterSpikeTrap.KineticSpringEnergyJoules:F0}J)]\n" +
                $"Spore Lighting: {_activeSporeEmitterCount} Active World Emitters | {_lastSporeIlluminanceLux:F2} Lux | RH: {_lastSporeHumidity * 100f:F0}% | Beer-Lambert Gradient\n" +
                $"Hero Integrity: {HeroHealthView().GetOverallHealthFraction() * 100f:F0}% (Pain: {HeroHealthView().Pain * 100f:F0}%, Syndromes: {_activeHeroSyndromeCount}, WorkMod: {GetHeroWorkSpeedMultiplier():F2}x) | Forgotten Beasts: {CountAliveBeasts()}/{_activeBeastCount} | Artifacts: {_craftedArtifactCount}\n" +
                $"Drawbridge: {_shelterDrawbridge.State} (BridgeCrush: {_shelterDrawbridge.AtomSmashCrushExecuted}) | Siege: Catapult [{(_catapultEngine.IsPrimed ? "PRIMED" : "WINDING")}] Ballista [{(_ballistaEngine.IsPrimed ? "PRIMED" : "WINDING")}]\n" +
                $"Construction Sites: {_constructionHudStatus} | {_builderCrewHudStatus}\n" +
                $"{_elvenHudStatus}\n" +
                $"Diplomacy & Trade: {_tradeDepotState.ActiveSeason} [{_tradeDepotState.CaravanStatus}] | Trees Felled: {_treesFelledCount} | Elven Friction: {_elvenDiplomaticFriction:F1}/100 {(_isAtWarWithElves ? "[WAR]" : "")}\n" +
                $"Anvil Runesmithing: Rune of Cleaving [{(_anvilInscription.IsCompleted == 1 ? "INSCRIBED" : $"{_anvilInscription.InscriptionProgressPct}%")}] (Sharpness: +{_anvilInscription.SharpnessBonus:F2}, Strikes: {_anvilInscription.StrikeCount}/4, Energy: {_anvilInscription.AccumulatedImpactEnergyJoules:F0}J)\n" +
                $"Minecart Switch: Turnout [{(_shelterTrackSwitch.CurrentDirection == TrackSwitchDirection.Straight ? "STRAIGHT" : "DIVERGENT")}] | Brake: {_shelterTrackSwitch.ActiveBraking} (Dissipated: {_shelterTrackSwitch.KineticEnergyDissipatedJoules:F0}J, Brake Shoe: {_shelterTrackSwitch.BrakeShoeTemperatureK:F1}K)\n" +
                $"Cable Hoist: Spool [{_shelterCableHoistState.ActiveCableLengthMeters:F1}m / {_shelterCableHoist.MaxCableLengthMeters:F0}m] | Tension: {_shelterCableHoistState.CableTensionNewtons:F0} N (Yield: {_shelterCableHoistTelemetry.TensionToYieldRatio * 100:F1}%) | Brake: {_shelterCableHoistState.BrakeState} | Speed: {_shelterCableHoistState.CurrentSpeedMps:F2} m/s\n" +
                $"Gear Assembly: Ratio {_shelterGearAssembly.GearRatio:F1}:1 | In: {_shelterGearAssembly.InputRpm:F0} RPM, {_shelterGearAssembly.InputTorqueNm:F0} N·m | Out: {_shelterGearAssembly.OutputRpm:F0} RPM, {_shelterGearAssembly.OutputTorqueNm:F1} N·m (Eff: {_shelterGearAssembly.MeshingEfficiency * 100:F0}%) | Clutch: {(_shelterGearAssembly.IsEngaged ? "ENGAGED" : "DISENGAGED")}\n" +
                $"Steam Vent: {_shelterSteamVent.ReservoirPressureKPa:F0} kPa ({_shelterSteamVent.SteamTemperatureKelvin:F0}K) | Flow: {_shelterSteamVent.MassFlowRateKgPerSec:F1} kg/s | Wheel: {_shelterSteamVent.TurbineRpm:F0} spin ({_shelterSteamVent.TurbinePowerOutputWatts / 1000.0f:F1} force) | Relief: {(_shelterSteamVent.IsVenting ? "VENTING" : "CLOSED")} (Max: {_shelterSteamVent.ReliefValveThresholdKPa:F0} kPa)\n" +
                $"Cavern Acoustics: RingTime: {_shelterAcoustics.ReverberationTimeRt60Sec:F1}s | CavityTone: {_shelterAcoustics.HelmholtzResonanceHz:F1} Hz | Echo Delay: {_shelterAcoustics.EchoDelayMs:F0} ms (Wall: {_shelterAcoustics.NearestBoundaryDistanceM:F0}m) | Resonance: {(_shelterAcoustics.IsActive ? "ACTIVE" : "DAMPED")}\n" +
                $"Cavern Impulse Reverb (Sabine/Eyring): RT60: {_shelterReverbParams.ReverberationTimeRt60Sec:F2}s | ITDG: {_shelterReverbParams.EarlyReflectionDelayMs:F1}ms | Wet: {_shelterReverbParams.WetMixRatio * 100f:F0}% | LPF Cutoff: {_shelterReverbParams.LowPassCutoffHz:F0}Hz | C80: {_shelterReverbParams.ClarityIndexC80Db:F1}dB [Model: {(_shelterReverbParams.IsEyringModelUsed == 1 ? "Eyring" : "Sabine")}]\n" +
                $"Geothermal Geyser: Ticks: {_geothermalGeyserEngine.TotalTicksExecuted} (60Hz) | Cells: {_geothermalGeyserEngine.TotalCells} | Peak Temp: {_geothermalGeyserEngine.GetCell(8, 1, 8).TemperatureK}K | Pressure: {_geothermalGeyserEngine.GetCell(8, 1, 8).PressureKPa:F1} kPa (0-Byte GC)\n" +
                $"Thermal Thermodynamics: Ticks: {_thermalThermodynamicsEngine.TotalTicksExecuted} (60Hz) | Quenched Obsidian: {_thermalThermodynamicsEngine.TotalObsidianFormed} | Ice Hoop Fractures: {_thermalThermodynamicsEngine.TotalRockFracturesFromIce} | Steam Flashes: {_thermalThermodynamicsEngine.TotalSteamFlashEvents}\n" +
                $"Universal Lattice Physics: Ticks: {_universalPhysicsEngine.TotalTicksExecuted} (60Hz) | Total Mass: {_universalPhysicsEngine.CalculateTotalMass()} | Law I Conservative Flux & Law II Yield (0-Alloc)\n" +
                $"Voxel Fracture & Cracking: Overlay Active: {_miningOverlay != null} | Version: {VoxelFractureContracts.ModuleVersion} | 10-Stage Micro-Fissure Crack Math (0-Alloc)\n" +
                $"Voxel Stratigraphy & Texturing: Version: {VoxelStratigraphyContracts.ModuleVersion} | Topsoil: {VoxelStratigraphyEngine.ClassifyLayer(MaterialId.SoilLoam)} | Granite: {VoxelStratigraphyEngine.ClassifyLayer(MaterialId.RockGranite)} (0-Alloc)\n" +
                $"Binaural Raytrace Acoustics: Gain L/R: [{_shelterBinauralAcoustics.LeftEarGain:F2} / {_shelterBinauralAcoustics.RightEarGain:F2}] | ITD: {_shelterBinauralAcoustics.InterauralDelayMs:F2}ms | Azimuth: {_shelterBinauralAcoustics.DominantAzimuthDeg:F0}° | Rays: {_shelterBinauralAcoustics.ReflectionRayCount} | Diffuse: {_shelterBinauralAcoustics.DiffuseEnergyRatio * 100f:F0}%\n" +
                $"SIMD Greedy Mesher: Quads: {_simdMesherStats.MergedQuadCount} / {_simdMesherStats.RawFaceCount} raw ({_simdMesherStats.ReductionRatioPercent:F1}% face reduction) | 0-Alloc Bitboard\n" +
                $"Micro-Seismic Acoustics: Ticks: {_microSeismicEngine.SimulationTicks} (60Hz) | Canary Panic: {_microSeismicEngine.CanaryPanicSlider * 100f:F1}% (Alarm: {(_microSeismicEngine.CanaryAlarmActive ? "ACTIVE" : "CALM")}) | Runic Resonator: Risk {_microSeismicEngine.GetSensor(0).WarningRiskSlider * 100f:F0}% (Glow: {_microSeismicEngine.GetSensor(0).RunicGlowByte}) | Footstep: {_lastHeroGroundPulse.AmplitudePa:F1}Pa @ {_lastHeroGroundPulse.FrequencyHz:F0}Hz\n" +
                $"Phase 10 Cavern Tensor: {_currentCavernBiomeBlend.Weights.DominantBiomeName} | Temp: {_currentCavernBiomeBlend.AmbientTemperatureK - 273.15f:F1}°C | Spore: {_currentCavernBiomeBlend.SporeDensity01 * 100f:F0}% | Reverb: {_currentCavernBiomeBlend.AcousticReverbScale:F2}x | Steam: {_currentCavernBiomeBlend.HydrothermalSteamFlux:F2}\n" +
                $"Phase 10 Colonist Logistics: {_colonistLogistics?.ColonistCount ?? 0} Active | Reserved Bins: {_colonistLogistics?.StockpilePool.CountReserved() ?? 0}/{_colonistLogistics?.StockpilePool.Capacity ?? 0} | Lead: {(TryGetLeadColonistSnapshot(out var leadColonist) ? ((Chimera.Core.Logistics.ColonistUtilityAction)leadColonist.ActiveAction).ToString() : "Idle")} ({leadColonist.EffectiveWalkSpeedMps:F2} m/s) | 32B 0-Alloc\n" +
                $"Phase 11 SimBot Playtester: {(_simBotHarness != null ? $"Pos ({_simBotHarness.Position.X:F1},{_simBotHarness.Position.Y:F1},{_simBotHarness.Position.Z:F1}) | Dist: {_simBotHarness.BuildReport().TotalDistanceMeters:F1}m | WP: {_simBotHarness.BuildReport().WaypointsReached} | Seams: {_simBotHarness.Telemetry.SeamCrackViolations}" : "Offline")}\n" +
                $"Subterranean Portals & Grammars: Portals: {_chunkPortalGraph.PortalCount} | Max Cantilever Span: 32m (DF Physics) | 0-Alloc Navigation\n" +
                $"Procedural Kinematics: Spine Stability: {_heroSpineBalance.PosturalStability * 100f:F1}% | Grounded: {_heroSpineBalance.IsGrounded} | Leg IK Reachable: {_heroLegIkResult.IsReachable} (Bend: {_heroLegIkResult.BendAngleRad * 180f / MathF.PI:F0}°) | 0-Alloc Analytical IK\n" +
                $"Vertical Shaft Transit: Shafts: {_verticalShaftRouter.ShaftCount} | Modality: Ladder | Transit Time: {_shelterShaftTransit.DurationSeconds:F1}s | Energy: {_shelterShaftTransit.EnergyCostJoules:F0} J | 0-Alloc Transit\n" +
                $"Volumetric Wave Acoustics: SPL: {_heroAcousticSample.PerceivedDecibelsSpl:F1} dB | Occlusion: {_heroAcousticSample.OcclusionFactor * 100f:F0}% | RMS: {_heroAcousticSample.PerceivedAmplitudeRms:F3} Pa | Reverb Energy: {_heroAcousticSample.ReverberationEnergy:F2} (Grid: {_volumetricAcoustics.DimX}x{_volumetricAcoustics.DimY}x{_volumetricAcoustics.DimZ})\n" +
                $"Granular Talus: Repose: {_shelterTalusSlope.SettledReposeAngleDeg:F1}° (Max: 40°) | Volume: {_shelterTalusSlope.TotalStoredVolumeM3:F1} m³ | Slump Vel: {_shelterAvalancheTelemetry.MeanSlumpVelocityMps:F2} m/s | Impact: {_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0} N | Aprons: {_shelterAvalancheTelemetry.TalusApronCount}\n" +
                $"Fluvial Slurry: Flow: {_fluvialSlurrySample.FlowVelocityMps:F1} m/s | Silt: {_fluvialSlurrySample.SuspendedSiltMassKg:F1} kg | Viscosity: {_fluvialSlurrySample.DynamicViscosityPaS * 1000f:F2} mPa·s | Eroded: {_fluvialSlurryTelemetry.TotalErodedMassKg:F0} kg | Deposited: {_fluvialSlurryTelemetry.TotalDepositedMassKg:F0} kg | Fans: {_fluvialSlurryTelemetry.DepositionFanCount} | Fluvial Ticks: {_fluvialHydrologyEngine.SimulationTicks} | Wheel: {(_fluvialHydrologyEngine.WaterwheelCount > 0 ? _fluvialHydrologyEngine.GetWaterwheel(0).MechanicalPowerWatts : 0f):F1} W\n" +
                $"Pressurized Hydrology: Head: {(_snapshotBuffer?.Current?.PressurizedHydrology.MaxPressureHeadKPa ?? 0f):F1} kPa | Blowouts: {_snapshotBuffer?.Current?.PressurizedHydrology.TotalWallBlowouts ?? 0} | Silt Scour/Dep: {_snapshotBuffer?.Current?.PressurizedHydrology.TotalSiltScoured ?? 0}/{_snapshotBuffer?.Current?.PressurizedHydrology.TotalSiltDeposited ?? 0} | Vol: {_snapshotBuffer?.Current?.PressurizedHydrology.TotalWaterVolume ?? 0} | [/pressurized /surge /breach]\n" +
                $"{airshipGateLine}\n" +
                $"{skyMirrorBeaconLine}\n" +
                $"{tectonicSeismicLine}\n" +
                $"{lodestoneMinecartRailLine}\n" +
                $"{abyssalSonarLine}\n" +
                $"{magmaVentPressureWheelsLine}\n" +
                $"{myceliumTelegraphLine}\n" +
                $"{cryoBrineLine}\n" +
                $"{singingQuartzResonatorLine}\n" +
                $"{sootWardRuneLine}\n" +
                $"{acousticCavernSonarLine}\n" +
                $"{frostRuneChillersLine}\n" +
                $"{sporeLanternsLine}\n" +
                $"{mhdBrinePumpsLine}\n" +
                $"{baroWhistlesLine}\n" +
                $"{maglevLine}\n" +
                $"{precipitatorLine}\n" +
                $"{magnetocaloricLine}\n" +
                $"{triboLine}\n" +
                $"{thermoacousticLine}\n" +
                $"{piezoDamperLine}\n" +
                $"{mrArrestorLine}\n" +
                $"{tbcLine}\n" +
                $"{magnetoPumpLine}\n" +
                $"{superfluidHeatpipeLine}\n" +
                $"{aetherStormSailsLine}\n" +
                $"{lodestoneHeatValvesLine}\n" +
                $"{runicLeylineAccumulatorsLine}\n" +
                $"{astralTideChronometersLine}\n" +
                $"{wyrmfireBellowsForgesLine}\n" +
                $"{starlightPrismaticBeaconsLine}\n" +
                $"{mithrilAqueductSiphonsLine}\n" +
                $"{sylvanAmberResonatorsLine}\n" +
                $"{obsidianPrismGatesLine}\n" +
                $"{glacierBrineWaterwheelsLine}\n" +
                $"{basaltBellowsOrgansLine}\n" +
                $"{moonstoneDewCondensersLine}\n" +
                $"{cinderCrucibleKilnsLine}\n" +
                $"{starIronAstrolabesLine}\n" +
                $"{runestoneTideWeirsLine}\n" +
                $"{amberFumeAlembicsLine}\n" +
                $"{quicksilverPendulumClocksLine}\n" +
                $"{basaltSlagGranulatorsLine}\n" +
                $"{obsidianTuningMonolithsLine}\n" +
                $"{mithrilBellowsPumpsLine}\n" +
                $"{runeforgeSteamHammersLine}\n" +
                $"{glacialBrineSluicesLine}\n" +
                $"{aetherKilnRetortsLine}\n" +
                $"{basaltUpdraftVanesLine}\n" +
            $"{magmaSiphonWheelsLine}\n" +
                $"{runestoneResonanceBellsLine}\n" +
                $"{toeFieldLine}\n" +
                $"Creatures: Predator [{predState}], Prey 1 [{prey1State}], Prey 2 [{prey2State}], Scavenger [{scavState}] | Beast Stealth[0]: {(_activeBeastCount > 0 ? _beastDetectionRecords[0].State.ToString() : "None")}\n" +
                $"Colonist Pawn: Job [{_colonistJobDriver?.CurrentJob}] (Queued Orders: {_queuedColonistOrderCount}) | Mood: {_colonistCurrentMood * 100:F0}% | Trauma: -{TraumaAndCatharsisSystem.CalculateNetTraumaMoodPenalty(_colonistTraumas, (long)_currentSimMicroTick):F1} | Social({(_lastSocialInteractionType)}): {_colonistOpinionOfHero:+0.0;-0.0} | Break: {colonistBreak}\n" +
                $"{FaithOverlayLine()}\n" +
                $"Storyteller: {_storyteller.Personality} | Tension: {_storyteller.CurrentTension * 100f:F0}% | ThreatPts: {_lastStorytellerThreatPoints:F0} | Wealth: {_lastColonyWealth:F0} | LastIncident: {_lastStorytellerIncident.IncidentId} | EvoBots: {(_evoActive ? $"Gen {_evoGenSnapshot} ({_evoReachedSnapshot}/{_evoActiveSnapshot})" : "Idle (/evo start)")}\n" +
                $"Elder Teaching: {(_elderTeaching.IsActivelyTeaching == 1 ? "Active Mentorship" : (_elderTeaching.FatigueHaltTriggered == 1 ? "Fatigued (Resting)" : "Idle"))} | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}% | Joy: {_elderTeaching.CumulativeJoyAccumulator:F1} | Habit: {_elderTeaching.TeachingHabitStrength * 100:F0}% | Lessons: {_elderTeaching.TotalLessonsDelivered} [/teach to mentor]\n" +
                $"{hotbarStr}\n" +
                $"{strikerTelemetry}\n" +
                $"Targeted Block: {_targetedBlockTelemetry}\n" +
                $"Targeted Entity: {_targetedEntityTelemetry}\n" +
                $"Striker Mining: {_lastMiningFeedback}\n" +
                $"Narrator Storyteller: {_lastNarratorNarration} [Tone: {_lastNarratorEmotion}]\n" +
                $"{_musicManager?.StatusSummary ?? ""}\n" +
                $"Actions: [Esc] Pause Menu | [F3] Toggle Diagnostics | [1-8] Hotbar | [Right-Click Anvil/Grindstone] Maintenance | [T / /] Command Chat | [Left-Click] Strike/Mine | [Right-Click] Place/Plant Seed\n" +
                $"Commander: WASD Pan | Q/E or Ctrl+Wheel Z-Slice | Scroll Zoom | Right-Drag Orbit\n" +
                $"Hero: Mouse Look | WASD Move | Space Jump | Shift Sprint (60Hz Swept AABB Physics)";
        }
    }

    /// <summary>Builds the hotbar and the active tool or spell lines of the debug overlay.</summary>
    private void UpdateDebugHotbarTelemetry(string activeName, StrikerGeometry activeStriker, float condPct, float pristineSharpness, float massPct, float pristineMass, out string hotbarStr, out string strikerTelemetry)
    {
        if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
        {
            ref readonly var activeSpell = ref _arcaneHotbarController.ActiveSpellTensor;
            var spellTel = ContinuousMagicSliderEngine.EvaluateTick(in activeSpell, 293.15f, 0.70f, 1f / 60f);
            var spellPowerTel = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in activeSpell, _spellMasteryRecord.HydromancyMastery);
            string procSpellName = ProceduralSpellTensorEngine.GenerateProceduralSpellName(in activeSpell);
            ContinuousMagicSliderEngine.CalculateResourceCosts(in activeSpell, out float manaCost, out float stamCost);
            hotbarStr = $"Arcane Spell Matrix [Active]: \"{procSpellName}\" (Slot {_arcaneHotbarController.ActiveSpellNumber}) | Core: {activeSpell.SubstanceCore} | Temp: {activeSpell.TemperatureKelvin:F0}K ({spellTel.PhaseState}) | Vel: {activeSpell.MuzzleVelocityMps:F0}m/s | AoE: {activeSpell.AreaOfEffectRadiusM:F1}m\n[Q] Swap to Physical Tools | [M] Open Spellcrafting Lattice | Thrust: {spellTel.KineticThrustNewtons:F0}N | Mana: {_heroManaCurrent:F0}/{_heroManaMax:F0} (Cost: {manaCost:F1}) | Stam: {_heroStaminaCurrent:F0}/{_heroStaminaMax:F0}";
            strikerTelemetry = $"Arcane Caster: Runic Sigil Active | Thermodynamic Power: {spellPowerTel.ThermodynamicPowerWatts / 1000f:F1} kW (Entropy: {spellPowerTel.EntropyPenaltyFactor:F2}x, Hazard: {spellPowerTel.Hazard}) | Jet Power: {spellTel.KineticEnergyJoulesPerSec / 1000f:F1}kW | Mastery: H:{_spellMasteryRecord.HydromancyMastery:P0} P:{_spellMasteryRecord.PyromancyMastery:P0} G:{_spellMasteryRecord.GeomancyMastery:P0} A:{_spellMasteryRecord.AeromancyMastery:P0}";
        }
        else
        {
            var heldArch = GetActiveHeldSimItemArchetype();
            var def = SimItemArchetypeRegistry.GetDefinition(heldArch);
            string activeDisplayName = _tactileHotbarHud?.ActiveItem.Name ?? activeName;

            if (_tactileHotbarHud != null)
            {
                var sb = _debugHotbarSb;
                sb.Clear();
                sb.Append("Hotbar: ");
                for (int i = 0; i < TactileHotbarHud.SlotCount; i++)
                {
                    int slotNum = i + 1;
                    var slotItem = _tactileHotbarHud.GetSlotItem(i);
                    if (slotNum == _activeHotbarSlot)
                        sb.Append(">>> [").Append(slotNum).Append("] ").Append(slotItem.Name).Append(" <<< | ");
                    else
                        sb.Append('[').Append(slotNum).Append("] ").Append(slotItem.Name).Append(" | ");
                }
                if (sb.Length > 3) sb.Length -= 3;
                sb.Append("\nMaintenance: [R] Hone Edge | [F] Anvil Reforge (").Append(_metalIngotInventory).Append(" Ingots)");
                hotbarStr = sb.ToString();
            }
            else
            {
                hotbarStr = $"Hotbar Slot [{_activeHotbarSlot}]: {activeDisplayName}\nMaintenance: [R] Hone Edge | [F] Anvil Reforge ({_metalIngotInventory} Ingots)";
            }

            strikerTelemetry = def.Capabilities.HasFlag(SimItemCapabilityFlags.StrikingTool) && _activeHotbarSlot <= 4
                ? $"Active Tool: {activeName} | Condition: {condPct:F1}% (S={activeStriker.SharpnessRatio:F3}/{pristineSharpness:F2}) | Mass: {activeStriker.MassKg:F3}kg ({massPct:F1}% of {pristineMass:F2}kg) | Vel: {activeStriker.VelocityMs:F1}m/s | Tip: {activeStriker.ContactAreaMm2:F1}mm² | Mom: {activeStriker.Momentum:F1} N·s | Energy: {activeStriker.KineticEnergyJoules:F1} J"
                : def.Capabilities.HasFlag(SimItemCapabilityFlags.WearableApparel) || def.Capabilities.HasFlag(SimItemCapabilityFlags.RespiratoryApparatus)
                    ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Status: {(_heroRespiratory.IsGasMaskEquipped ? $"Sealed ({_heroRespiratory.GasMaskFilterIntegrity * 95f:F0}% Filtration)" : "Unequipped")} | [Right-Click] Toggle Mask / Equip Colonist"
                    : heldArch == SimItemArchetypeId.PlumpHelmetMushroom
                        ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Requires: Floor with Mud Silt >= LightDust or Soil | [Right-Click] Silt Bed Sow | [Left-Click] Strike/Harvest"
                        : def.Capabilities.HasFlag(SimItemCapabilityFlags.ConsumableIngest)
                            ? (heldArch == SimItemArchetypeId.HeartyDwarvenAle
                                ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Stage: {_heroPharmacokinetics.IntoxicationStage} (BAC: {_heroPharmacokinetics.BloodAlcoholConcentration:F3}, Mood: +{_heroPharmacokinetics.WarmthAndCamaraderieMood:F1}) | [Right-Click] Quaff / Share"
                                : $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Antiseptic: {_heroPharmacokinetics.ActiveTinctureAntisepticLevel * 100f:F0}% (Pain Dampening: -{_heroPharmacokinetics.PainDampeningRatio * 100f:F0}%, Heal: x{_heroPharmacokinetics.CellularHealingMultiplier:F1}) | [Right-Click] Apply / Heal")
                            : def.Capabilities.HasFlag(SimItemCapabilityFlags.FluidContainer)
                                ? (heldArch == SimItemArchetypeId.VolcanicMagmaCrucible
                                    ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Fluid: {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}/12.0L ({_heroMagmaCrucibleState.ContainedMaterial}) | Gross: {_heroMagmaCrucibleState.TotalMassKg:F2}kg | [Right-Click] Scoop / Pour"
                                    : $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Fluid: {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}/12.0L ({_heroWaterBucketState.ContainedMaterial}) | Gross: {_heroWaterBucketState.TotalMassKg:F2}kg | [Right-Click] Scoop / Pour")
                                : $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Action: [Right-Click] Place Block | [Left-Click] Strike/Mine";
        }
    }
}
