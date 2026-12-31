using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Navigation;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Core.Logistics;
using Chimera.Presentation.Godot.Scripts.Voxel;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Game start: the weather, the sky creatures, the cavern biomes, the colonist logistics and the SimBot scout.
/// </summary>
public partial class MainWorld
{
    /// <summary>Makes the weather engines, the weather particles and the cloud renderer.</summary>
    private void InitializeWeatherAndClouds()
    {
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
        var surfaceLook = SurfaceLookSettings.Default;
        _cloudRenderer.SetHorizonFade(surfaceLook.CloudFadeLowSin, surfaceLook.CloudFadeHighSin);
        _cloudRenderer?.SetTerrainSampler(_stratigraphy, _config.WaterSeaLevelY);
        InitializeSpectralOcean();
    }

    /// <summary>Spawns the sky creatures near the hero and adds their presenter.</summary>
    private void InitializeSkyCreatures(Vector3 spawnPos)
    {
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
    }

    /// <summary>Makes the cavern biome tensor, the forgotten beasts, the siege emplacements and the colonist logistics.</summary>
    private void InitializeCavernBiomesAndColonistLogistics()
    {
        // Phase 10 Pillar II & III: Multi-Biome Cavern Gaussian Tensor & 256-Colonist DF Logistics Engine (Wave 2 Recipe 8 3D Snapshot)
        _cavernBiomeTensor = new CavernBiomeTensorEngine(_config.Seed);
        InitializeCavernForgottenBeasts();
        InitializeBridgeAndSiegeEmplacements();
        _colonistLogistics = new ColonistLogisticsEngine(colonistCount: 256, stockpileCapacity: 256);
        _colonistLogistics.ReanchorSettlement(new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));
        _colonistLogistics.ColonyStockpile = _constructionStockpile;
        _colonistLogistics.WorldVolume = _voxelWorld;
        _colonistLogistics.Stratigraphy = _stratigraphy;
        _colonistLogistics.DormitoryPos = new SVector3(_shelterCenterPos.X + 1.5f, _shelterCenterPos.Y + 1.0f, _shelterCenterPos.Z + 1.5f);

        // The colony stockpile has its position from the start (same cell as the builder crew muster), so a colonist
        // can haul or harvest into it before the crew musters. The worker starts later: no other thread reads it yet.
        var (stockX, stockSurfaceY, stockZ) = ResolveColonyStockpileCell();
        _constructionStockpile.Position = new SVector3(stockX + 0.5f, stockSurfaceY + 1.0f, stockZ + 0.5f);
        _colonistLogistics.DiningStockpilePos = _constructionStockpile.Position;
        _colonistLogisticsPresenter = new ColonistLogisticsPresenter { Name = "ColonistLogisticsPresenter" };
        AddChild(_colonistLogisticsPresenter);
    }

    /// <summary>Makes the SimBot playtest scout and its rig near the spawn.</summary>
    private void InitializeSimBotExplorer(Vector3 spawnPos)
    {
        // Phase 11 Sprint 2: Live Embodied SimBot Explorer & Teleological Playtest Scout
        float simBotX = spawnPos.X + 6.0f;
        float simBotZ = spawnPos.Z + 6.0f;
        float simBotY = (_stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)simBotX, (int)simBotZ) : spawnPos.Y) + 1.5f;
        _simBotHarness = new SimBotPlaytestHarness(new SVector3(simBotX, simBotY, simBotZ), _stratigraphy, patrolRadiusMeters: 22.0f);
        _simBotRig = new HumanoidVoxelRigNode { Name = "SimBotExplorerScout" };
        AddChild(_simBotRig);
    }
}
