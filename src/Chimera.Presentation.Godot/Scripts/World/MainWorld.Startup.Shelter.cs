using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.Hazards;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Brewing;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Game start: the showcase barn, the shelter crate, the hero backpack, the shelter workstations and the hydrology anchors.
/// </summary>
public partial class MainWorld
{
    /// <summary>Spawns the showcase barn and the plank deck, and adds the detonate presenter.</summary>
    private void InitializeShowcaseBarnAndPlankDeck(int playerBaseX, int playerBaseZ)
    {
        // 2.0b Hybrid Detonate x Teardown Showcase Barn + Commander 1x4x40 Plank Deck ([T] /detonate, /tornado, /deck, /barn)
        // Spawned AFTER GenerateInitialWorld so all 4 authoritative woods sample real VoxelWorld moisture & weather!
        float initialWeatherMoisture = ComputeAmbientWeatherMoisture01();
        int barnX = playerBaseX - 7;
        int barnZ = playerBaseZ + 5;
        int barnY = _stratigraphy.GetSurfaceElevation(barnX, barnZ) + 1;
        _showcaseBarnOrigin = new System.Numerics.Vector3(barnX, barnY, barnZ);
        _detonateEngine.BindVoxelWorld(_voxelWorld);
        _detonateEngine.SetGroundPlaneY(barnY);
        _detonateEngine.SpawnShowcaseBarn(_showcaseBarnOrigin, _voxelWorld, initialWeatherMoisture);

        int deckX = barnX + 8;
        int deckZ = barnZ;
        int deckY = _stratigraphy.GetSurfaceElevation(deckX, deckZ) + 1;
        _plankDeckOrigin = new System.Numerics.Vector3(deckX, deckY, deckZ);
        _detonateEngine.SpawnCommanderPlankDeck(_plankDeckOrigin, _voxelWorld, initialWeatherMoisture);

        SpawnShowcaseSheathProps(playerBaseX, playerBaseZ);

        _detonatePresenter = new DetonateDestructionPresenter();
        AddChild(_detonatePresenter);
        _detonatePresenter.SyncFromEngine(_detonateEngine);
    }

    private string? _savedHeroBackpackJson; // start-up: the backpack section of the loaded session (null: none or a capture run)

    /// <summary>
    /// Start-up, before the worker owns the backpack: the saved backpack replaces the start kit. A section that cannot be read
    /// leaves the start kit and logs why; the position of the save is already loaded.
    /// </summary>
    private void LoadSavedHeroBackpack()
    {
        if (_savedHeroBackpackJson == null || _heroBackpack == null) return;
        if (PlayerSessionFile.TryReadBackpack(_savedHeroBackpackJson, _heroBackpack, out string error))
        {
            global::Godot.GD.Print($"[Chimera.Save] Backpack loaded from the session: {_heroBackpack.ItemCount} items ({_heroBackpack.TotalMassKg:F1} kg).");
        }
        else
        {
            global::Godot.GD.PushWarning($"[Chimera.Save] The saved backpack could not be read ({error}). The Hero keeps the start kit; the rest of the session loaded.");
            global::Godot.GD.Print($"[Chimera.Save] ERROR: the saved backpack could not be read ({error}). The Hero keeps the start kit; the rest of the session loaded.");
        }
        _savedHeroBackpackJson = null;
    }

    /// <summary>Makes the shelter storage crate and the hero backpack with their first items.</summary>
    private void InitializeShelterCrateAndHeroBackpack(int shelterX, int shelterY, int shelterZ)
    {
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
        for (int i = 0; i < _combatSettings.HeroStartBandages; i++)
        {
            var cloth = SimItemOwnershipEngine.CreateInstance(Chimera.Core.Macro.Anatomy.AnatomicalCombatResolver.BandageItem, quality: SimItemQuality.Standard);
            _heroBackpack.TryInsertItem(ref cloth, out _);
        }
        LoadSavedHeroBackpack();
        InitializeHeroInventoryPublishing(); // before the worker starts: the backpack and crate are worker-owned after this
    }

    /// <summary>Makes the forge, brewing, trade, crossbow, sluice, flume and waterwheel stations near the shelter.</summary>
    private void InitializeShelterWorkstations(int shelterX, int shelterY, int shelterZ, int playerBaseX, int groundY, int playerBaseZ)
    {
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
    }

    /// <summary>Anchors the hydrology and flora grids at the spawn, and makes the shelter den and the hazard cycle.</summary>
    private void InitializeHydrologyAndShelterDen(int playerBaseX, int groundY, int playerBaseZ, int shelterX, int shelterY, int shelterZ)
    {
        // 2c. Populate Subterranean Hydrology & Flora Engines procedurally anchored around player spawn coordinates
        _hydrologyOffsetX = playerBaseX - (HydrologySizeX / 2);
        _hydrologyOffsetY = groundY - 48;
        _hydrologyOffsetZ = playerBaseZ - (HydrologySizeZ / 2);
        _floraOffsetX = playerBaseX - 64;
        _floraOffsetY = groundY - 64;
        _floraOffsetZ = playerBaseZ - 64;

        _hydrologyEngine = new DfSubterraneanHydrologyEngine(HydrologySizeX, HydrologySizeY, HydrologySizeZ);
        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(_hydrologyEngine, _voxelWorld, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
        InitializePressurizedHydrology(playerBaseX, groundY, playerBaseZ);
        InitializeDfSliders();

        var denPos = new SVector3(shelterX + 2, shelterY + 1, shelterZ + 2);
        _surfaceDen = new ShelterDen("DEN_SURFACE_ALPHA", "ROOM_SURFACE", denPos, maxCapacity: 4);
        _evacuationController = new ShelterEvacuationController();
        _evacuationController.RegisterDen(_surfaceDen);

        _hazardCycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 600);
        _diluvianHazardEngine = new DiluvianRainHazardEngine();
        _diluvianHazardEngine.SyncFromHazardCycle(_hazardCycle, 0);
        _ecologyRealizer = new EcologyRealizer();
    }
}
