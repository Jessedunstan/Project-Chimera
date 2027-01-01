using Godot;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.MacroGeometry;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.Voxel;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Game start, part 1: the world config, the world generators, the voxel world and the player spawn point.
/// </summary>
public partial class MainWorld
{
    /// <summary>Reads the active world config and applies the --seed and mesher command-line arguments.</summary>
    private void InitializeWorldConfigFromCommandLine()
    {
        _config = GameManager.ActiveConfig;
        var allCmdArgs = new List<string>(OS.GetCmdlineArgs());
        allCmdArgs.AddRange(OS.GetCmdlineUserArgs());
        _isAutomatedCaptureRun = IsAutomatedCaptureRun(allCmdArgs);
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
            else if (arg.StartsWith("--follow-bot=", StringComparison.OrdinalIgnoreCase) && int.TryParse(arg["--follow-bot=".Length..], out int fbEq))
            {
                GameManager.FollowBotIndexOnStart = fbEq;
            }
            else if (arg.Equals("--follow-bot", StringComparison.OrdinalIgnoreCase) && i + 1 < allCmdArgs.Count && int.TryParse(allCmdArgs[i + 1], out int fbNext))
            {
                GameManager.FollowBotIndexOnStart = fbNext;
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
            else if (arg.Equals("--radial-20km", StringComparison.OrdinalIgnoreCase))
            {
                _isRadial20KmScale = true;
            }
            else if (arg.Equals("--radial-hollow-earth", StringComparison.OrdinalIgnoreCase) ||
                     arg.Equals("--capture-radial-hollow-earth-proof", StringComparison.OrdinalIgnoreCase) ||
                     arg.Equals("--capture-radial-biome-proof", StringComparison.OrdinalIgnoreCase) ||
                     arg.Equals("--capture-radial-flight-dig-proof", StringComparison.OrdinalIgnoreCase))
            {
                _isRadialHollowEarthMode = true;
                if (arg.Equals("--capture-radial-hollow-earth-proof", StringComparison.OrdinalIgnoreCase))
                {
                    _autoCaptureRadialHollowEarthProof = true;
                }
                else if (arg.Equals("--capture-radial-biome-proof", StringComparison.OrdinalIgnoreCase))
                {
                    _autoCaptureRadialHollowEarthProof = true;
                    _autoCaptureRadialBiomeProof = true;
                }
                else if (arg.Equals("--capture-radial-flight-dig-proof", StringComparison.OrdinalIgnoreCase))
                {
                    _autoCaptureRadialHollowEarthProof = true;
                    _autoCaptureRadialFlightDigProof = true;
                }
            }
            else if (arg.StartsWith("--spawn-planetoid=", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(arg.Substring("--spawn-planetoid=".Length), out int pIdx))
            {
                _isRadialHollowEarthMode = true;
                _radialSpawnPlanetoidIndex = Math.Clamp(pIdx, 0, 3);
            }
        }
        GD.Print($"[Chimera] Initializing Infinite Voxel World (Seed: '{_config.SeedString}', 0x{_config.Seed:X16}, RenderDist: {_config.RenderDistanceChunks})...");
    }

    /// <summary>Makes the terrain and cavern generators, the world history, the chunk streamer and the horizon skirt.</summary>
    private void InitializeWorldGeneratorsAndHistory()
    {
        _stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: _config.Seed);
        int spireX = (int)((long)(_config.Seed % 65UL) - 32L) + 48;
        int spireZ = (int)((long)((_config.Seed >> 8) % 65UL) - 32L) - 48;
        int spireY = _stratigraphy.GetSurfaceElevation(spireX, spireZ);
        _activeGrimoireSlab = DfNecromancerGrimoireEngine.GenerateGrimoireSlab(_config.Seed, 666u, 0UL);
        var historyWatch = System.Diagnostics.Stopwatch.StartNew();
        // The elven founding capital goes near the redwood grove nearest to the world origin (read-only query of the structure generator).
        System.Span<GiantRedwoodSite> grove = stackalloc GiantRedwoodSite[1];
        int groveCount = GiantRedwoodLocator.FindNearestGrove(_config.Seed, _stratigraphy, 0, 0, maxRadiusChunks: 32, grove); // search radius: 512 m covers the +/-500 m landmark bound
        var terrain = new ChronicleTerrainQuery(_stratigraphy.GetSurfaceElevation, _stratigraphy.SeaLevelY, groveCount > 0, grove[0].OriginX, grove[0].OriginZ);
        _chronicleGenerator.GenerateWorldHistory(_historicalLedger, _config.Seed, ChronicleHistorySettings.Default, spireX, spireY, spireZ, terrain);
        historyWatch.Stop();
        DfNecromancerGrimoireEngine.RecordTowerAndGrimoireInLiveLedger(_historicalLedger, in _activeGrimoireSlab, spireX, spireY, spireZ, 1995);
        GD.Print($"[Chimera.History] Generated {_chronicleGenerator.SpanYears} years of world history in {historyWatch.Elapsed.TotalMilliseconds:F1} ms: {_chronicleGenerator.RiseCount} successor realms rose, {_chronicleGenerator.FallCount} realms fell, {_chronicleGenerator.LivingRealmCount} stand, {_chronicleGenerator.Eras.Length} era summaries, {_chronicleGenerator.RuinSites.Length} ruin sites, {_historicalLedger.Count} chronicle events (detail from year {_chronicleGenerator.OldestDetailYear}, {_chronicleGenerator.DetailEventsDropped} older detail events did not fit the ledger), {_chronicleGenerator.Artifacts.Length} artifacts, {_chronicleGenerator.Spires.Length} spires, {_chronicleGenerator.CapitalPlacementFallbacks} founding capitals broke the land or spacing rule, Outsiders w/ Sky Nomad Tech: {_chronicleGenerator.OutsidersWithSkyTechCount}/4.");
        _cavernGen = new DfCavernStratigraphyGenerator(worldSeed: _config.Seed, cavernScale: _config.CavernScale);
        _macroGeometryGen = new MacroGeometryVolumeGenerator(_config.Seed);
        _fluvialDrainageGraph = _macroGeometryGen.CreateAndSolveDrainageGraph(-256, -256, 512, 512);
        InitializeFluvialBasin(-128, -128);
        _streamer = new VoxelChunkStreamer(_config);
        ConfigureChunkStreamingPriority();

        _horizonSkirtRenderer = new HorizonTerrainSkirtRenderer();
        _horizonSkirtRenderer.Configure(_stratigraphy, _config.RenderDistanceChunks, _config.WaterSeaLevelY, _chronicleGenerator.Spires);
        AddChild(_horizonSkirtRenderer);
    }

    /// <summary>Starts the background scan that registers landmark formations for predictive streaming.</summary>
    private void InitializeLandmarkPreCache()
    {
        // Asynchronously scan immediate region for geological formations to populate predictive landmark pre-cache
        Task.Run(() =>
        {
            try
            {
                var scanner = new StrataSurveyor(_config.Seed);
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
    }

    /// <summary>Makes the voxel world, the mesher, the fog of war, the minimap data, the pathfinder and the cavern flora.</summary>
    private void InitializeVoxelWorldAndNavigation()
    {
        _voxelWorld = new VoxelWorld { StreamsChunks = true, Stratigraphy = _stratigraphy }; // the streamer loads and unloads its chunks (BodyChunkResidency)
        _detonateEngine.BindVoxelWorld(_voxelWorld);
        _mesher = _initialMesherSmooth
            ? new Chimera.Core.Voxels.DualContouring.DualContourMesher(_stratigraphy)
            : new GreedyVoxelMesher(_stratigraphy);
        RewrapFoveatedMesherAfterSwitch();
        _fogOfWar = new SubterraneanFogOfWarEngine(_voxelWorld, maxRayRadius: 14);
        _miniMapHud?.Initialize(_config.Seed, _cavernGen, _fogOfWar);
        _miniMapHud?.ConfigureDiplomacyRadar(_chronicleGenerator.Civilizations, _chronicleGenerator.Spires, _historicalLedger, _chronicleGenerator.RuinSites);
        _pathfinder = new VoxelPathfinder();
        _subterraneanFlora = new DfSubterraneanEcosystemEngine(144, 192, 144);
        _subterraneanFlora.InoculateCaverns();
    }

    /// <summary>Stand rule of a spawn point (SpawnPointResolver.IsStandableSavedPosition): a dry column, within 24 m of the standing height, above 8 m.</summary>
    private bool IsStandableSpawn(float x, float y, float z) =>
        SpawnPointResolver.IsStandableSavedPosition(_stratigraphy, new System.Numerics.Vector3(x, y, z));

    /// <summary>
    /// Finds the Hero spawn point (the saved session, or the start position of the seed) and the world start (the start
    /// position of the seed: the shelter and the first chunks go there, so a saved session does not move them).
    /// A capture run uses the seed only.
    /// </summary>
    private void InitializePlayerSpawnPoint(out Vector3 spawnPos, out Vector3 worldStart)
    {
        if (TryGetVisualParitySpawnOverride(out spawnPos))
        {
            worldStart = spawnPos;
            return;
        }
        System.Numerics.Vector3? saved = null;
        PlayerSessionState savedSession = default;
        if (!_isRadialHollowEarthMode && !_isAutomatedCaptureRun && PlayerSessionPersistence.TryLoadSession(_config.Seed, out savedSession))
        {
            saved = new System.Numerics.Vector3(savedSession.PositionX, savedSession.PositionY, savedSession.PositionZ);
            _savedHeroBackpackJson = savedSession.HeroBackpackJson; // InitializeShelterCrateAndHeroBackpack loads it
            _orbWayfinder.RestoreSavedName(savedSession.OrbName);
        }
        var start = SpawnPointResolver.ResolveStartPositions(_stratigraphy, _config.Seed, saved);
        _orbWayfinder.SetReturnAnchor(start.Hero);
        spawnPos = new Vector3(start.Hero.X, start.Hero.Y, start.Hero.Z);
        worldStart = new Vector3(start.World.X, start.World.Y, start.World.Z);
        if (start.UsesSavedPosition)
        {
            _activeHotbarSlot = savedSession.ActiveHotbarSlot;
            _tactileHotbarHud.SelectSlot(_activeHotbarSlot - 1); // the HUD exists already (SetupHud) and starts on slot 1
        }
    }
}
