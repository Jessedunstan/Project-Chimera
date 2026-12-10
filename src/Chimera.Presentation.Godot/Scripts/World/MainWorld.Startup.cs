using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Brewing;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Granular;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Macro.Interiors;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Construction;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Core.WorldGen.MacroGeometry;
using Chimera.Core.Logistics;
using Chimera.Core.Director;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Scripts.Voxel;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Staging.AssetStudio;
using Chimera.Staging.GranularMechanics;
using Chimera.Staging.HypergraphGenetics;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Start of the scene: _Ready makes the world, the simulation objects and the scene nodes. Also the test scenario spawn points.
/// </summary>
public partial class MainWorld
{
    public Vector3? ResolveTestScenarioSpawn(string testName)
    {
        float sx = _shelterCenterPos.X;
        float sy = _shelterCenterPos.Y;
        float sz = _shelterCenterPos.Z;

        Vector3 GroundedAnchor(float dx, float dz, float yOffset = 1.6f)
        {
            float bx = sx + dx;
            float bz = sz + dz;
            float by = _stratigraphy != null
                ? _stratigraphy.GetContinuousSurfaceElevation(bx, bz) + yOffset
                : sy + yOffset;
            return new Vector3(bx, by, bz);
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
            "crossbow" or "ballistics" or "range" or "30" => new Vector3(sx, sy + 1.2f, sz - 5.0f),
            "psychology" or "colonist" or "thoughts" or "pawn" or "32" => new Vector3(_creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Position.X : sx + 2.0f, (_creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Position.Y : sy) + 0.2f, _creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Position.Z : sz + 2.0f),
            "hoist" or "winch" or "cable" or "33" or "shaft" => GroundedAnchor(30.0f, -28.0f),
            "bridge" or "drawbridge" or "atomsmasher" => GroundedAnchor(10.0f, -10.0f),
            "siege" or "catapult" or "ballista" => GroundedAnchor(16.0f, -14.0f),
            "chasm" or "karst" or "sinkhole" or "ravine" => new Vector3(sx + 8.0f, sy + 2.0f, sz - 16.0f),
            "interior" or "cantilever" or "grammar" or "room" => GroundedAnchor(26.0f, 24.0f),
            "kinematics" or "ik" or "spine" or "vertebral" or "25" => GroundedAnchor(42.0f, -6.0f),
            "waterwheel" => new Vector3(sx - 11.5f, _stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)sx - 8, (int)sz + 4) + 2.2f : sy + 1.2f, sz + 4.0f),
            "spore" or "bioluminescence" or "grotto" or "36" => ResolveCavernFloraGroveSpawn(),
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
            "tree_notch" or "notch" => new Vector3(sx - 8.0f, sy + 1.2f, sz - 6.0f),
            "gaussian_foliage" or "foliage" => new Vector3(sx - 10.0f, sy + 1.2f, sz - 4.0f),
            "lbm_wind" or "wind" => new Vector3(sx, sy + 3.0f, sz),
            "sh_radiance" or "radiance" => new Vector3(sx, sy + 1.2f, sz),
            "seismic_shock" or "shock" => new Vector3(sx, sy + 1.2f, sz),
            "spire" or "necromancer" or "tower" => _chronicleGenerator.Spires != null && _chronicleGenerator.Spires.Length > 0 ? new Vector3(_chronicleGenerator.Spires[0].LocationX, _chronicleGenerator.Spires[0].LocationY + 1.0f, _chronicleGenerator.Spires[0].LocationZ + 5.0f) : new Vector3(sx, sy + 20.0f, sz),
            "sky" or "atmosfar" or "malachor" or "leviathan" or "46" => FindNearestSkyIslandPoint() + new Vector3(-12f, 5f, -12f),
            "spawn" or "colony" or "surface" or "shelter" => new Vector3(sx, sy + 1.2f, sz),
            _ => null
        };
    }

    public override void _Ready()
    {
        _config = GameManager.ActiveConfig;
        var allCmdArgs = new List<string>(OS.GetCmdlineArgs());
        allCmdArgs.AddRange(OS.GetCmdlineUserArgs());
        for (int i = 0; i < allCmdArgs.Count; i++)
        {
            var arg = allCmdArgs[i];
            if (arg.StartsWith("--seed=", StringComparison.OrdinalIgnoreCase))
            {
                string seedStr = arg["--seed=".Length..];
                ulong parsedSeed = WorldConfig.HashSeed(seedStr);
                _config = new WorldConfig(parsedSeed, seedStr, _config.RenderDistanceChunks, _config.CavernDensity);
                GameManager.ActiveConfig = _config;
            }
            else if (arg.Equals("--seed", StringComparison.OrdinalIgnoreCase) && i + 1 < allCmdArgs.Count)
            {
                string seedStr = allCmdArgs[i + 1];
                ulong parsedSeed = WorldConfig.HashSeed(seedStr);
                _config = new WorldConfig(parsedSeed, seedStr, _config.RenderDistanceChunks, _config.CavernDensity);
                GameManager.ActiveConfig = _config;
            }

            if (arg.Equals("--smooth", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--mesher=smooth", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--dualcontour", StringComparison.OrdinalIgnoreCase))
            {
                _initialMesherSmooth = true;
            }
            else if (arg.Equals("--blocky", StringComparison.OrdinalIgnoreCase) ||
                     arg.Equals("--mesher=blocky", StringComparison.OrdinalIgnoreCase))
            {
                _initialMesherSmooth = false;
            }
        }
        GD.Print($"[Chimera] Initializing Infinite Voxel World (Seed: '{_config.SeedString}', 0x{_config.Seed:X16}, RenderDist: {_config.RenderDistanceChunks})...");

        _stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: _config.Seed);
        int spireX = (int)((long)(_config.Seed % 65UL) - 32L) + 48;
        int spireZ = (int)((long)((_config.Seed >> 8) % 65UL) - 32L) - 48;
        int spireY = _stratigraphy.GetSurfaceElevation(spireX, spireZ);
        _activeGrimoireSlab = DfNecromancerGrimoireEngine.GenerateGrimoireSlab(_config.Seed, 666u, 0UL);
        _chronicleGenerator.GenerateWorldHistory(_historicalLedger, worldSeed: _config.Seed, totalYears: 2000, necromancerTowerX: spireX, necromancerTowerY: spireY, necromancerTowerZ: spireZ);
        DfNecromancerGrimoireEngine.RecordTowerAndGrimoireInLiveLedger(_historicalLedger, in _activeGrimoireSlab, spireX, spireY, spireZ, 1995);
        GD.Print($"[Chimera.History] Generated 2,000 years of world history: {_historicalLedger.Count} chronicle events, {_chronicleGenerator.Civilizations.Length} civilizations, {_chronicleGenerator.Artifacts.Length} artifacts, {_chronicleGenerator.Spires.Length} spires, Outsiders w/ Sky Nomad Tech: {_chronicleGenerator.OutsidersWithSkyTechCount}/4.");
        _cavernGen = new DfCavernStratigraphyGenerator(worldSeed: _config.Seed, cavernScale: _config.CavernScale);
        _macroGeometryGen = new MacroGeometryVolumeGenerator(_config.Seed);
        _fluvialDrainageGraph = _macroGeometryGen.CreateAndSolveDrainageGraph(-256, -256, 512, 512);
        _streamer = new VoxelChunkStreamer(_config);

        _horizonSkirtRenderer = new HorizonTerrainSkirtRenderer();
        _horizonSkirtRenderer.Configure(_stratigraphy, _config.RenderDistanceChunks, _config.WaterSeaLevelY);
        AddChild(_horizonSkirtRenderer);

        // Asynchronously scan immediate region for geological formations to populate predictive landmark pre-cache
        Task.Run(() =>
        {
            try
            {
                var scanner = new GeologicalFormationScanner(_config.Seed);
                int r = Math.Min(_config.RenderDistanceChunks + 8, 24);
                var scanResult = scanner.Scan(-r, r, -r, r, FormationType.All);
                int rawCount = scanResult.Formations.Count;
                var rawEntries = new LandmarkChunkEntry[rawCount];
                var deClustered = new LandmarkChunkEntry[rawCount];
                for (int i = 0; i < rawCount; i++)
                {
                    rawEntries[i] = scanResult.Formations[i].ToLandmarkEntry();
                }

                int accepted = VoxelChunkStreamer.ResolveBlueNoiseDeClusteredCandidates(
                    rawEntries,
                    deClustered,
                    _config.Seed,
                    exclusionRadiusChunks: 2.5f,
                    maxPotentialThreshold: 1.25f);

                for (int i = 0; i < accepted; i++)
                {
                    _streamer.TryRegisterDeClusteredLandmark(
                        in deClustered[i],
                        exclusionRadiusChunks: 2.5f,
                        maxPotentialThreshold: 1.25f);
                }

                GD.Print($"[Chimera] Seed Cartographer Pre-Cache (Recipe 7 Blue-Noise): De-clustered {rawCount} -> {_streamer.LandmarkCount} landmark formations for predictive streaming.");
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[Chimera] Landmark pre-cache failed: {ex.Message}");
            }
        });

        SetupEnvironment();
        SetupLighting();
        SetupCavernSporeParticles();
        SetupHud();
        SetupPauseMenu();
        SetupAudio();

        _voxelWorld = new VoxelWorld();
        _mesher = _initialMesherSmooth
            ? new Chimera.Core.Voxels.DualContouring.DualContourMesher(_stratigraphy)
            : new GreedyVoxelMesher();
        _fogOfWar = new SubterraneanFogOfWarEngine(_voxelWorld, maxRayRadius: 14);
        _miniMapHud?.Initialize(_config.Seed, _cavernGen, _fogOfWar);
        _miniMapHud?.ConfigureDiplomacyRadar(_chronicleGenerator.Civilizations, _chronicleGenerator.Spires, _historicalLedger);
        _pathfinder = new VoxelPathfinder();
        _subterraneanFlora = new DfSubterraneanEcosystemEngine(144, 192, 144);
        _subterraneanFlora.InoculateCaverns();

        // 1. Resolve Player Spawn Point first so initial chunk generation & shelter construction center around the player
        Vector3 spawnPos;
        if (PlayerSessionPersistence.TryLoadSession(_config.Seed, out var savedSession))
        {
            int savedSurfaceY = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(savedSession.PositionX), (int)MathF.Floor(savedSession.PositionZ));
            // Guard against stale sessions that saved while falling in unstreamed air
            if (MathF.Abs(savedSession.PositionY - (savedSurfaceY + 1.0f)) <= 24.0f && savedSession.PositionY > 8.0f)
            {
                spawnPos = new Vector3(savedSession.PositionX, savedSession.PositionY, savedSession.PositionZ);
                _activeHotbarSlot = savedSession.ActiveHotbarSlot;
            }
            else
            {
                var resolved = SpawnPointResolver.FindSafeSurfaceSpawn(_stratigraphy, _config.Seed, SpawnPointResolver.DefaultSpawnRadiusMeters);
                spawnPos = new Vector3(resolved.X, resolved.Y, resolved.Z);
            }
        }
        else
        {
            var resolved = SpawnPointResolver.FindSafeSurfaceSpawn(_stratigraphy, _config.Seed, SpawnPointResolver.DefaultSpawnRadiusMeters);
            spawnPos = new Vector3(resolved.X, resolved.Y, resolved.Z);
        }

        int groundY = (int)MathF.Floor(spawnPos.Y) - 1;
        int playerBaseX = (int)MathF.Floor(spawnPos.X);
        int playerBaseZ = (int)MathF.Floor(spawnPos.Z);
        int spawnChunkX = (int)MathF.Floor(spawnPos.X / 16.0f);
        int spawnChunkY = (int)MathF.Floor(spawnPos.Y / 16.0f);
        int spawnChunkZ = (int)MathF.Floor(spawnPos.Z / 16.0f);
        _streamingCenterChunkX = spawnChunkX;
        _streamingCenterChunkY = spawnChunkY;
        _streamingCenterChunkZ = spawnChunkZ;

        _colonyExploration = new ColonyExplorationBitmask(playerBaseX, playerBaseZ, 256, 256);
        _miniMapHud?.ConfigureColonyExploration(_colonyExploration);

        // 2. Construct Physical Voxel Shelter & Generate Baseline Terrain Chunks centered around (spawnChunkX, spawnChunkZ)
        int shelterX = playerBaseX + 6;
        int shelterZ = playerBaseZ + 6;
        int shelterY = _stratigraphy.GetSurfaceElevation(shelterX, shelterZ);
        _shelterCenterPos = new Vector3(shelterX, shelterY, shelterZ);
        RefreshDynamicScenarioAnchorsAndBeacons();

        var initialMeshes = GenerateInitialWorld(_stratigraphy, spawnChunkX, spawnChunkZ, shelterX, shelterY, shelterZ);

        // 2.0b Hybrid Detonate x Teardown Showcase Barn + Commander 1x4x40 Plank Deck ([T] /detonate, /tornado, /deck, /barn)
        // Spawned AFTER GenerateInitialWorld so all 4 authoritative woods sample real VoxelWorld moisture & weather!
        float initialWeatherMoisture = ComputeAmbientWeatherMoisture01();
        int barnX = playerBaseX - 7;
        int barnZ = playerBaseZ + 5;
        int barnY = _stratigraphy.GetSurfaceElevation(barnX, barnZ) + 1;
        _showcaseBarnOrigin = new System.Numerics.Vector3(barnX, barnY, barnZ);
        _detonateEngine.SetGroundPlaneY(barnY);
        _detonateEngine.SpawnShowcaseBarn(_showcaseBarnOrigin, _voxelWorld, initialWeatherMoisture);

        int deckX = barnX + 8;
        int deckZ = barnZ;
        int deckY = _stratigraphy.GetSurfaceElevation(deckX, deckZ) + 1;
        _plankDeckOrigin = new System.Numerics.Vector3(deckX, deckY, deckZ);
        _detonateEngine.SpawnCommanderPlankDeck(_plankDeckOrigin, _voxelWorld, initialWeatherMoisture);

        _detonatePresenter = new DetonateDestructionPresenter();
        AddChild(_detonatePresenter);
        _detonatePresenter.SyncFromEngine(_detonateEngine);

        // 2a. Physical Colony Storage Crate & Hero Expedition Backpack (Law I, IV, VIII, IX & X)
        int crateX = shelterX - 1;
        int crateY = shelterY + 1;
        int crateZ = shelterZ + 1;
        _shelterStorageCrate = new SimItemContainer(
            containerId: 501,
            name: new FixedString64("Colony Oak Storage Crate"),
            capacity: 18,
            maxWeightKg: 200.0f,
            voxelX: crateX,
            voxelY: crateY,
            voxelZ: crateZ);

        // Pre-populate shelter crate with initial colonial survival supplies
        var initialAxe = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.SteelBattleaxe, quality: SimItemQuality.Fine);
        _shelterStorageCrate.TryInsertItem(ref initialAxe, out _);
        var initialSpore = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.BioluminescentSporePod, quality: SimItemQuality.Standard);
        _shelterStorageCrate.TryInsertItem(ref initialSpore, out _);
        var initialBread = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.HardtackDwarfBread, quality: SimItemQuality.Standard);
        _shelterStorageCrate.TryInsertItem(ref initialBread, out _);
        var initialBlock = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.GraniteVoxelBlock, quality: SimItemQuality.Standard);
        _shelterStorageCrate.TryInsertItem(ref initialBlock, out _);

        // Initialize Hero Backpack
        _heroBackpack = new SimItemContainer(
            containerId: 101,
            name: new FixedString64("Hero Expedition Backpack"),
            capacity: 18,
            maxWeightKg: 80.0f);

        var initialTorch = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.MinersSafetyTorch, quality: SimItemQuality.Standard);
        _heroBackpack.TryInsertItem(ref initialTorch, out _);
        var initialSpade = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.ExcavationSpade, quality: SimItemQuality.Standard);
        _heroBackpack.TryInsertItem(ref initialSpade, out _);

        // 2b. Physical In-World Dwarven Forge & Crafting Workstation (Law I, IV, VIII & IX)
        _forgeStation = DwarvenForgeStation.CreateDefault(shelterX, shelterY, shelterZ);
        _blastFurnaceStation = DwarvenBlastFurnaceStation.CreateDefault(shelterX, shelterY, shelterZ);
        _alembicStation = DwarvenAlembicStation.CreateDefault(shelterX, shelterY, shelterZ);
        _dfBrewingVats[0] = DfBrewingEngine.CreateVat(1, DfBeverageType.DwarvenWine, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
        _dfBrewingVats[1] = DfBrewingEngine.CreateVat(2, DfBeverageType.DwarvenBeer, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
        _dfBrewingVats[2] = DfBrewingEngine.CreateVat(3, DfBeverageType.DwarvenAle, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
        _dfBrewingVats[3] = DfBrewingEngine.CreateVat(4, DfBeverageType.DwarvenRum, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
        _tradeDepotState = DwarvenTradeDepotStation.CreateDefault(new SVector3(shelterX + 6, shelterY + 1, shelterZ + 2));
        DwarvenTradeDepotStation.ArriveCaravan(ref _tradeDepotState, DfCaravanSeason.AutumnDwarves);
        DwarvenTradeDepotStation.DepositItem(ref _tradeDepotState, (ushort)TradeCommodityKind.DwarvenAle, 15, 18.0f, 2.0f);
        DwarvenTradeDepotStation.DepositItem(ref _tradeDepotState, (ushort)TradeCommodityKind.MetalIngotBronze, 8, 22.0f, 8.8f);
        _activeCaravan = new DfCaravanRecord(1, DfCaravanSeason.AutumnDwarves, 5000.0f);
        _activeTradeAgreement = new DfTradeAgreement((ushort)TradeCommodityKind.DwarvenAle, 1.45f, 20);
        _activeMerchantEthics = DfEntityEthicProfile.CreateDwarvenEthics();
        _thermocoupleState = GeothermalThermocoupleEngine.CreateDefault(new SVector3(shelterX + 3, shelterY + 1, shelterZ + 3), gridComponentId: 200);
        _heroCrossbow = CrossbowBallisticEngine.CreateCrossbow(new SVector3(playerBaseX, groundY + 1.6f, playerBaseZ), initialBolts: 20);
        _sluiceGateState = AquiferDrainageEngine.CreateSluiceGate(new SVector3(shelterX - 5, shelterY + 1, shelterZ + 4), MaterialId.MetalBronze, DrainageConduitKind.DeepSumpSpillway);
        _siphonTrapState = AquiferDrainageEngine.CreateSiphonTrap(new SVector3(shelterX - 4, shelterY + 2, shelterZ + 4), externalWaterHeadMeters: 4.5f);
        _flumeEngineState = TorricelliSluiceFlumeEngine.CreateDefault(new SVector3(shelterX - 5, shelterY + 1, shelterZ + 4));
        _flumeSegments = new FlumeChuteSegmentState[3];
        for (int i = 0; i < 3; i++)
        {
            _flumeSegments[i].Position = new SVector3(shelterX - 5 - (i + 1), shelterY + 1, shelterZ + 4);
            _flumeSegments[i].WaterDepthMeters = 0.0f;
            _flumeSegments[i].IsActive = 0;
            _flumeSegments[i].IsAlluvialDelivery = (byte)(i == 2 ? 1 : 0);
        }
        _waterwheelState = OvershotWaterwheelKineticsEngine.CreateDefault(new SVector3(shelterX - 7, shelterY + 2, shelterZ + 4));

        // 2c. Populate Subterranean Hydrology & Flora Engines procedurally anchored around player spawn coordinates
        _hydrologyOffsetX = playerBaseX - (HydrologySizeX / 2);
        _hydrologyOffsetY = groundY - 48;
        _hydrologyOffsetZ = playerBaseZ - (HydrologySizeZ / 2);
        _floraOffsetX = playerBaseX - 64;
        _floraOffsetY = groundY - 64;
        _floraOffsetZ = playerBaseZ - 64;

        _hydrologyEngine = new DfSubterraneanHydrologyEngine(HydrologySizeX, HydrologySizeY, HydrologySizeZ);
        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(_hydrologyEngine, _voxelWorld, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);

        var denPos = new SVector3(shelterX + 2, shelterY + 1, shelterZ + 2);
        _surfaceDen = new ShelterDen("DEN_SURFACE_ALPHA", "ROOM_SURFACE", denPos, maxCapacity: 4);
        _evacuationController = new ShelterEvacuationController();
        _evacuationController.RegisterDen(_surfaceDen);

        _hazardCycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 600);
        _ecologyRealizer = new EcologyRealizer();

        _creatureAgents = new CreatureAgent[10];
        _agentStates = new RealizedBehaviorState[4];

        // Apex Predator: Red, large, aggressive, hungry
        _creatureAgents[0] = new CreatureAgent
        {
            EntityId = 101,
            SpeciesId = (byte)CreatureSpeciesId.RedLizardApex,
            Trophic = TrophicLevel.ApexPredator,
            Position = new SVector3(playerBaseX + 16, _stratigraphy.GetSurfaceElevation(playerBaseX + 16, playerBaseZ + 16) + 1, playerBaseZ + 16),
            HeadingRadians = 0.0f,
            BodySizeSlider = 1.6f,
            BaseMassKg = 75.0f,
            BioluminescenceSlider = 0.8f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.95f, 0.2f, 0.2f),
            Hunger = 0.8f,
            Fear = 0.0f,
            Aggression = 0.9f,
            IsPawn = false,
            Mood = 0.5f,
            IsAlive = true
        };

        _redApexLizard = CavernLizardEcologyEngine.CreateLizard(101, CavernLizardKind.RedApex, _creatureAgents[0].Position, _creatureAgents[0].HeadingRadians);
        _pinkClimberLizard = CavernLizardEcologyEngine.CreateLizard(109, CavernLizardKind.PinkClimber, new SVector3(playerBaseX + 8, _stratigraphy.GetSurfaceElevation(playerBaseX + 8, playerBaseZ + 10) + 1, playerBaseZ + 10), 1.57f);
        _redLizardBody = new KinematicBodyState { Position = _redApexLizard.Position, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };
        _pinkLizardBody = new KinematicBodyState { Position = _pinkClimberLizard.Position, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };

        var whiteLizardPos = new SVector3(playerBaseX + 14, _stratigraphy.GetSurfaceElevation(playerBaseX + 14, playerBaseZ + 8) + 1, playerBaseZ + 8);
        _creatureAgents[8] = new CreatureAgent
        {
            EntityId = 110,
            SpeciesId = (byte)CreatureSpeciesId.WhiteLizard,
            Trophic = TrophicLevel.ApexPredator,
            Position = whiteLizardPos,
            HeadingRadians = 0.6f,
            BodySizeSlider = 0.72f,
            BaseMassKg = 22.0f,
            BioluminescenceSlider = 0.0f,
            ChromaticAdaptationRate = 1.0f,
            BaseColorRgb = new SVector3(0.85f, 0.85f, 0.85f),
            Hunger = 0.4f,
            Fear = 0.1f,
            Aggression = 0.75f,
            IsPawn = false,
            Mood = 0.5f,
            IsAlive = true
        };
        _whiteLizardBody = new KinematicBodyState { Position = whiteLizardPos, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };

        var cyanLizardPos = new SVector3(playerBaseX + 10, _stratigraphy.GetSurfaceElevation(playerBaseX + 10, playerBaseZ + 14) + 1, playerBaseZ + 14);
        _creatureAgents[9] = new CreatureAgent
        {
            EntityId = 111,
            SpeciesId = (byte)CreatureSpeciesId.CyanLizard,
            Trophic = TrophicLevel.ApexPredator,
            Position = cyanLizardPos,
            HeadingRadians = -0.8f,
            BodySizeSlider = 0.70f,
            BaseMassKg = 20.0f,
            BioluminescenceSlider = 0.45f,
            ChromaticAdaptationRate = 0.0f,
            BaseColorRgb = new SVector3(0.0f, 0.90f, 1.0f),
            Hunger = 0.5f,
            Fear = 0.05f,
            Aggression = 0.85f,
            IsPawn = false,
            Mood = 0.6f,
            IsAlive = true
        };
        _cyanLizardBody = new KinematicBodyState { Position = cyanLizardPos, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };

        // Primary Consumer 1 (Prey): Green, herbivore, agile
        _creatureAgents[1] = new CreatureAgent
        {
            EntityId = 102,
            SpeciesId = (byte)CreatureSpeciesId.GreenLizard,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new SVector3(playerBaseX + 12, _stratigraphy.GetSurfaceElevation(playerBaseX + 12, playerBaseZ + 6) + 1, playerBaseZ + 6),
            HeadingRadians = 1.0f,
            BodySizeSlider = 0.6f,
            BaseMassKg = 12.0f,
            BioluminescenceSlider = 0.3f,
            ChromaticAdaptationRate = 0.02f,
            BaseColorRgb = new SVector3(0.2f, 0.85f, 0.3f),
            Hunger = 0.1f,
            Fear = 0.2f,
            Aggression = 0.0f,
            IsPawn = false,
            Mood = 0.8f,
            IsAlive = true
        };

        // Primary Consumer 2 (Prey): Cyan, herbivore
        _creatureAgents[2] = new CreatureAgent
        {
            EntityId = 103,
            SpeciesId = (byte)CreatureSpeciesId.Batfly,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new SVector3(playerBaseX + 5, _stratigraphy.GetSurfaceElevation(playerBaseX + 5, playerBaseZ + 13) + 1, playerBaseZ + 13),
            HeadingRadians = 2.2f,
            BodySizeSlider = 0.5f,
            BaseMassKg = 9.0f,
            BioluminescenceSlider = 0.4f,
            ChromaticAdaptationRate = 0.02f,
            BaseColorRgb = new SVector3(0.2f, 0.7f, 0.95f),
            Hunger = 0.2f,
            Fear = 0.15f,
            Aggression = 0.0f,
            IsPawn = false,
            Mood = 0.75f,
            IsAlive = true
        };

        // Secondary Consumer / Scavenger: Yellow/Amber
        _creatureAgents[3] = new CreatureAgent
        {
            EntityId = 104,
            SpeciesId = (byte)CreatureSpeciesId.CavernQuadruped,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX + 3, _stratigraphy.GetSurfaceElevation(playerBaseX + 3, playerBaseZ + 3) + 1, playerBaseZ + 3),
            HeadingRadians = -1.2f,
            BodySizeSlider = 0.9f,
            BaseMassKg = 28.0f,
            BioluminescenceSlider = 0.5f,
            ChromaticAdaptationRate = 0.03f,
            BaseColorRgb = new SVector3(0.95f, 0.75f, 0.15f),
            Hunger = 0.4f,
            Fear = 0.3f,
            Aggression = 0.2f,
            IsPawn = false,
            Mood = 0.6f,
            IsAlive = true
        };

        // Colonist Humanoid Pawn (RimWorld Micro-Psychology & 3D Voxel Rig)
        _colonistNeeds = new PawnNeedTracker(entityId: 201);
        _colonistHealth = PawnHealthSet.CreateFresh();
        _colonistMental = new AdvancedMentalBreakSystem();
        _colonistJobDriver = new PawnJobDriver3D();
        _colonistVisualThought = ColonistVisualThoughtEngine.CreateDefault(201, new SVector3(shelterX + 2, shelterY + 2.2f, shelterZ + 2));
        _timberCrossBeam = StructuralTimberFramingEngine.CreateJoint(new SVector3(shelterX - 2, shelterY + 3, shelterZ - 2), FramingJointKind.HorizontalCrossBeam, MaterialId.WoodOak, isGrounded: false, spanMeters: 3.0f);
        _kneeBraceJoint = StructuralTimberFramingEngine.CreateJoint(new SVector3(shelterX - 2, shelterY + 2, shelterZ - 2), FramingJointKind.DiagonalKneeBrace, MaterialId.WoodOak, isGrounded: true, spanMeters: 1.4f);
        _keystoneArchJoint = StructuralTimberFramingEngine.CreateJoint(new SVector3(shelterX - 3, shelterY + 4, shelterZ + 2), FramingJointKind.VoussoirArchKeystone, MaterialId.RockGranite, isGrounded: false, spanMeters: 4.0f);
        _entrancePressurePlate = RunicMechanicalNetworkEngine.CreateDevice(new SVector3(shelterX + 2, shelterY, shelterZ + 5), MechanicalDeviceKind.PressurePlate, MaterialId.RockGranite, linkedTargetIndex: 1, thresholdMassKg: 45.0f);
        _perimeterSpikeTrap = RunicMechanicalNetworkEngine.CreateDevice(new SVector3(shelterX + 2, shelterY, shelterZ + 6), MechanicalDeviceKind.SprungSpikeTrap, MaterialId.MetalSteel);
        _defenseLever = RunicMechanicalNetworkEngine.CreateDevice(new SVector3(shelterX + 3, shelterY + 1, shelterZ + 5), MechanicalDeviceKind.LeverActuator, MaterialId.MetalBronze, linkedTargetIndex: 1);
        _activeSporeEmitterCount = 0;
        _sporeLightAnchorPos = new SVector3(shelterX - 1.5f, shelterY + 1.6f, shelterZ + 2.5f);
        _sporeBioluminescentLight = new OmniLight3D
        {
            Name = "SporeBioluminescenceLight",
            Position = new Vector3(_sporeLightAnchorPos.X, _sporeLightAnchorPos.Y, _sporeLightAnchorPos.Z),
            LightColor = new Color(0.12f, 0.58f, 0.72f),
            LightEnergy = 2.8f,
            OmniRange = 5.5f,
            OmniAttenuation = 1.0f,
            ShadowEnabled = false
        };
        AddChild(_sporeBioluminescentLight);
        _anvilInscription = RunicAnvilInscriptionEngine.CreateInscription(301, DwarvenRuneKind.RuneOfCleaving, new SVector3(shelterX + 1, shelterY + 1, shelterZ + 1));
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 155.0f);
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 160.0f);
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 150.0f);
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 165.0f);
        _shelterTrackSwitch = MinecartTrackSwitchingEngine.CreateSwitch(shelterX + 4, shelterY, shelterZ + 6, TrackSwitchDirection.TurnoutDivergent, BrakeRailKind.FrictionBrakeHeavy, linkedDeviceId: 2);
        var testCart = new DfMinecart(1, 100, emptyMassKg: 250.0f, cargoMassKg: 50.0f, new SVector3(shelterX + 4, shelterY, shelterZ + 6), new SVector3(6.0f, 0.0f, 0.0f));
        MinecartTrackSwitchingEngine.ApplyBrakeRailRetardation(ref _shelterTrackSwitch, ref testCart, 0.4f);

        _shelterCableHoist = new CableHoistDescriptor
        {
            HoistId = 1,
            HeadframeSheavePos = new SVector3(shelterX + 4, shelterY + 8, shelterZ + 6),
            DrumRadiusMeters = 0.45f,
            MaxCableLengthMeters = 120.0f,
            CounterweightMassKg = 150.0f,
            CableMaterial = CableMaterialKind.BraidedSteelWire,
            CrossSectionDiameterMm = 18,
            GearRatio = 12
        };
        _shelterCableHoistState = new CableHoistRuntimeState
        {
            HoistId = 1,
            AttachedCartId = 101,
            ActiveCableLengthMeters = 15.0f,
            CurrentSpeedMps = 0.0f,
            CableTensionNewtons = 2450.0f,
            BrakeState = HoistBrakeState.Disengaged,
            SafetyDogsArmed = 1
        };
        _shelterGearAssembly = DwarvenGearAssemblyEngine.CreateAssembly(
            new SVector3(shelterX + 3, shelterY + 1, shelterZ + 3),
            gearRatio: 2.5f,
            material: MaterialId.MetalBronze,
            axleDiameterM: 0.05f,
            efficiency: 0.98f,
            startEngaged: true);
        DwarvenGearAssemblyEngine.StepGearKinetics(ref _shelterGearAssembly, 120.0f, 350.0f);
        _shelterSteamVent = GeothermalSteamVentEngine.CreateVent(
            new SVector3(shelterX + 5, shelterY, shelterZ - 4),
            initialPressureKPa: 1840.0f,
            temperatureKelvin: 480.0f,
            reliefThresholdKPa: 2000.0f,
            material: MaterialId.RockBasalt,
            connectTurbine: true);
        GeothermalSteamVentEngine.StepSteamKinetics(ref _shelterSteamVent, rechargePressureRateKPaPerSec: 60.0f);
        _shelterAcoustics = SubterraneanAcousticResonanceEngine.CreateChamber(
            new SVector3(shelterX, shelterY, shelterZ),
            volumeM3: 1450.0f,
            boundaryAreaM2: 820.0f,
            nearestWallDistanceM: 22.0f,
            throatAreaM2: 5.5f,
            throatNeckLengthM: 3.5f,
            rockMaterial: MaterialId.RockGranite);
        SubterraneanAcousticResonanceEngine.StepAcousticKinetics(ref _shelterAcoustics, 78.0f);
        _volumetricAcoustics = new VolumetricAcousticWaveEngine(16, 16, 16, cellSizeMeters: 1.0f);
        for (int vy = 0; vy < 16; vy++)
        {
            for (int vz = 0; vz < 16; vz++)
            {
                _volumetricAcoustics.SetSolidObstacle(0, vy, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
                _volumetricAcoustics.SetSolidObstacle(15, vy, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
            }
        }
        for (int vx = 0; vx < 16; vx++)
        {
            for (int vz = 0; vz < 16; vz++)
            {
                _volumetricAcoustics.SetSolidObstacle(vx, 0, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
                _volumetricAcoustics.SetSolidObstacle(vx, 15, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
            }
        }
        _volumetricAcoustics.InjectImpulse(8, 8, 8, amplitudePa: 60.0f);
        for (int gx = 4; gx <= 12; gx++)
        {
            for (int gz = 4; gz <= 12; gz++)
            {
                _geothermalGeyserEngine.SetCell(gx, 1, gz, new GeothermalGeyserCellState((ushort)MaterialId.RockBasalt, 1, 7, 395));
            }
        }
        _thermalThermodynamicsEngine.SetVoxel(8, 1, 8, new ThermodynamicCellState((ushort)MaterialId.LiquidMagma, 1400.0f, isSolid: false, isFluid: true));
        _thermalThermodynamicsEngine.SetVoxel(8, 2, 8, new ThermodynamicCellState((ushort)MaterialId.LiquidWater, 280.0f, isSolid: false, isFluid: true));
        for (int px = 0; px < 16; px++)
        {
            for (int pz = 0; pz < 16; pz++)
            {
                _universalPhysicsEngine.SetCell(px, 0, pz, new UniversalCellState((ushort)MaterialId.RockGranite, UniversalCellPhase.Solid, UniversalCellState.MaxMass, 290));
            }
        }
        _universalPhysicsEngine.SetCell(8, 5, 8, new UniversalCellState((ushort)MaterialId.LiquidWater, UniversalCellPhase.Liquid, UniversalCellState.MaxMass, 293));
        _universalPhysicsEngine.SetCell(8, 4, 8, new UniversalCellState((ushort)MaterialId.LiquidWater, UniversalCellPhase.Liquid, UniversalCellState.MaxMass, 293));
        _microSeismicEngine.AddSensor(new RunicResonatorSensor(new System.Numerics.Vector3(8, 2, 8)));
        _chunkPortalGraph.RegisterPortal(
            portalId: 1,
            source: new ChunkCoord(0, 0, 0),
            adjacent: new ChunkCoord(0, -1, 0),
            localX: 8, localY: 0, localZ: 8,
            flags: PortalTraversabilityFlags.Walkable | PortalTraversabilityFlags.VerticalShaftOrLadder,
            passageWidth: 2,
            internalCost: 16);
        _chunkPortalGraph.RegisterPortal(
            portalId: 2,
            source: new ChunkCoord(0, -1, 0),
            adjacent: new ChunkCoord(1, -1, 0),
            localX: 15, localY: 4, localZ: 8,
            flags: PortalTraversabilityFlags.Walkable,
            passageWidth: 3,
            internalCost: 14);
        var shelterShaft = VerticalShaftDescriptor.Create(
            shaftId: 1,
            bottomY: (int)shelterY - 16,
            topY: (int)shelterY,
            centerX: 8,
            centerZ: 8,
            width: 2,
            modality: VerticalShaftModality.Ladder,
            atmosphere: ShaftAtmosphereState.ClearAir);
        _verticalShaftRouter.RegisterShaft(in shelterShaft);
        var cavernChute = VerticalShaftDescriptor.Create(
            shaftId: 2,
            bottomY: (int)shelterY - 48,
            topY: (int)shelterY - 16,
            centerX: 8,
            centerZ: 8,
            width: 2,
            modality: VerticalShaftModality.GravityChuteWaterBrake,
            atmosphere: ShaftAtmosphereState.ClearAir,
            waterCushionDepth: 2);
        _verticalShaftRouter.RegisterShaft(in cavernChute);
        var deepCavernHoist = VerticalShaftDescriptor.Create(
            shaftId: 3,
            bottomY: (int)shelterY - 80,
            topY: (int)shelterY - 48,
            centerX: 8,
            centerZ: 8,
            width: 3,
            modality: VerticalShaftModality.MechanicalHoist,
            atmosphere: ShaftAtmosphereState.ClearAir,
            hoistSpeed: 4.5f);
        _verticalShaftRouter.RegisterShaft(in deepCavernHoist);
        VerticalShaftTransitEngine.EvaluateTransit(
            in shelterShaft, VerticalTransitDirection.Ascending, 80.0f, out _shelterShaftTransit);
        _shelterTalusSlope = new TalusSlopeApronDescriptor
        {
            ApronIdentifier = 1337u,
            ApexCellIndex = 0,
            ToeCellIndex = 5,
            ToeElevationMeters = shelterY,
            TotalStoredVolumeM3 = 18.5f,
            ApronLengthMeters = 5.0f,
            SettledReposeAngleDeg = 36.5f
        };
        _shelterAvalancheTelemetry = new AvalancheTelemetry
        {
            TotalDisplacedVolumeM3 = 4.2f,
            PeakKineticImpactForceN = 1240.0f,
            MeanSlumpVelocityMps = 1.85f,
            ActiveAvalancheCells = 2,
            TalusApronCount = 1
        };

        // GranularAvalanchePhysicsEngine evaluation & MohrCoulombSolver baseline
        float critAngleDelta = GranularAvalanchePhysicsEngine.CalculateCriticalReposeElevationDelta(36.5f);
        float baselineImpactForce = GranularAvalanchePhysicsEngine.CalculateKineticImpactForceNewtons(1.85f);
        _shelterAvalancheTelemetry.PeakKineticImpactForceN = baselineImpactForce;

        // KineticSievingKernel: initial Brazil Nut segregation rate for quarry rubble
        float initialSieveRate = KineticSievingKernel.ComputeVerticalSegregationVelocity(
            particleDiameterMm: 80.0f,
            meanBedDiameterMm: 12.0f,
            vibrationalAccelerationMs2: 12.0f,
            bedPackingFraction01: 0.60f);

        // HypergraphGenetics: CavernGeneticDriftSimulator setup for troglodyte speciation
        _cavernGeneticsSim = CavernGeneticDriftSimulator.Create(
            SpeciesArchetype.Troglodyte,
            initialCount: 16,
            seed: _config.Seed,
            ambientRadiation: 0.05f,
            mutagenicSilt: 0.10f,
            ambientTempK: 288.15f);

        // AssetStudio: AnatomicalContracts verification on pawn baseline
        var rootTorsoPart = AnatomicalContracts.GetPart(AnatomicalPartId.Torso);
        var morphedHeadV = ContinuousMorphEvaluator.DeformVertex(new SVector3(0, 0.1f, 0), AnatomicalPartId.Head, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f);

        _colonistProfile = new TraitPsychologyProfile
        {
            Traits = ((_config.Seed >> 3) & 1) == 1 ? PawnTraitFlags.Kind : PawnTraitFlags.None,
            Neuroticism = 0.25f + (DeterministicUnitFloat(_config.Seed, 901) * 0.45f),
            Agreeableness = 0.40f + (DeterministicUnitFloat(_config.Seed, 902) * 0.45f),
            Conscientiousness = 0.50f + (DeterministicUnitFloat(_config.Seed, 903) * 0.40f),
            Extraversion = 0.35f + (DeterministicUnitFloat(_config.Seed, 904) * 0.50f),
            Openness = 0.35f + (DeterministicUnitFloat(_config.Seed, 905) * 0.50f)
        };
        _heroProfile = new TraitPsychologyProfile
        {
            Traits = PawnTraitFlags.None,
            Neuroticism = 0.20f + (DeterministicUnitFloat(_config.Seed, 911) * 0.35f),
            Agreeableness = 0.45f + (DeterministicUnitFloat(_config.Seed, 912) * 0.40f),
            Conscientiousness = 0.55f + (DeterministicUnitFloat(_config.Seed, 913) * 0.35f),
            Extraversion = 0.45f + (DeterministicUnitFloat(_config.Seed, 914) * 0.40f),
            Openness = 0.45f + (DeterministicUnitFloat(_config.Seed, 915) * 0.40f)
        };
        _colonistSocialMatrix.GetOrCreateRecord(1).BaseOpinion = 25.0f;
        _heroSocialMatrix.GetOrCreateRecord(201).BaseOpinion = 25.0f;
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, 0, _colonistMemoryPool, in _colonistProfile);
        _colonistMental.UpdateThresholds(in _colonistProfile);

        int tableX = playerBaseX + 4;
        int tableZ = playerBaseZ + 2;
        int bedX = playerBaseX - 4;
        int bedZ = playerBaseZ - 2;
        int shrineX = playerBaseX + 2;
        int shrineZ = playerBaseZ - 4;
        int colX = playerBaseX + 2;
        int colZ = playerBaseZ + 2;

        _diningTablePos = new SVector3(tableX + 0.5f, _stratigraphy.GetSurfaceElevation(tableX, tableZ) + 1.0f, tableZ + 0.5f);
        _strawBedPos = new SVector3(bedX + 0.5f, _stratigraphy.GetSurfaceElevation(bedX, bedZ) + 1.0f, bedZ + 0.5f);
        _shrinePos = new SVector3(shrineX + 0.5f, _stratigraphy.GetSurfaceElevation(shrineX, shrineZ) + 1.0f, shrineZ + 0.5f);

        _creatureAgents[4] = new CreatureAgent
        {
            EntityId = 201,
            SpeciesId = (byte)CreatureSpeciesId.Dwarf,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(colX + 0.5f, _stratigraphy.GetSurfaceElevation(colX, colZ) + 1.0f, colZ + 0.5f),
            HeadingRadians = 0.0f,
            BodySizeSlider = 1.0f,
            BaseMassKg = 70.0f,
            BioluminescenceSlider = 0.0f,
            ChromaticAdaptationRate = 0.0f,
            BaseColorRgb = new SVector3(0.25f, 0.45f, 0.85f), // Blue colonist tunic
            Hunger = 0.2f,
            Fear = 0.0f,
            Aggression = 0.0f,
            IsPawn = true,
            Mood = 0.75f,
            IsAlive = true
        };

        // Subterranean Troglodytes in Cavern Layer 1 (Spore Forest)
        _creatureAgents[5] = new CreatureAgent
        {
            EntityId = 301,
            SpeciesId = (byte)CreatureSpeciesId.SubterraneanTroglodyte,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX - 10, 14, playerBaseZ - 10),
            HeadingRadians = 0.0f,
            BodySizeSlider = 0.95f,
            BaseMassKg = 48.0f,
            BioluminescenceSlider = 0.70f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.35f, 0.80f, 0.90f), // Pale bioluminescent teal
            Hunger = 0.3f,
            Fear = 0.1f,
            Aggression = 0.4f,
            IsPawn = false,
            Mood = 0.6f,
            IsAlive = true
        };
        _creatureAgents[6] = new CreatureAgent
        {
            EntityId = 302,
            SpeciesId = (byte)CreatureSpeciesId.SubterraneanTroglodyte,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX - 16, 12, playerBaseZ - 6),
            HeadingRadians = 1.2f,
            BodySizeSlider = 0.90f,
            BaseMassKg = 44.0f,
            BioluminescenceSlider = 0.65f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.40f, 0.85f, 0.80f),
            Hunger = 0.4f,
            Fear = 0.2f,
            Aggression = 0.3f,
            IsPawn = false,
            Mood = 0.7f,
            IsAlive = true
        };
        _creatureAgents[7] = new CreatureAgent
        {
            EntityId = 303,
            SpeciesId = (byte)CreatureSpeciesId.SubterraneanTroglodyte,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX - 4, 13, playerBaseZ - 18),
            HeadingRadians = 2.4f,
            BodySizeSlider = 1.05f,
            BaseMassKg = 52.0f,
            BioluminescenceSlider = 0.75f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.30f, 0.75f, 0.95f),
            Hunger = 0.2f,
            Fear = 0.0f,
            Aggression = 0.5f,
            IsPawn = false,
            Mood = 0.8f,
            IsAlive = true
        };

        // Initialize DF Atmospheric Weather Engine (16x16 grid matching active area)
        _weatherEngine = new DfAtmosphericWeatherEngine(16, 16);
        ref var centerWeather = ref _weatherEngine.GetCell(8, 8);
        centerWeather.Precipitation = DfPrecipitationType.Rain;
        centerWeather.PrecipitationIntensity = 0.5f;

        _orographicWeatherEngine = new AtmosphericWeatherEngine(16, 8, 16);
        if (_stratigraphy != null)
        {
            for (int oz = 0; oz < 16; oz++)
            {
                for (int ox = 0; ox < 16; ox++)
                {
                    int wx = (int)_shelterCenterPos.X - 8 + ox;
                    int wz = (int)_shelterCenterPos.Z - 8 + oz;
                    _orographicWeatherEngine.SetTerrainElevation(ox, oz, _stratigraphy.GetSurfaceElevation(wx, wz));
                }
            }
        }
        _orographicWeatherEngine.InjectLowPressureFront(8, 8, pressureDropHPa: 18.0f, moistureBoost: 0.55f);

        SetupWeatherParticles();

        _cloudRenderer = new VolumetricCloudRenderer();
        AddChild(_cloudRenderer);

        // ATMOSFAR Sky Archipelago Creatures anchored near hero's local sky archipelago
        _skyCreatureEngine.SpawnCreature(SkyCreatureKind.SkyLeviathan, new SVector3(spawnPos.X - 16f, 162f, spawnPos.Z - 14f), 0.35f);
        _skyCreatureEngine.SpawnCreature(SkyCreatureKind.SoarManta, new SVector3(spawnPos.X - 6f, 156f, spawnPos.Z - 22f), 0.15f);
        _skyCreatureEngine.SpawnCreature(SkyCreatureKind.SoarManta, new SVector3(spawnPos.X + 14f, 159f, spawnPos.Z - 18f), -0.45f);
        if ((_chronicleGenerator?.OutsidersWithSkyTechCount ?? 0) > 0)
        {
            _skyCreatureEngine.SpawnCreature(SkyCreatureKind.SoarManta, new SVector3(spawnPos.X + 26f, 164f, spawnPos.Z + 12f), 1.85f);
        }
        _skyCreaturePresenter = new SkyCreaturePresenter { Name = "SkyCreaturePresenter" };
        AddChild(_skyCreaturePresenter);

        // Phase 10 Pillar II & III: Multi-Biome Cavern Gaussian Tensor & 256-Colonist DF Logistics Engine (Wave 2 Recipe 8 3D Snapshot)
        _cavernBiomeTensor = new CavernBiomeTensorEngine(_config.Seed);
        InitializeCavernForgottenBeasts();
        InitializeBridgeAndSiegeEmplacements();
        _colonistLogistics = new ColonistLogisticsEngine(colonistCount: 256, stockpileCapacity: 256);
        _colonistLogistics.ReanchorSettlement(new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));
        _colonistLogisticsPresenter = new ColonistLogisticsPresenter { Name = "ColonistLogisticsPresenter" };
        AddChild(_colonistLogisticsPresenter);

        // Phase 11 Sprint 2: Live Embodied SimBot Explorer & Teleological Playtest Scout
        float simBotX = spawnPos.X + 6.0f;
        float simBotZ = spawnPos.Z + 6.0f;
        float simBotY = (_stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)simBotX, (int)simBotZ) : spawnPos.Y) + 1.5f;
        _simBotHarness = new SimBotPlaytestHarness(new SVector3(simBotX, simBotY, simBotZ), _stratigraphy, patrolRadiusMeters: 22.0f);
        _simBotRig = new HumanoidVoxelRigNode { Name = "SimBotExplorerScout" };
        AddChild(_simBotRig);

        // 3. Initialize Authoritative Hero Kinematics & DoubleBufferedSnapshot
        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        var initialEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle, _weatherEngine, 8, 8);
        var initialPawns = new PawnRenderState[_creatureAgents.Length + _activeBeastCount + _activeThrallCount];
        CreatureRenderProjector.Project(_creatureAgents, initialPawns, out int written);
        CreatureRenderProjector.ProjectBeasts(_forgottenBeasts.AsSpan(0, _activeBeastCount), initialPawns, written, out int bw);
        CreatureRenderProjector.ProjectThralls(_necromanticThralls.AsSpan(0, _activeThrallCount), initialPawns, written + bw, out _);

        var initialSnapshot = new WorldRenderSnapshot(
            microTickIndex: 0,
            simulationTickIndex: 0,
            dirtyMeshes: initialMeshes,
            pawns: initialPawns,
            environment: initialEnv,
            heroKinematicState: _heroKinematicBody,
            heroSubmersionState: _heroSubmersion);

        _snapshotBuffer = new DoubleBufferedSnapshot<WorldRenderSnapshot>(initialSnapshot);

        // 4. Initialize VoxelWorldPresentation
        _voxelPresentation = new VoxelWorldPresentation
        {
            Name = "VoxelWorldPresentation",
            SnapshotBuffer = _snapshotBuffer,
            AugmentedPawnEntityId = _creatureAgents[4].EntityId // the colonist; the builder crew has no graft showcase
        };
        AddChild(_voxelPresentation);
        // Snow thresholds of the Core surface climate: the same values go to the near and the far terrain material.
        var surfaceClimate = AlpineClimateSettings.Default;
        _voxelPresentation.SetSurfaceClimate(in surfaceClimate);
        _horizonSkirtRenderer?.SetSurfaceClimate(in surfaceClimate);
        AddChild(new FluidImmersionPresenter { SnapshotBuffer = _snapshotBuffer });

        // Pre-apply initial chunk meshes so all terrain quads are attached and visible on frame 0
        for (int i = 0; i < initialMeshes.Count; i++)
        {
            _voxelPresentation.ApplyChunkMesh(initialMeshes[i]);
        }

        // 5. Initialize CameraController with pure C# swept AABB kinematics
        _cameraController = new CameraController
        {
            Name = "CameraController",
            VoxelWorld = _voxelWorld,
            Mode = GameManager.InitialCameraMode
        };
        AddChild(_cameraController);
        _cameraController.SetHeroPosition(spawnPos);

        // Law IX & Law X: First-Person Embodied Arm & Voxel Tool Rig
        _heroArm = new HeroFirstPersonArmNode3D { Name = "HeroFirstPersonArm" };
        _cameraController.Camera.AddChild(_heroArm);
        _heroArm.Visible = (_cameraController.Mode == CameraMode.HeroFirstPerson);

        _cameraController.ModeChanged += (mode) =>
        {
            if (_heroArm != null)
            {
                _heroArm.Visible = (mode == CameraMode.HeroFirstPerson);
            }
        };

        // Mining & Progressive Crack Overlay with Anti-Bleed & Wireframe Outline
        _miningOverlay = new MiningOverlayNode3D { Name = "MiningOverlay" };
        AddChild(_miningOverlay);

        // 3D Volume Marquee & Colony Designation Overlays
        _selectionMarquee = new VolumeSelectionMarqueeNode3D { Name = "VolumeSelectionMarquee" };
        AddChild(_selectionMarquee);

        _designationOverlay = new DesignationOverlayRenderer
        {
            Name = "DesignationOverlay",
            Registry = _colonyRegistry
        };
        AddChild(_designationOverlay);

        // Initialize Z-slice to full sky ceiling (256.0f) so 100% of surface hills, grass, and mountains are solid on boot;
        // pressing Q / PageDown in Commander Mode automatically snaps to local surface elevation and slices into subterranean rock
        _voxelPresentation.VoxelWorldVolume = _voxelWorld;
        _voxelPresentation.FogOfWarEngine = _fogOfWar;
        _currentSliceY = 256.0f;
        _voxelPresentation.SetSliceY(_currentSliceY);
        _miningOverlay.SetSliceY(_currentSliceY);
        SyncHeroArmEquippedTool();

        // 6. Initialize Unified Hybrid Menus
        _creativeMenu = new CreativeInventoryMenu { Name = "CreativeInventoryMenu" };
        _creativeMenu.OnMaterialSelected += (matId) =>
        {
            _creativeEquippedMaterial = matId;
            string matName = MaterialRegistry.GetMaterialName(matId);
            _lastMiningFeedback = $"Creative Equip: [{matName}] equipped for block placement! [Right-Click to place]";
            GD.Print($"[Chimera.Creative] Equipped {matName} ({matId})");
        };
        AddChild(_creativeMenu);

        _heroInventoryMenu = new HeroInventoryMenu { Name = "HeroInventoryMenu" };
        _heroInventoryMenu.OnHoneRequested += () =>
        {
            int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
            lock (_hotbarLock)
            {
                float massLostGrams = _hotbarSlots[idx].HoneSharpness();
                float massPct = (_hotbarSlots[idx].CurrentGeometry.MassKg / _hotbarSlots[idx].PristineGeometry.MassKg) * 100.0f;
                _lastMiningFeedback = $"Honed [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} with Whetstone! Edge restored, head eroded -{massLostGrams:F2}g (Mass: {massPct:F1}%)";
            }
        };
        _heroInventoryMenu.OnReforgeRequested += () =>
        {
            int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
            lock (_hotbarLock)
            {
                if (_metalIngotInventory > 0)
                {
                    _metalIngotInventory--;
                    float priorMass = _hotbarSlots[idx].CurrentGeometry.MassKg;
                    _hotbarSlots[idx].ReforgeAtAnvil();
                    _lastMiningFeedback = $"Reforged [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} at Anvil! Head mass restored ({priorMass:F3}kg -> {_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg). Ingots left: {_metalIngotInventory}";
                }
                else
                {
                    _lastMiningFeedback = "Anvil Reforge failed: No refined metal ingots available!";
                }
            }
        };
        _heroInventoryMenu.OnHotbarSlotSelected += (slot) =>
        {
            _activeHotbarSlot = slot;
            SyncHeroArmEquippedTool();
            _lastMiningFeedback = $"Selected Hotbar Slot [{slot}] via Character Sheet";
        };
        _heroInventoryMenu.OnArmorSlotChanged += (slotKey, itemText) =>
        {
            if (slotKey == "Head")
            {
                bool isMask = itemText.Contains("Mask");
                _heroRespiratory.IsGasMaskEquipped = isMask;
                string status = isMask ? "Sealed! Airway filtered against toxic spores." : "Unsealed! Standard airway.";
                _commandChat?.AddLogMessage($"[color=#81d4fa]🤿 Equipment:[/color] Head slot equipped with [b]{itemText}[/b]. ({status})");
                TriggerAlertBanner($"Head Slot: {itemText}", 2.0f, new Color(0.3f, 0.8f, 1.0f));
            }
            else
            {
                _commandChat?.AddLogMessage($"[color=#ffd700]🥋 Equipment:[/color] {slotKey} slot equipped with [b]{itemText}[/b].");
                TriggerAlertBanner($"{slotKey}: {itemText}", 2.0f, new Color(0.9f, 0.8f, 0.4f));
            }
        };
        AddChild(_heroInventoryMenu);

        _architectMenu = new ArchitectMenu { Name = "ArchitectMenu" };
        _architectMenu.OnSelectionChanged += (selection) =>
        {
            _lastMiningFeedback = $"Architect Mode: Selected [{selection.Name}] | Left-Click terrain to apply";
        };
        AddChild(_architectMenu);
        SetupBuildingMode();
        SetupElvenSettlement();

        // 6b. Minecraft-Style Command Chat (Law VIII)
        _commandChat = new MinecraftCommandChat { Name = "MinecraftCommandChat" };
        _commandChat.OnCommandExecuted += HandleChatCommand;
        _commandChat.OnChatToggled += (isOpen) =>
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = isOpen || _isPaused;
            }
        };
        AddChild(_commandChat);

        // 7. Initialize Narrative Director Event Sink & Orchestrator
        _narrativeEventSink = new NarrativeEventSink();
        _directorOrchestrator = new DirectorOrchestrator(_narrativeEventSink, new OllamaClient(), DirectorMode.OllamaWithProceduralFallback);
        _directorOrchestrator.OnPerformanceScriptProduced += OnDirectorPerformanceScript;

        // 8. 3D Voxel Placement Preview Wireframe Cursor, Audio & Splash Particles
        SetupPlacementPreview();
        SetupPlacementAudio();
        SetupFluidSplashParticles();

        // 8b. Initialize DF Mechanical Power Grid & Minecart Circuit + Apex Ecology Multi-Limb Rigs + Runic Grafts
        int mechY = _stratigraphy.GetSurfaceElevation(playerBaseX - 8, playerBaseZ + 4) + 1;

        // Level & excavate solid stone ballast trench for the 8x8 railway circuit (headroom clearance = 3 voxels)
        int trackMinX = playerBaseX - 8 - 1;
        int trackMaxX = playerBaseX - 8 + 7;
        int trackMinZ = playerBaseZ + 4 - 1;
        int trackMaxZ = playerBaseZ + 4 + 7;
        for (int tx = trackMinX; tx <= trackMaxX; tx++)
        {
            for (int tz = trackMinZ; tz <= trackMaxZ; tz++)
            {
                // Solid stone foundation beneath tracks + auto-grounded stone plinth down to sloped hillside (Hook #1)
                _voxelWorld.SetVoxel(tx, mechY - 1, tz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.RockGranite));
                VoxelShelterBuilder.GroundFoundationColumn(_voxelWorld, tx, mechY - 1, tz, MaterialId.RockGranite, maxDepth: 12);
                // Excavate 3 open-air clearance voxels above ballast bed
                for (int ty = mechY; ty <= mechY + 3; ty++)
                {
                    _voxelWorld.SetVoxel(tx, ty, tz, default(Chimera.Core.Voxels.Voxel));
                }
            }
        }

        _mechanicalPresenter = new MechanicalAndMinecartPresenter { Name = "MechanicalAndMinecartPresenter" };
        _mechanicalPresenter.VoxelWorld = _voxelWorld;
        AddChild(_mechanicalPresenter);
        _mechanicalPresenter.InitializeAtPosition(new Vector3(playerBaseX - 8, mechY, playerBaseZ + 4));

        int pumpHx = (playerBaseX - 8 + 3) - _hydrologyOffsetX;
        int pumpHy = mechY - _hydrologyOffsetY;
        int pumpHz = (playerBaseZ + 4) - _hydrologyOffsetZ;
        _mechanicalPresenter.ConfigureHydrologyCoordinates(pumpHx, pumpHy, pumpHz);

        // Fill intake canal with water for authentic screw pump fluid lifting
        _voxelWorld.SetVoxel(playerBaseX - 8 + 3, mechY, playerBaseZ + 4, Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidWater, 285, 7));

        // Initialize authoritative 60Hz Minecart Rail Physics Engine
        _railPhysicsEngine.ClearTracks();
        int baseTrackX = playerBaseX - 8;
        int baseTrackZ = playerBaseZ + 4;
        for (int rtx = 0; rtx <= 6; rtx++)
        {
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateRoller(baseTrackX + rtx, mechY, baseTrackZ, TrackDirection.EastWest, maxSpeed: 12f, accel: 6f));
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + rtx, mechY, baseTrackZ + 6, TrackDirection.EastWest));
        }
        for (int rtz = 0; rtz <= 6; rtz++)
        {
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX, mechY, baseTrackZ + rtz, TrackDirection.NorthSouth));
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + 6, mechY, baseTrackZ + rtz, TrackDirection.NorthSouth));
        }
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX, mechY, baseTrackZ, TrackDirection.CurveNorthEast));
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + 6, mechY, baseTrackZ, TrackDirection.CurveNorthWest));
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + 6, mechY, baseTrackZ + 6, TrackDirection.CurveSouthWest));
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX, mechY, baseTrackZ + 6, TrackDirection.CurveSouthEast));

        _activeRailCartIndex = _railPhysicsEngine.RegisterCart(new System.Numerics.Vector3(baseTrackX + 1.5f, mechY + 0.5f, baseTrackZ + 0.5f), baseMassKg: 150.0f);
        if (_activeRailCartIndex >= 0)
        {
            _railPhysicsEngine.LoadCargo(_activeRailCartIndex, MaterialId.RockGranite, 25, 2650.0f);
        }

        // Initialize Cavern Layer 2 (Sunken Sea) Aquatic Predator AI (Giant Axolotl / Cave Olm)
        _sunkenSeaPredator = SunkenSeaAquaticPredator.Create(
            entityId: 801,
            spawnPos: new System.Numerics.Vector3(playerBaseX - 24, 52.0f, playerBaseZ - 24));

        int ecoY = _stratigraphy.GetSurfaceElevation(playerBaseX + 10, playerBaseZ - 6) + 1;
        _apexEcologyPresenter = new ApexCavernEcologyPresenter { Name = "ApexCavernEcologyPresenter" };
        AddChild(_apexEcologyPresenter);
        _apexEcologyPresenter.InitializeAtPosition(new Vector3(playerBaseX + 10, ecoY, playerBaseZ - 6));

        _cameraController.HeroRig?.ApplyRunicGraftAndAlchemy(
            Chimera.Core.Micro.Anatomy.RunicAugmentationKind.DwarvenClockworkArm,
            Chimera.Core.Micro.Fantasy.FantasySubstanceKind.CinderTincture,
            0.85f);

        // 9. Start background deterministic simulation worker thread
        StartSimulationWorker();

        Span<ushort> testBitmasks = stackalloc ushort[16];
        testBitmasks.Fill(0x3FFC);
        Span<GreedyVoxelQuad> testQuads = stackalloc GreedyVoxelQuad[64];
        int simdQuadCount = SimdGreedyVoxelMesher.MeshBinaryFaceSlice(testBitmasks, 0, 2, (ushort)MaterialId.RockGranite, testQuads);
        SimdGreedyVoxelMesher.ComputeReductionStats(testQuads, simdQuadCount, out _simdMesherStats);

        CheckMainWorldAutoCaptureArgs();

        GD.Print($"[Chimera] Voxel World Ready! Total Greedy Quads: {_totalQuads}, Triangles: {_totalTriangles}");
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
