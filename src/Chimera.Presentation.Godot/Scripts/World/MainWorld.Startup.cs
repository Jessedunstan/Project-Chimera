using Godot;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Start of the scene: _Ready makes the world, the simulation objects and the scene nodes. Also the test scenario spawn points.
/// </summary>
public partial class MainWorld
{
    /// <summary>
    /// The Hero feet on the surface column (x, z), or on the nearest dry standable column if (x, z) is sea or lake water
    /// (SpawnPointResolver.FindNearestDryStandable, the start position rule, at most the teleport search bound).
    /// </summary>
    private Vector3 DrySurfaceFeet(int x, int z)
    {
        var feet = SpawnPointResolver.FindNearestDryStandable(_stratigraphy, x, z, SpawnPointResolver.TeleportDryLandSearchRadiusMeters);
        return new Vector3(feet.X, feet.Y, feet.Z);
    }

    /// <summary>The Hero feet on the main room floor centre of the shelter, standing with head room (VoxelShelterBuilder.FloorCentreFeet).</summary>
    private Vector3 ShelterFloorCentre()
    {
        var feet = VoxelShelterBuilder.FloorCentreFeet((int)_shelterCenterPos.X, (int)_shelterCenterPos.Y, (int)_shelterCenterPos.Z);
        return new Vector3(feet.X, feet.Y, feet.Z);
    }

    public Vector3? ResolveTestScenarioSpawn(string testName)
    {
        float sx = _shelterCenterPos.X;
        float sy = _shelterCenterPos.Y;
        float sz = _shelterCenterPos.Z;

        Vector3 GroundedAnchor(float dx, float dz, float yOffset = 1.6f)
        {
            float bx = sx + dx;
            float bz = sz + dz;
            if (_stratigraphy == null) return new Vector3(bx, sy + yOffset, bz);
            // A sea or lake column moves to the nearest dry standable column (the start position rule).
            var arrival = SpawnPointResolver.ResolveDrySurfaceArrival(_stratigraphy, bx, bz, yOffset);
            return new Vector3(arrival.X, arrival.Y, arrival.Z);
        }

        return testName.ToLowerInvariant() switch
        {
            "dam" or "sluice" or "hydrology" or "drainage" or "siphon" or "aquifer" or "01" or "31" => GroundedAnchor(-44.0f, 32.0f),
            "alluvial" or "floodplain" or "silt" or "agriculture" or "riparian" or "35" => GroundedAnchor(-38.0f, 26.0f),
            "flora" or "farming" or "crops" or "wheat" or "plump_helmet" or "04" => new Vector3(sx - 2.0f, sy + 1.2f, sz + 2.0f),
            "magma" or "lava" or "caldera" or "05" or "37" => new Vector3(sx + 32.0f, sy - 65.0f, sz + 28.0f),
            "cracking" or "debris" or "talus" or "avalanche" or "06" or "42" => GroundedAnchor(-38.0f, -44.0f),
            "crack" or "griffith" or "fault" or "fracture" or "lattice" or "36_crack" => GroundedAnchor(-56.0f, -8.0f),
            "troglodytes" or "cavern1" or "09" => new Vector3(sx + 20.0f, sy - 25.0f, sz - 20.0f),
            "river" or "canyon" or "gorge" or "fluvial" or "13" or "15" => GroundedAnchor(-64.0f, -54.0f),
            "forge" or "anvil" or "smithing" or "14" => GroundedAnchor(14.0f, 10.0f),
            "brewery" or "alembic" or "still" or "16" => new Vector3(sx + 1.0f, sy + 1.2f, sz + 3.0f),
            "crate" or "storage" or "depot" or "24" => new Vector3(sx - 1.0f, sy + 1.2f, sz + 1.0f),
            "sunken_sea" or "cavern2" or "lake" or "27" => new Vector3(sx - 28.0f, sy - 50.0f, sz + 18.0f),
            "trade_depot" or "market" or "28" => new Vector3(sx + 5.0f, sy + 1.2f, sz + 5.0f),
            "crossbow" or "ballistics" or "range" or "30" => GroundedAnchor(0.0f, -5.0f, 1.2f),
            "psychology" or "colonist" or "thoughts" or "pawn" or "32" => new Vector3(_creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Position.X : sx + 2.0f, (_creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Position.Y : sy) + 0.2f, _creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Position.Z : sz + 2.0f),
            "hoist" or "winch" or "cable" or "33" or "shaft" => GroundedAnchor(30.0f, -28.0f),
            "bridge" or "drawbridge" or "bridgecrush" => GroundedAnchor(10.0f, -10.0f),
            "siege" or "catapult" or "ballista" => GroundedAnchor(16.0f, -14.0f),
            "chasm" or "karst" or "sinkhole" or "ravine" => GroundedAnchor(8.0f, -16.0f, 2.0f),
            "interior" or "cantilever" or "grammar" or "room" => GroundedAnchor(26.0f, 24.0f),
            "kinematics" or "ik" or "spine" or "vertebral" or "25" => GroundedAnchor(42.0f, -6.0f),
            "waterwheel" => new Vector3(sx - 11.5f, _stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)sx - 8, (int)sz + 4) + 2.2f : sy + 1.2f, sz + 4.0f),
            "spore" or "bioluminescence" or "grotto" or "36" => ResolveCavernFloraGroveSpawn(),
            "grapple_climb" or "grapple" or "cd1" => ResolveGrappleCliffSpawn(),
            "minecart" or "track" or "switch" or "rail" or "rollercoaster" or "38" => GroundedAnchor(-22.0f, 18.0f),
            "gear" or "torque" or "axle" or "39" => new Vector3(sx - 7.0f, _stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)sx - 8, (int)sz + 4) + 1.5f : sy + 1.2f, sz + 3.0f),
            "steam" or "vent" or "turbine" or "40" => new Vector3(sx + 5.0f, sy + 1.2f, sz - 2.5f),
            "thermo" or "thermal" or "thermodynamics" => GroundedAnchor(56.0f, -42.0f),
            "geyser" or "12" => new Vector3(sx + 6.0f, sy - 60.0f, sz - 4.0f),
            "acoustics" or "echo" or "resonance" or "41" => new Vector3(_shelterAcoustics.ChamberCenter.X, _shelterAcoustics.ChamberCenter.Y + 1.0f, _shelterAcoustics.ChamberCenter.Z),
            "magic" or "arcane" or "spell" or "spellcrafting" or "43" => GroundedAnchor(48.0f, 36.0f),
            "detonate" or "detonate_barn" or "barn" or "microvoxel" or "44" => new Vector3(_showcaseBarnOrigin.X + 4.5f, _showcaseBarnOrigin.Y + 1.5f, _showcaseBarnOrigin.Z + 6.5f),
            "tornado" or "tornado_deck" or "deck" or "plankdeck" or "45" => new Vector3(_plankDeckOrigin.X + 2.5f, _plankDeckOrigin.Y + 1.8f, _plankDeckOrigin.Z + 7.0f),
            "smooth" or "dualcontour" or "dc" or "mesher" or "44" => GroundedAnchor(4.0f, 62.0f),
            "uniphysics" or "physics" or "lattice" or "45" => new Vector3(sx + 2.0f, sy + 1.2f, sz + 1.0f),
            "compute_cull" or "culling" => new Vector3(sx, sy + 8.0f, sz),
            "tree_notch" or "notch" => GroundedAnchor(-8.0f, -6.0f, 1.2f),
            "gaussian_foliage" or "foliage" => GroundedAnchor(-10.0f, -4.0f, 1.2f),
            "lbm_wind" or "wind" => ShelterFloorCentre(),
            "sh_radiance" or "radiance" => ShelterFloorCentre(),
            "seismic_shock" or "shock" => ShelterFloorCentre(),
            "spire" or "necromancer" or "tower" => _chronicleGenerator.Spires != null && _chronicleGenerator.Spires.Length > 0 ? new Vector3(_chronicleGenerator.Spires[0].LocationX, _chronicleGenerator.Spires[0].LocationY + 1.0f, _chronicleGenerator.Spires[0].LocationZ + 5.0f) : new Vector3(sx, sy + 20.0f, sz),
            "sky" or "spires" or "leviathan" or "46" => FindNearestSkyIslandPoint(),
            "ocean" or "ocean_waves" or "waves" => ResolveOceanVantageSpawn(),
            "deep_ocean" or "abyss" or "dive" => ResolveOceanVantageSpawn() is { } ov ? new Vector3(ov.X, _config.WaterSeaLevelY - 45.0f, ov.Z) : null,
            "fluid_vfx" or "fluid" or "vfx" or "flux" => GroundedAnchor(-28.0f, -34.0f),
            "spawn" or "colony" or "surface" or "shelter" => ShelterFloorCentre(), // the origin is a wall corner
            _ => null
        };
    }

    public override void _Ready()
    {
        ApplyCommandLineSliderOverrides();
        InitializeWorldConfigFromCommandLine();

        InitializeWorldGeneratorsAndHistory();

        InitializeLandmarkPreCache();

        SetupEnvironment();
        SetupLighting();
        SetupCavernSporeParticles();
        SetupHud();
        SetupPauseMenu();
        SetupAudio();
        SetupAnatomicalCombat();

        _fluidVfxSite = new Chimera.Presentation.Godot.Voxel.TestSeedFluidVfxSite { Name = "TestSeedFluidVfxSite" };
        AddChild(_fluidVfxSite);

        InitializeVoxelWorldAndNavigation();

        // 1. Resolve the Hero spawn point and the world start. The first chunks, the shelter and the structures centre on the
        // world start (the start position of the seed), so a saved session far away does not move them.
        InitializePlayerSpawnPoint(out Vector3 spawnPos, out Vector3 worldStart);

        int groundY = (int)MathF.Floor(worldStart.Y) - 1;
        int playerBaseX = (int)MathF.Floor(worldStart.X);
        int playerBaseZ = (int)MathF.Floor(worldStart.Z);
        int spawnChunkX = (int)MathF.Floor(worldStart.X / 16.0f);
        int spawnChunkZ = (int)MathF.Floor(worldStart.Z / 16.0f);
        _streamingCenterChunkX = (int)MathF.Floor(spawnPos.X / 16.0f);
        _streamingCenterChunkY = (int)MathF.Floor(spawnPos.Y / 16.0f);
        _streamingCenterChunkZ = (int)MathF.Floor(spawnPos.Z / 16.0f);

        _colonyExploration = new ColonyExplorationBitmask(playerBaseX, playerBaseZ, 256, 256);
        _miniMapHud?.ConfigureColonyExploration(_colonyExploration);

        // 2. Construct Physical Voxel Shelter & Generate Baseline Terrain Chunks centered around (spawnChunkX, spawnChunkZ)
        // The site next to the start position, or the nearest site where the main door opens (VoxelShelterBuilder.ChooseShelterOrigin).
        var (shelterX, shelterY, shelterZ) = VoxelShelterBuilder.ChooseShelterOrigin(_stratigraphy, playerBaseX, playerBaseZ);
        _shelterCenterPos = new Vector3(shelterX, shelterY, shelterZ);
        RefreshDynamicScenarioAnchorsAndBeacons();
        InitializeFluidVfxSite();
        StartEconomyHistory(shelterX, shelterZ); // runs beside the world generation; InitializeEconomy joins it

        var initialMeshes = GenerateInitialWorld(_stratigraphy, spawnChunkX, spawnChunkZ, shelterX, shelterY, shelterZ);

        InitializeShowcaseBarnAndPlankDeck(playerBaseX, playerBaseZ);

        InitializeShelterCrateAndHeroBackpack(shelterX, shelterY, shelterZ);

        InitializeShelterWorkstations(shelterX, shelterY, shelterZ, playerBaseX, groundY, playerBaseZ);

        InitializeHydrologyAndShelterDen(playerBaseX, groundY, playerBaseZ, shelterX, shelterY, shelterZ);

        InitializeCavernFauna(playerBaseX, playerBaseZ);

        InitializeColonistAndShelterMechanisms(shelterX, shelterY, shelterZ);

        InitializeShelterMachineryAndSimulationGrids(shelterX, shelterY, shelterZ);
        InitializeNavigationPortalsAndShafts(shelterY);
        InitializeTalusAndGranularPhysics(shelterY);

        InitializeGeneticsAndPsychologyProfiles();

        InitializeColonistHomeAndTroglodytes(playerBaseX, playerBaseZ);
        SetupFaithAltar();
        SetupProceduralWorkshops();

        InitializeWeatherAndClouds();

        InitializeSkyCreatures(worldStart);

        InitializeCavernBiomesAndColonistLogistics();

        InitializeSimBotExplorer(worldStart);

        InitializeHeroKinematicsAndSnapshot(spawnPos, initialMeshes);

        InitializeVoxelPresentation(initialMeshes);

        InitializeCameraAndOverlays(spawnPos);
        InitializeEmbodiedHero();
        InitializeElementalMagic();
        InitializeHistomapOverlay();

        InitializeHeroMenus();
        SetupBuildingMode();
        SetupElvenSettlement();
        SetupEvolvedLineages();
        InitializeCommandChat();
        try
        {
            SetupCompanions();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Startup] SetupCompanions failed: {ex.Message}");
        }
        SetupHeroFate();
        SetupGrappleAndClimb();
        SetupAutoSave();
        SetupHumanCastle();
        SetupCrab();

        InitializeNarrativeDirector();

        // 8. 3D Voxel Placement Preview Wireframe Cursor, Audio & Splash Particles
        SetupPlacementPreview();
        SetupPlacementAudio();
        SetupFluidSplashParticles();

        InitializeMechanicalPowerAndRailCircuit(playerBaseX, playerBaseZ);

        InitializeSunkenSeaAndApexEcology(playerBaseX, playerBaseZ);
        InitializeCavernEcologyDens();

        PlaceHistoricalRuins(shelterX, shelterZ, worldStart);
        InitializeEconomy();
        InitPhase4RefinedMarkets();

        InitGraduatedEcology();
        InitGraduatedPsychology();
        InitGraduatedGenetics();
        InitGraduatedUnifiedPhysics();
        InitGraduatedAssetStudio();
        InitGraduatedThermalNecro();
        if (!_isRadialHollowEarthMode)
        {
            InitGraduatedProvingGrounds();
            InitProjectGodSites();
        }

        // A saved Hero position away from the world start: load the collision chunks there, as a teleport does.
        if (!_isRadialHollowEarthMode && spawnPos != worldStart) TeleportHero(spawnPos);

        InitPhaseEHeroTraversalCombat();
        InitDirectionalMelee();
        InitPhaseEMobileMounts();
        InitPhaseEFoveatedLod();
        InitOrbProgression();
        InitOrbRescue();
        InitTimelineAndHostLock();
        InitCodexAndConspiracy();
        InitPortalsAndGuild();
        InitCampfireAndAbyss();
        InitManaBossArena();
        InitHollowEarthDimension();
        InitCd5To10AndOcean();
        InitializeCoopAirshipAndGateSync();
        InitMultiplayerPortal();
        InitSkyMirrorBeacon();
        InitEarthPulseLoom();
        InitLodestoneMinecartRail();
        InitAbyssalSoundingHorn();
        InitMagmaVentPressureWheels();
        InitSporeWhisperVine();
        InitFrostLineBrineConduits();
        InitSingingQuartzResonators();
        InitSootWardRunes();
        InitStoneEchoHorn();
        InitFrostRuneChillers();
        InitBioluminescentSporeLanterns();
        InitLodestoneBrineSiphons();
        InitBarometricCavernWhistles();
        InitAetherLevitationAnchor();
        InitAlchemicalBrineCrystallizers();
        InitLodestoneChillWheels();
        InitFrictionRuneHarvesters();
        InitResonantFrostChimes();
        InitLodestonePillarWards();
        InitQuicksilverRuneGaskets();
        InitEmberBrineRuneCells();
        InitSingingLodestonePumps();
        InitGlacialAetherConduits();
        InitAetherStormSails();
        InitLodestoneHeatValves();
        InitRunicLeylineAccumulators();
        InitAstralTideChronometers();
        InitializeWyrmfireBellowsForges();
        InitializeStarlightPrismaticBeacons();
        InitializeMithrilAqueductSiphons();
        InitializeSylvanAmberResonators();
        InitializeObsidianPrismGates();
        InitializeGlacierBrineWaterwheels();
        InitBasaltBellowsOrgans();
        InitMoonstoneDewCondensers();
        InitCinderCrucibleKilns();
        InitStarIronAstrolabes();
        InitRunestoneTideWeirs();
        InitAmberFumeAlembics();
        InitQuicksilverPendulumClocks();
        InitBasaltSlagGranulators();
        InitObsidianTuningMonoliths();
        InitMithrilBellowsPumps();
        InitRuneforgeSteamHammers();
        InitGlacialBrineSluices();
        InitAetherKilnRetorts();
        InitBasaltUpdraftVanes();
        InitMagmaSiphonWheels();
        InitRunestoneResonanceBells();
        if (_isRadialHollowEarthMode)
        {
            InitRadialHollowEarth();
        }
        InitializeGlitchPatrol(IsRadialHollowEarthActive, _config.SeedString ?? CanonicalTestSeedString);

        // 9. Start background deterministic simulation worker thread
        StartSimulationWorker();

        InitializeSimdMesherStats();

        CheckMainWorldAutoCaptureArgs();
        SyncPreSpawnGateAfterStartupArgs();

        GD.Print($"[Chimera] Voxel World Ready! Total Greedy Quads: {_totalQuads}, Triangles: {_totalTriangles}");
    }

    private void InitializeFluidVfxSite()
    {
        if (_fluidVfxSite == null || _voxelWorld == null || _stratigraphy == null) return;
        Vector3? fluidVfxSpawn = ResolveTestScenarioSpawn("fluid_vfx");
        if (fluidVfxSpawn.HasValue)
        {
            _fluidVfxSite.EnsureSiteBuilt((int)MathF.Floor(fluidVfxSpawn.Value.X), (int)MathF.Floor(fluidVfxSpawn.Value.Z), _voxelWorld, _stratigraphy);
        }
    }

    private void RefreshDynamicScenarioAnchorsAndBeacons()
    {
        _scenarioNavigator?.ConfigureDynamicSpawns(ResolveTestScenarioSpawn);

        if (_beaconManager != null)
        {
            Vector3 GroundedBeacon(float dx, float dz, float yOffset = 1.6f)
            {
                float bx = _shelterCenterPos.X + dx;
                float bz = _shelterCenterPos.Z + dz;
                float by = _stratigraphy != null
                    ? _stratigraphy.GetContinuousSurfaceElevation(bx, bz) + yOffset
                    : _shelterCenterPos.Y + yOffset;
                return new Vector3(bx, by, bz);
            }

            // De-clustered landscape-grounded beacon ring (Hook #2: eliminates central ±5m beam blob over Shelter)
            _beaconManager.RegisterOrUpdateBeacon("shelter", "🏰 DWARVEN SHELTER", _shelterCenterPos + new Vector3(0, 1.4f, 0), new Color(1.0f, 0.78f, 0.15f));
            _beaconManager.RegisterOrUpdateBeacon("forge", "⚒️ FORGE & ANVIL", GroundedBeacon(14.0f, 10.0f), new Color(1.0f, 0.15f, 0.25f));
            _beaconManager.RegisterOrUpdateBeacon("rail", "🚂 MINECART RAIL CIRCUIT", GroundedBeacon(-22.0f, 18.0f), new Color(0.9f, 0.8f, 0.2f));
            _beaconManager.RegisterOrUpdateBeacon("interior", "🏛️ PROCEDURAL INTERIORS", GroundedBeacon(26.0f, 24.0f), new Color(0.75f, 0.65f, 0.95f));
            _beaconManager.RegisterOrUpdateBeacon("shaft", "🌀 VERTICAL SHAFT", GroundedBeacon(30.0f, -28.0f), new Color(0.85f, 0.2f, 1.0f));
            _beaconManager.RegisterOrUpdateBeacon("kinematics", "🦴 PROCEDURAL KINEMATICS", GroundedBeacon(42.0f, -6.0f), new Color(0.25f, 0.65f, 1.0f));
            _beaconManager.RegisterOrUpdateBeacon("dam", "🌊 HYDRAULIC DAM", GroundedBeacon(-44.0f, 32.0f), new Color(0.0f, 0.85f, 1.0f));
            _beaconManager.RegisterOrUpdateBeacon("talus", "⛰️ TALUS AVALANCHE", GroundedBeacon(-38.0f, -44.0f), new Color(1.0f, 0.45f, 0.25f));
            _beaconManager.RegisterOrUpdateBeacon("crack", "⚡ STRUCTURAL CRACK LATTICE", GroundedBeacon(-56.0f, -8.0f), new Color(1.0f, 0.85f, 0.2f));
            _beaconManager.RegisterOrUpdateBeacon("magic", "✨ ARCANE MATRIX", GroundedBeacon(48.0f, 36.0f), new Color(0.85f, 0.45f, 1.0f));
            _beaconManager.RegisterOrUpdateBeacon("thermo", "🔥 THERMAL THERMODYNAMICS", GroundedBeacon(56.0f, -42.0f), new Color(1.0f, 0.45f, 0.1f));
            _beaconManager.RegisterOrUpdateBeacon("smooth", "🌐 ALPINE RIDGE OVERLOOK", GroundedBeacon(4.0f, 62.0f), new Color(0.35f, 0.95f, 0.65f));
            _beaconManager.RegisterOrUpdateBeacon("river", "🏞️ RIVER GORGE", GroundedBeacon(-64.0f, -54.0f), new Color(0.25f, 0.75f, 1.0f));

            // Subterranean expedition beacons offset horizontally so columns never stack on Shelter
            _beaconManager.RegisterOrUpdateBeacon("cavern1", "🍄 FUNGAL GROTTO", new Vector3(_shelterCenterPos.X + 20.0f, _shelterCenterPos.Y - 25.0f, _shelterCenterPos.Z - 20.0f), new Color(0.2f, 0.95f, 0.45f));
            _beaconManager.RegisterOrUpdateBeacon("cavern2", "🌊 SUNKEN SEA", new Vector3(_shelterCenterPos.X - 28.0f, _shelterCenterPos.Y - 50.0f, _shelterCenterPos.Z + 18.0f), new Color(0.25f, 0.65f, 1.0f));
            _beaconManager.RegisterOrUpdateBeacon("cavern3", "🌋 MAGMA CALDERA", new Vector3(_shelterCenterPos.X + 32.0f, _shelterCenterPos.Y - 65.0f, _shelterCenterPos.Z + 28.0f), new Color(1.0f, 0.35f, 0.05f));
        }
    }

    private Vector3 ResolveCavernFloraGroveSpawn()
    {
        if (_cavernBiomeTensor != null && _voxelWorld != null)
        {
            int ox = (int)MathF.Floor(_shelterCenterPos.X);
            int oz = (int)MathF.Floor(_shelterCenterPos.Z);
            int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ox, oz) : (int)MathF.Floor(_shelterCenterPos.Y);
            var anchor = _cavernBiomeTensor.FindSafeExpeditionAnchor(_voxelWorld, ox, oz, surfY, 1, searchRadius: 24);
            if (anchor.RequiresPocketCarve)
            {
                CavernBiomeTensorEngine.EnsureSafeExpeditionPocket(_voxelWorld, in anchor);
                _needsRemesh = true;
            }
            return new Vector3(anchor.X + 0.5f, anchor.Y + 0.1f, anchor.Z + 0.5f);
        }
        return new Vector3(_sporeLightAnchorPos.X, _sporeLightAnchorPos.Y, _sporeLightAnchorPos.Z - 1.5f);
    }
}
