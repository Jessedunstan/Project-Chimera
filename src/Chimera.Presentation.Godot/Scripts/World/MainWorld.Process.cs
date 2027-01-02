namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The frame update (_Process): applies simulation results to the scene, updates the HUD and runs the proof captures.
/// </summary>
public partial class MainWorld
{
    public override void _Process(double delta)
    {
        long t = BeginFrameSections();
        _voxelWorld?.AdvanceReaderEpoch(); // main thread holds no chunk reference here: removed chunks can be reused 2 frames later
        _radialHollowVoxelWorld?.AdvanceReaderEpoch(); // reclaim retired radial hollow chunks on the same epoch cadence
        UpdateStreamingCenter();
        t = MarkFrameSection(FrameSection.StreamingCenter, t);
        UpdateWaypointBeacons(delta);
        t = MarkFrameSection(FrameSection.WaypointBeacons, t);
        ProcessDetonateSync();
        t = MarkFrameSection(FrameSection.DetonateSync, t);
        UpdateCavernAtmosphere();
        t = MarkFrameSection(FrameSection.CavernAtmosphere, t);
        UpdateCloudAtmosphere(delta);
        t = MarkFrameSection(FrameSection.CloudAtmosphere, t);
        UpdateSnapshotPresenters();
        if (_cameraController != null && !IsRadialHollowEarthActive && !_cameraController.IsHeroDeadView && _cameraController.Mode != Chimera.Presentation.Godot.Camera.CameraMode.CommanderOrbit)
        {
            ToggleEmbodiedHeroVisibility(true);
            bool isFirstPerson = _cameraController.Mode == Chimera.Presentation.Godot.Camera.CameraMode.HeroFirstPerson
                && !_cameraController.IsPossessionFollowActive
                && !_cameraController.IsThirdPersonSimBotFollowActive
                && !_cameraController.FollowingAI;
            UpdateEmbodiedHeroFromSnapshot(
                in _heroShieldingIkState,
                _cameraController.HeroPosition,
                _cameraController.HeroYaw,
                isFirstPerson);
        }
        else
        {
            ToggleEmbodiedHeroVisibility(false);
        }
        UpdateElementalMagicPresentation(in _latestElementalMagicSnapshot);
        t = MarkFrameSection(FrameSection.SnapshotPresenters, t);
        if (!IsRadialHollowEarthActive)
        {
            UpdateSimBotRigs();
        }
        UpdateThirdPersonSimBotObserverFollow();
        t = MarkFrameSection(FrameSection.SimBotRigs, t);
        if (!IsRadialHollowEarthActive)
        {
            UpdateSporeLight();
            t = MarkFrameSection(FrameSection.SporeLight, t);
            UpdateCrabPresentation();
            UpdateSkyIslandPresentation();
            UpdateTreeFallPresentation();
            UpdateMicroVoxelForestPresentation((float)delta);
            UpdateMarketBodies();
            UpdatePhase4RefinedMarketsPresentation();
            t = MarkFrameSection(FrameSection.ForestAndMounts, t);
            RenderGraduatedEcology();
            RenderGraduatedPsychology();
            RenderGraduatedGenetics();
            RenderGraduatedUnifiedPhysics();
            RenderGraduatedAssetStudio();
            RenderGraduatedThermalNecro();
            t = MarkFrameSection(FrameSection.GraduatedPresenters, t);
        }
        if (IsRadialHollowEarthActive)
        {
            RenderRadialHollowEarth();
            t = MarkFrameSection(FrameSection.RadialPlanetoidsGrass, t);
        }
        else
        {
            RenderGraduatedProvingGrounds();
            RenderProjectGodSites();
            t = MarkFrameSection(FrameSection.ProvingAndGodSites, t);
            UpdateOverworldAaaGrass();
            t = MarkFrameSection(FrameSection.OverworldGrass, t);
            UpdateVisualParity(delta);
            t = MarkFrameSection(FrameSection.VisualParity, t);
        }
        UpdateLightGlyphParallaxGrass((float)delta);
        UpdateCoastalBeachLife();
        RenderOverworldAndTwinHollowPortalBeacons();
        if (!IsRadialHollowEarthActive)
        {
            RenderPhaseEHeroTraversalCombat();
            RenderDirectionalMelee();
            RenderPhaseEMobileMounts();
            RenderPhaseEFoveatedLod();
            RenderOrbProgression();
            RenderOrbRescue();
            RenderTimelineAndHostLock();
            RenderCodexAndConspiracy();
            RenderPortalsAndGuild();
            RenderCampfireAndAbyss();
            RenderManaBossArena();
            RenderHollowEarthDimension();
            RenderCd5To10AndOcean();
            RenderClusterCollapseAndAutoConvert();
            RenderPlanetaryCollision();
            RenderEcologyBridgeHud();
            t = MarkFrameSection(FrameSection.PhaseEAndWorldRenderers, t);
        }
        long handoffStart = System.Diagnostics.Stopwatch.GetTimestamp();
        ProcessChunkMeshHandoff();
        _lastMeshHandoffMs = (System.Diagnostics.Stopwatch.GetTimestamp() - handoffStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        t = MarkFrameSection(FrameSection.MeshHandoff, t);
        UpdateTeleportStreamingWatch();
        UpdateRemeshWriterLog();
        UpdateFoveaObserver();
        t = MarkFrameSection(FrameSection.StreamingDiagnostics, t);
        if (!IsRadialHollowEarthActive)
        {
            UpdatePawnRendersAndSpeechBubbles();
            t = MarkFrameSection(FrameSection.PawnRendersAndSpeech, t);
        }
        ProcessHeroInputIntent();
        t = MarkFrameSection(FrameSection.HeroInputIntent, t);
        if (!IsRadialHollowEarthActive)
        {
            ProcessMinecartRiding(delta);
            t = MarkFrameSection(FrameSection.MinecartRiding, t);
        }
        FlushMultiplayerVoxelBroadcasts();
        if (!IsRadialHollowEarthActive)
        {
            FlushPendingArtifactDisplaysOnMainThread();
        }
        ProcessMultiplayerPortal(delta);
        if (!IsRadialHollowEarthActive)
        {
            RenderCoopAirshipAndGateSync();
            RenderSkyMirrorBeacon();
            RenderEarthPulseLoom();
            RenderLodestoneMinecartRail();
            RenderAbyssalSoundingHorn();
            RenderMagmaVentPressureWheels();
            RenderSporeWhisperVine();
            RenderFrostLineBrineConduits();
            RenderSingingQuartzResonators();
            RenderSootWardRunes();
            RenderStoneEchoHorn();
            RenderFrostRuneChillers();
            RenderBioluminescentSporeLanterns();
            RenderLodestoneBrineSiphons();
            t = MarkFrameSection(FrameSection.ApparatusBatch1, t);
            RenderBarometricCavernWhistles();
            RenderAetherLevitationAnchor();
            RenderAlchemicalBrineCrystallizers();
            RenderLodestoneChillWheels();
            RenderFrictionRuneHarvesters();
            RenderResonantFrostChimes();
            RenderLodestonePillarWards();
            RenderQuicksilverRuneGaskets();
            RenderEmberBrineRuneCells();
            RenderSingingLodestonePumps();
            RenderGlacialAetherConduits();
            RenderAetherStormSails();
            RenderLodestoneHeatValves();
            RenderRunicLeylineAccumulators();
            RenderAstralTideChronometers();
            t = MarkFrameSection(FrameSection.ApparatusBatch2, t);
            UpdateWyrmfireBellowsForgesPresentation();
            UpdateStarlightPrismaticBeaconsPresentation();
            RenderMithrilAqueductSiphons();
            RenderSylvanAmberResonators();
            RenderObsidianPrismGates();
            RenderGlacierBrineWaterwheels();
            RenderBasaltBellowsOrgans();
            RenderMoonstoneDewCondensers();
            RenderCinderCrucibleKilns();
            RenderStarIronAstrolabes();
            RenderRunestoneTideWeirs();
            RenderAmberFumeAlembics();
            RenderQuicksilverPendulumClocks();
            RenderBasaltSlagGranulators();
            t = MarkFrameSection(FrameSection.ApparatusBatch3, t);
            UpdateObsidianTuningMonolithsVisuals();
            UpdateMithrilBellowsPumpsVisuals();
            RenderRuneforgeSteamHammers();
            RenderGlacialBrineSluices();
            RenderAetherKilnRetorts();
            RenderBasaltUpdraftVanes();
            RenderMagmaSiphonWheels();
            RenderRunestoneResonanceBells();
            t = MarkFrameSection(FrameSection.ApparatusBatch4, t);
        }
        StepAndRenderGlitchPatrol(_simBotTick, delta);
        t = MarkFrameSection(FrameSection.GlitchPatrol, t);
        if (!IsRadialHollowEarthActive)
        {
            ProcessHeroFluidAndCaveInEvents();
            if (_fluidVfxSite != null)
            {
                var hPos = _cameraController?.HeroPosition ?? new global::Godot.Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z);
                var hVel = new global::Godot.Vector3(_heroKinematicBody.Velocity.X, _heroKinematicBody.Velocity.Y, _heroKinematicBody.Velocity.Z);
                _fluidVfxSite.UpdateFrame((float)delta, hPos, hVel, _heroKinematicBody.IsGrounded, 80.0f, _voxelWorld, _activeFluidVfxSiteId);
            }
            UpdateCollectorOrbPresentation();
            t = MarkFrameSection(FrameSection.HeroFluidAndCaveIn, t);
        }
        else
        {
            if (_globalSpellOrbsInstance != null && IsInstanceValid(_globalSpellOrbsInstance))
            {
                _globalSpellOrbsInstance.Visible = true;
            }
            if (_arcaneParticleEmitter != null && IsInstanceValid(_arcaneParticleEmitter))
            {
                _arcaneParticleEmitter.Visible = true;
            }
        }
        UpdateGlobalSpellOrbs((float)delta);
        UpdateCutawayAndSlice();
        t = MarkFrameSection(FrameSection.CutawayAndSlice, t);
        UpdateWeatherParticles();
        UpdateOceanShaders();
        t = MarkFrameSection(FrameSection.WeatherParticles, t);
        UpdateHazardLighting();
        t = MarkFrameSection(FrameSection.HazardLighting, t);
        ProcessDiluvianCrush(delta);
        t = MarkFrameSection(FrameSection.DiluvianCrush, t);
        UpdateHazardAlertBanner(delta);
        t = MarkFrameSection(FrameSection.HazardAlertBanner, t);
        UpdateMusicContext();
        UpdateRumbleAudio();
        t = MarkFrameSection(FrameSection.MusicAndRumble, t);
        UpdateIsometricCelInkOverlay();
        UpdateCrosshairAndArchitectMenu();
        t = MarkFrameSection(FrameSection.CrosshairAndArchitectMenu, t);

        UpdatePlacementPreview();
        if (_designationOverlayDirty)
        {
            _designationOverlayDirty = false;
            _designationOverlay?.Redraw();
        }
        ApplyPendingHeroLimbLoss();
        ApplyPendingColonistLimbLoss();
        ApplyPendingHeroRespawn();
        UpdateHeroFate();
        UpdateAutoSave();
        ApplyHeroDeathPose();
        ApplyHeroFloraResults();
        ApplyHeroInventoryResults();
        UpdateBuildingMode();
        UpdateCompanionLabels();
        t = MarkFrameSection(FrameSection.PlacementAndBuilding, t);

        HeroHealthView().CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
        var (activeName, activeStriker, condPct, pristineSharpness, massPct, pristineMass) = GetActiveStriker(workSpeed);
        t = MarkFrameSection(FrameSection.HudHealthAndStriker, t);

        UpdateInventoryTelemetry(activeName, activeStriker, condPct, pristineSharpness, massPct, cons, manip);
        UpdateMinimalHotbarLabel(activeName);
        UpdateDebugOverlay(activeName, activeStriker, condPct, pristineSharpness, massPct, pristineMass);
        t = MarkFrameSection(FrameSection.HudLabels, t);
        TickMeshWindingAudit();
        UpdateLandmarkCompass();
        UpdatePossessionFrame();
        t = MarkFrameSection(FrameSection.HudCompass, t);
        UpdateMiniMapVision();
        ProcessCavernEcologyFrame();
        t = MarkFrameSection(FrameSection.HudMiniMap, t);
        ProcessEarlyProofCaptures();
        ProcessLateProofCaptures();
        ProcessAutoQuitCountdown();
        MarkFrameSection(FrameSection.ProofCaptures, t);
        EndFrameSections();
    }
}
