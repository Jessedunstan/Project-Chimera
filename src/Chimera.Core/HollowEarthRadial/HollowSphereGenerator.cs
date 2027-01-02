using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Configuration for carving a smooth 3D Dual-Contouring hollow sphere inside <see cref="VoxelWorld"/>.
/// Pure C# unmanaged struct; all terrain relief and cavern geometry derive deterministically from <see cref="Seed"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HollowSphereConfig : IEquatable<HollowSphereConfig>
{
    public readonly ulong Seed;
    public readonly Vector3 SphereCenter;
    public readonly float InnerRadius;
    public readonly float OuterRadius;
    public readonly float ReliefAmplitude;
    public readonly float ReliefFrequency;
    public readonly float SoilLayerThickness;
    public readonly float BedrockLayerThickness;
    public readonly float CavernThreshold;
    public readonly float ManaSeaOuterRadius;

    public bool HasManaSea => ManaSeaOuterRadius > OuterRadius;
    public float EffectiveOuterRadius => MathF.Max(OuterRadius, ManaSeaOuterRadius);

    public static HollowSphereConfig Default => new(
        seed: HollowEarthSeedMirror.CanonicalTestSeed,
        sphereCenter: Vector3.Zero,
        innerRadius: 28.0f,
        outerRadius: 38.0f,
        reliefAmplitude: 2.75f,
        reliefFrequency: 2.6f,
        soilLayerThickness: 2.5f,
        bedrockLayerThickness: 2.5f,
        cavernThreshold: 0.085f,
        manaSeaOuterRadius: 44.0f);

    /// <summary>
    /// Creates a full regular-map-scale (+/-500m) Hollow Earth configuration with an 840m diameter
    /// interior cavity (<c>InnerRadius = 420m</c>), 140m deep stratified crust (<c>OuterRadius = 560m</c>),
    /// and a 60m deep outer bioluminescent Blue Sea of Mana Lake (<c>ManaSeaOuterRadius = 620m</c>).
    /// Stream chunks on demand via <see cref="HollowSphereGenerator.CreateStreamingWorld"/> and
    /// <see cref="HollowSphereGenerator.CarveChunk"/>.
    /// </summary>
    public static HollowSphereConfig CreateFullScale(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default) => new(
        seed: seed,
        sphereCenter: sphereCenter,
        innerRadius: 420.0f,
        outerRadius: 560.0f,
        reliefAmplitude: 72.0f,
        reliefFrequency: 4.5f,
        soilLayerThickness: 6.0f,
        bedrockLayerThickness: 8.0f,
        cavernThreshold: 0.095f,
        manaSeaOuterRadius: 620.0f);

    /// <summary>
    /// Creates an expanded 1.8 km interior diameter Hollow Earth configuration (<c>InnerRadius = 900m</c>,
    /// <c>OuterRadius = 1160m</c>, <c>ManaSeaOuterRadius = 1240m</c>) — 4.6x the interior surface area of
    /// <see cref="CreateFullScale"/> with dramatic 400% verticality mountain ranges and regional biomes.
    /// </summary>
    public static HollowSphereConfig CreateExpandedScale(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default) => new(
        seed: seed,
        sphereCenter: sphereCenter,
        innerRadius: 900.0f,
        outerRadius: 1160.0f,
        reliefAmplitude: 104.0f,
        reliefFrequency: 6.5f,
        soilLayerThickness: 6.5f,
        bedrockLayerThickness: 10.0f,
        cavernThreshold: 0.095f,
        manaSeaOuterRadius: 1240.0f);

    /// <summary>
    /// Creates a 10 km interior diameter Hollow Earth configuration (<c>InnerRadius = 5000m</c>,
    /// <c>OuterRadius = 5650m</c>, <c>ManaSeaOuterRadius = 5750m</c>) — 141x the interior surface area of
    /// <see cref="CreateFullScale"/> with dramatic 400% verticality continental mountain ranges, deep oceans, and regional biomes.
    /// </summary>
    public static HollowSphereConfig CreateTenKmScale(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default) => new(
        seed: seed,
        sphereCenter: sphereCenter,
        innerRadius: 5000.0f,
        outerRadius: 5650.0f,
        reliefAmplitude: 320.0f,
        reliefFrequency: 18.0f,
        soilLayerThickness: 7.0f,
        bedrockLayerThickness: 12.0f,
        cavernThreshold: 0.095f,
        manaSeaOuterRadius: 5750.0f);

    /// <summary>
    /// Creates a 20 km interior diameter Hollow Earth configuration (<c>InnerRadius = 10000m</c>,
    /// <c>OuterRadius = 10900m</c>, <c>ManaSeaOuterRadius = 11020m</c>) — 4x the interior surface area of
    /// <see cref="CreateTenKmScale"/> with vast 400% verticality continental mountain chains, deep oceans, and deep regional biomes.
    /// </summary>
    public static HollowSphereConfig CreateTwentyKmScale(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default) => new(
        seed: seed,
        sphereCenter: sphereCenter,
        innerRadius: 10000.0f,
        outerRadius: 10900.0f,
        reliefAmplitude: 460.0f,
        reliefFrequency: 26.0f,
        soilLayerThickness: 7.5f,
        bedrockLayerThickness: 14.0f,
        cavernThreshold: 0.095f,
        manaSeaOuterRadius: 11020.0f);

    public HollowSphereConfig(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default,
        float innerRadius = 28.0f,
        float outerRadius = 38.0f,
        float reliefAmplitude = 2.75f,
        float reliefFrequency = 2.6f,
        float soilLayerThickness = 2.5f,
        float bedrockLayerThickness = 2.5f,
        float cavernThreshold = 0.085f,
        float manaSeaOuterRadius = -1.0f)
    {
        if (innerRadius < 8.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(innerRadius), innerRadius, "InnerRadius must be >= 8.0f voxels.");
        }
        if (outerRadius < innerRadius + 4.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(outerRadius), outerRadius, "OuterRadius must be at least InnerRadius + 4.0f voxels.");
        }
        if (manaSeaOuterRadius >= 0.0f && manaSeaOuterRadius < outerRadius)
        {
            throw new ArgumentOutOfRangeException(nameof(manaSeaOuterRadius), manaSeaOuterRadius, "ManaSeaOuterRadius must be >= OuterRadius when specified.");
        }

        Seed = seed;
        SphereCenter = sphereCenter;
        InnerRadius = innerRadius;
        OuterRadius = outerRadius;
        ReliefAmplitude = Math.Clamp(reliefAmplitude, 0.0f, MathF.Max(0.0f, (outerRadius - innerRadius) * 0.55f));
        ReliefFrequency = MathF.Max(0.25f, reliefFrequency);
        SoilLayerThickness = Math.Clamp(soilLayerThickness, 0.5f, outerRadius - innerRadius - 1.5f);
        BedrockLayerThickness = Math.Clamp(bedrockLayerThickness, 1.0f, outerRadius - innerRadius - 1.5f);
        CavernThreshold = Math.Clamp(cavernThreshold, 0.0f, 0.35f);
        ManaSeaOuterRadius = manaSeaOuterRadius < 0.0f ? outerRadius : manaSeaOuterRadius;
    }

    public bool Equals(HollowSphereConfig other) =>
        Seed == other.Seed &&
        SphereCenter.Equals(other.SphereCenter) &&
        InnerRadius.Equals(other.InnerRadius) &&
        OuterRadius.Equals(other.OuterRadius) &&
        ReliefAmplitude.Equals(other.ReliefAmplitude) &&
        ReliefFrequency.Equals(other.ReliefFrequency) &&
        SoilLayerThickness.Equals(other.SoilLayerThickness) &&
        BedrockLayerThickness.Equals(other.BedrockLayerThickness) &&
        CavernThreshold.Equals(other.CavernThreshold) &&
        ManaSeaOuterRadius.Equals(other.ManaSeaOuterRadius);

    public override bool Equals(object? obj) => obj is HollowSphereConfig other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Seed, SphereCenter, InnerRadius, OuterRadius, ReliefAmplitude, ManaSeaOuterRadius);
}

/// <summary>
/// Distinct regional surface biomes distributed across the 360-degree Hollow Earth interior.
/// </summary>
public enum HollowBiomeKind : byte
{
    EmeraldJungle = 0,
    AlpinePeaks = 1,
    VolcanicBasalt = 2,
    RedwoodHighlands = 3,
    AmethystCrystalGrove = 4,
    SunlitMesa = 5
}

/// <summary>
/// Macro-regional geological lithology province shaping surface exposures, canyon escarpments,
/// soil depth, and mineral/ore/gem assemblage weights across the Hollow Earth crust.
/// </summary>
public enum HollowGeologicalProvince : byte
{
    SedimentaryEvaporiteBasin = 0,
    KarstEscarpment = 1,
    VolcanicIgneousBelt = 2,
    PlutonicAlpineMassif = 3
}

/// <summary>
/// 15 distinct procedural subterranean generation archetypes driven by depth,
/// <see cref="HollowGeologicalProvince"/>, subterranean hydrology moisture, and geothermal gradient.
/// </summary>
public enum HollowUndergroundArchetype : byte
{
    BasaltLavaTubes = 0,
    AmethystCrystalGeodes = 1,
    KarstLimestoneCathedrals = 2,
    FloodedCenoteAbyss = 3,
    BioluminescentFungalGrotto = 4,
    EvaporiteSaltPillarHalls = 5,
    ObsidianRiftChasms = 6,
    CoalSeamMineGalleries = 7,
    GneissFoldedVaults = 8,
    SandstoneSlotCanyons = 9,
    QuartziteMirrorCaves = 10,
    SlateFissureLabyrinths = 11,
    MarbleSculptedRotundas = 12,
    OreVeinDwarvenDeeps = 13,
    SladeAbyssalHollows = 14
}

/// <summary>
/// Unified unmanaged microclimate sample at a surface direction on the Hollow Earth interior shell,
/// driving both terrain soil/cliff transitions and forest spacing/canopy scaling. Allocates 0 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HollowTerrainMicroclimate : IEquatable<HollowTerrainMicroclimate>
{
    public readonly float Moisture01;
    public readonly float Fertility01;
    public readonly float Slope01;
    public readonly float Shelter01;
    public readonly float MacroProvince01;
    public readonly float ForestStand01;
    public readonly float Talus01;
    public readonly HollowBiomeKind Biome;
    public readonly HollowGeologicalProvince Province;

    public HollowTerrainMicroclimate(
        float moisture01,
        float fertility01,
        float slope01,
        float shelter01,
        float macroProvince01,
        float forestStand01,
        HollowBiomeKind biome)
        : this(
            moisture01,
            fertility01,
            slope01,
            shelter01,
            macroProvince01,
            forestStand01,
            talus01: 0.0f,
            biome,
            HollowGeologicalProvince.SedimentaryEvaporiteBasin)
    {
    }

    public HollowTerrainMicroclimate(
        float moisture01,
        float fertility01,
        float slope01,
        float shelter01,
        float macroProvince01,
        float forestStand01,
        float talus01,
        HollowBiomeKind biome,
        HollowGeologicalProvince province)
    {
        Moisture01 = moisture01;
        Fertility01 = fertility01;
        Slope01 = slope01;
        Shelter01 = shelter01;
        MacroProvince01 = macroProvince01;
        ForestStand01 = forestStand01;
        Talus01 = talus01;
        Biome = biome;
        Province = province;
    }

    public bool Equals(HollowTerrainMicroclimate other) =>
        Moisture01.Equals(other.Moisture01) &&
        Fertility01.Equals(other.Fertility01) &&
        Slope01.Equals(other.Slope01) &&
        Shelter01.Equals(other.Shelter01) &&
        MacroProvince01.Equals(other.MacroProvince01) &&
        ForestStand01.Equals(other.ForestStand01) &&
        Talus01.Equals(other.Talus01) &&
        Biome == other.Biome &&
        Province == other.Province;

    public override bool Equals(object? obj) => obj is HollowTerrainMicroclimate other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(
        HashCode.Combine(Moisture01, Fertility01, Slope01, Shelter01),
        HashCode.Combine(MacroProvince01, ForestStand01, Talus01, Biome, Province));
}

/// <summary>
/// Unmanaged descriptor for a seed-generated radial waterfall cascading between Hollow Earth terrain tiers.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HollowWaterfallAnchor : IEquatable<HollowWaterfallAnchor>
{
    public readonly Vector3 TopPosition;
    public readonly Vector3 UpDirection;
    public readonly Vector3 ForwardDirection;
    public readonly float DropHeightMeters;
    public readonly float WidthMeters;

    public HollowWaterfallAnchor(
        Vector3 topPosition,
        Vector3 upDirection,
        Vector3 forwardDirection,
        float dropHeightMeters,
        float widthMeters)
    {
        TopPosition = topPosition;
        UpDirection = upDirection;
        ForwardDirection = forwardDirection;
        DropHeightMeters = dropHeightMeters;
        WidthMeters = widthMeters;
    }

    public bool Equals(HollowWaterfallAnchor other) =>
        TopPosition.Equals(other.TopPosition) &&
        UpDirection.Equals(other.UpDirection) &&
        ForwardDirection.Equals(other.ForwardDirection) &&
        DropHeightMeters.Equals(other.DropHeightMeters) &&
        WidthMeters.Equals(other.WidthMeters);

    public override bool Equals(object? obj) => obj is HollowWaterfallAnchor other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(TopPosition, DropHeightMeters, WidthMeters);
}

/// <summary>
/// Unmanaged summary receipt produced by <see cref="HollowSphereGenerator.Carve"/> or <see cref="HollowSphereGenerator.CarveChunk"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct HollowSphereCarveReceipt
{
    public readonly ulong Seed;
    public readonly Vector3 SphereCenter;
    public readonly ChunkCoord MinChunk;
    public readonly ChunkCoord MaxChunk;
    public readonly int ChunkCount;
    public readonly long SolidVoxelCount;
    public readonly long AirCavityVoxelCount;
    public readonly long MantleCavernVoxelCount;
    public readonly long SoilSurfaceVoxelCount;
    public readonly long ManaSeaVoxelCount;

    public HollowSphereCarveReceipt(
        ulong seed,
        Vector3 sphereCenter,
        ChunkCoord minChunk,
        ChunkCoord maxChunk,
        int chunkCount,
        long solidVoxelCount,
        long airCavityVoxelCount,
        long mantleCavernVoxelCount,
        long soilSurfaceVoxelCount,
        long manaSeaVoxelCount = 0)
    {
        Seed = seed;
        SphereCenter = sphereCenter;
        MinChunk = minChunk;
        MaxChunk = maxChunk;
        ChunkCount = chunkCount;
        SolidVoxelCount = solidVoxelCount;
        AirCavityVoxelCount = airCavityVoxelCount;
        MantleCavernVoxelCount = mantleCavernVoxelCount;
        SoilSurfaceVoxelCount = soilSurfaceVoxelCount;
        ManaSeaVoxelCount = manaSeaVoxelCount;
    }
}

/// <summary>
/// Encapsulates a carved Hollow Earth sphere <see cref="VoxelWorld"/> with a smooth
/// <see cref="DualContourMesher"/> (no flat-Earth heightmap override), reusable <see cref="ChunkMeshDataPool"/>,
/// and central <see cref="DragonSunLighting"/>.
/// </summary>
public sealed class HollowSphereWorld
{
    public HollowSphereConfig Config { get; }
    public HollowSphereCarveReceipt CarveReceipt { get; }
    public VoxelWorld World { get; }
    public DualContourMesher Mesher { get; }
    public ChunkMeshDataPool MeshPool { get; }
    public DragonSunLighting DragonSun { get; }

    public HollowSphereWorld(
        HollowSphereConfig config,
        HollowSphereCarveReceipt carveReceipt,
        VoxelWorld world,
        DualContourMesher mesher,
        ChunkMeshDataPool meshPool,
        DragonSunLighting dragonSun)
    {
        Config = config;
        CarveReceipt = carveReceipt;
        World = world;
        Mesher = mesher;
        MeshPool = meshPool;
        DragonSun = dragonSun;
    }
}

/// <summary>
/// Deterministic 3D Hollow Sphere voxel generator for Project Chimera's Hollow Earth R&amp;D lane.
/// Carves an isotropic 360-degree interior cavity centered at <see cref="HollowSphereConfig.SphereCenter"/>,
/// layers soil, stratified rock, ore/crystal veins, mantle caverns, and outer bedrock from
/// <c>TEST SEED 3249654f4f44954</c>, and prepares smooth <see cref="DualContourMesher"/> extraction.
/// Zero Godot references; 0-byte steady-state allocation in sampling helpers.
/// </summary>
public static class HollowSphereGenerator
{
    private const float VoxelCenterOffset = 0.5f;
    private const float CavernMarginFromInner = 2.5f;
    private const float ShallowMicroPocketMaxDepthMeters = 28.0f;
    private const float MaxEagerCarveRadius = 160.0f;
    private const int CubeSphereBrickSize = 32;
    private const int CubeSphereBrickArea = CubeSphereBrickSize * CubeSphereBrickSize;
    private const int CubeSphereBrickCacheSlots = 32;

    private readonly struct HollowSphereDerivedSeeds
    {
        public readonly ulong BaseSeed;
        public readonly ulong ReliefSeed;
        public readonly ulong CavernSeed;
        public readonly ulong MineralSeed;
        public readonly ulong MoistureSeed;
        public readonly ulong BiomeSeed;
        public readonly ulong LakeSeed;
        public readonly ulong WaterfallSeed;

        public HollowSphereDerivedSeeds(ulong seed)
        {
            BaseSeed = seed;
            ReliefSeed = HollowEarthSeedMirror.DeriveSubSeed(seed, "hollow_relief"u8);
            CavernSeed = HollowEarthSeedMirror.DeriveSubSeed(seed, "hollow_caverns"u8);
            MineralSeed = HollowEarthSeedMirror.DeriveSubSeed(seed, "hollow_minerals"u8);
            MoistureSeed = HollowEarthSeedMirror.DeriveSubSeed(seed, "hollow_moisture"u8);
            BiomeSeed = seed ^ 0x4E67C6A7B8F91D23UL;
            LakeSeed = ReliefSeed ^ 0x9E3779B97F4A7C15UL;
            WaterfallSeed = HollowEarthSeedMirror.DeriveSubSeed(seed, "hollow_waterfalls"u8);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct CubeSphereColumnField
    {
        public float LocalInnerRadius;
        public float MacroProvince01;
        public float MountainUplift01;
        public float CanyonCarve01;
        public float FluvialIncision01;
        public float TalusApron01;
        public float OceanBasin01;
        public float OceanDepth01;
        public float InlandLake01;
        public float LakeDepth01;
        public float RockHardness01;
        public float WatershedFlow01;
        public float CoastalRock01;
        public float Moisture01;
        public float Fertility01;
        public float Slope01;
        public float Shelter01;
        public float ForestStand01;
        public float BiomeMoisture01;
        public float Temperature01;
        public float AridMesa01;
        public float MeanderVortex01;
        public float BoulderPool01;
        public HollowBiomeKind Biome;
        public HollowGeologicalProvince Province;
        public byte Valid;
        private byte _pad;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct CubeSphereBrickSlot
    {
        public ulong Seed;
        public float InnerRadius;
        public float OuterRadius;
        public float ReliefAmplitude;
        public float ReliefFrequency;
        public float SoilLayerThickness;
        public float BedrockLayerThickness;
        public int Face;
        public int BrickX;
        public int BrickY;
        public uint LastUsedTick;
        public byte Occupied;
        private byte _pad0;
        private ushort _pad1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool Matches(in HollowSphereConfig cfg, int face, int bx, int by) =>
            Occupied != 0 &&
            Face == face &&
            BrickX == bx &&
            BrickY == by &&
            Seed == cfg.Seed &&
            InnerRadius.Equals(cfg.InnerRadius) &&
            OuterRadius.Equals(cfg.OuterRadius) &&
            ReliefAmplitude.Equals(cfg.ReliefAmplitude) &&
            ReliefFrequency.Equals(cfg.ReliefFrequency) &&
            SoilLayerThickness.Equals(cfg.SoilLayerThickness) &&
            BedrockLayerThickness.Equals(cfg.BedrockLayerThickness);
    }

    private sealed class CubeSphereFieldLruCache
    {
        public readonly CubeSphereBrickSlot[] Slots = new CubeSphereBrickSlot[CubeSphereBrickCacheSlots];
        public readonly CubeSphereColumnField[] Columns = new CubeSphereColumnField[CubeSphereBrickCacheSlots * CubeSphereBrickArea];
        public uint LruClock;
        public int LastSlot = -1;
    }

    [ThreadStatic]
    private static HollowSphereDerivedSeeds t_cachedSeeds;
    [ThreadStatic]
    private static bool t_hasCachedSeeds;
    [ThreadStatic]
    private static CubeSphereFieldLruCache? t_brickCache;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetDerivedSeeds(ulong seed, out HollowSphereDerivedSeeds seeds)
    {
        if (t_hasCachedSeeds && t_cachedSeeds.BaseSeed == seed)
        {
            seeds = t_cachedSeeds;
            return;
        }

        seeds = new HollowSphereDerivedSeeds(seed);
        t_cachedSeeds = seeds;
        t_hasCachedSeeds = true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static CubeSphereFieldLruCache GetBrickCache() => t_brickCache ??= new CubeSphereFieldLruCache();

    /// <summary>
    /// Creates a fresh <see cref="VoxelWorld"/>, carves the compact hollow sphere defined by <paramref name="config"/>,
    /// marks all chunks dirty, and pairs it with a smooth <see cref="DualContourMesher"/> and <see cref="DragonSunLighting"/>.
    /// For full-scale (+/-500m) worlds, use <see cref="CreateStreamingWorld"/> + <see cref="CarveChunk"/>.
    /// </summary>
    public static HollowSphereWorld CreateCarvedWorld(in HollowSphereConfig config)
    {
        var world = new VoxelWorld
        {
            Stratigraphy = null
        };

        HollowSphereCarveReceipt receipt = Carve(world, in config);

        // Stratigraphy is null for spherical Hollow Earth, while continuousSdfEvaluator preserves exact 0m-drift EvaluateSdf corners on intact terrain.
        HollowSphereConfig sdfConfig = config;
        var mesher = new DualContourMesher(
            stratigraphy: null,
            continuousSdfEvaluator: pos => EvaluateSdf(pos, in sdfConfig));
        var meshPool = new ChunkMeshDataPool(maxCapacity: 256);
        var sunConfig = new DragonSunConfig(
            seed: config.Seed,
            sphereCenter: config.SphereCenter,
            referenceRadius: config.InnerRadius);
        var dragonSun = new DragonSunLighting(in sunConfig);

        return new HollowSphereWorld(config, receipt, world, mesher, meshPool, dragonSun);
    }

    /// <summary>
    /// Convenience overload using <see cref="HollowSphereConfig.Default"/> (<c>TEST SEED 3249654f4f44954</c>).
    /// </summary>
    public static HollowSphereWorld CreateCarvedWorld() => CreateCarvedWorld(HollowSphereConfig.Default);

    /// <summary>
    /// Creates a lazy/streaming <see cref="HollowSphereWorld"/> (e.g., for <see cref="HollowSphereConfig.CreateFullScale"/>)
    /// without eagerly allocating the full sphere volume. Stream individual chunks on demand via <see cref="CarveChunk"/>.
    /// </summary>
    public static HollowSphereWorld CreateStreamingWorld(in HollowSphereConfig config)
    {
        var world = new VoxelWorld
        {
            StreamsChunks = true,
            Stratigraphy = null
        };

        var receipt = new HollowSphereCarveReceipt(
            config.Seed,
            config.SphereCenter,
            default,
            default,
            chunkCount: 0,
            solidVoxelCount: 0,
            airCavityVoxelCount: 0,
            mantleCavernVoxelCount: 0,
            soilSurfaceVoxelCount: 0,
            manaSeaVoxelCount: 0);

        HollowSphereConfig sdfConfig = config;
        var mesher = new DualContourMesher(
            stratigraphy: null,
            continuousSdfEvaluator: pos => EvaluateSdf(pos, in sdfConfig));
        var meshPool = new ChunkMeshDataPool(maxCapacity: 256);
        var sunConfig = new DragonSunConfig(
            seed: config.Seed,
            sphereCenter: config.SphereCenter,
            referenceRadius: config.InnerRadius);
        var dragonSun = new DragonSunLighting(in sunConfig);

        return new HollowSphereWorld(config, receipt, world, mesher, meshPool, dragonSun);
    }

    /// <summary>
    /// Lazily carves a single <c>16x16x16</c> chunk at <paramref name="coord"/> into <paramref name="world"/>
    /// according to <paramref name="config"/> (including interior cavity, stratified crust, mantle caverns,
    /// outer <see cref="MaterialId.RockSlade"/> barrier, and outer Blue Sea of Mana Lake).
    /// </summary>
    public static HollowSphereCarveReceipt CarveChunk(
        VoxelWorld world,
        in HollowSphereConfig config,
        ChunkCoord coord)
    {
        ArgumentNullException.ThrowIfNull(world);

        VoxelChunk chunk = world.GetOrCreateChunk(coord);
        return CarveDetachedChunk(chunk, in config);
    }

    /// <summary>
    /// Pure per-chunk carve into a detached <see cref="VoxelChunk"/> (thread-safe, zero world lock).
    /// </summary>
    public static HollowSphereCarveReceipt CarveDetachedChunk(
        VoxelChunk chunk,
        in HollowSphereConfig config)
    {
        ArgumentNullException.ThrowIfNull(chunk);

        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);
        ChunkCoord coord = chunk.Coord;

        CarveChunkWithSeedsInto(
            chunk,
            in config,
            coord,
            in seeds,
            out long solidCount,
            out long airCavityCount,
            out long mantleCavernCount,
            out long soilSurfaceCount,
            out long manaSeaCount);

        return new HollowSphereCarveReceipt(
            config.Seed,
            config.SphereCenter,
            coord,
            coord,
            chunkCount: 1,
            solidCount,
            airCavityCount,
            mantleCavernCount,
            soilSurfaceCount,
            manaSeaCount);
    }

    /// <summary>
    /// Carves the hollow sphere directly into <paramref name="world"/> across the chunk bounding box covering
    /// <see cref="HollowSphereConfig.SphereCenter"/> +/- (<see cref="HollowSphereConfig.EffectiveOuterRadius"/> + 2).
    /// Intended for compact spheres; full-scale spheres (&gt; 160m radius) must stream via <see cref="CarveChunk"/>.
    /// </summary>
    public static HollowSphereCarveReceipt Carve(VoxelWorld world, in HollowSphereConfig config)
    {
        ArgumentNullException.ThrowIfNull(world);

        float effectiveRadius = config.EffectiveOuterRadius;
        if (effectiveRadius > MaxEagerCarveRadius)
        {
            throw new InvalidOperationException(
                $"EffectiveOuterRadius ({effectiveRadius:F1}m) exceeds eager Carve() limit ({MaxEagerCarveRadius:F1}m). " +
                "Use CreateStreamingWorld() and CarveChunk() to stream +/-500m worlds lazily.");
        }

        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);

        int padding = 2;
        int minWx = (int)MathF.Floor(config.SphereCenter.X - effectiveRadius - padding);
        int maxWx = (int)MathF.Ceiling(config.SphereCenter.X + effectiveRadius + padding);
        int minWy = (int)MathF.Floor(config.SphereCenter.Y - effectiveRadius - padding);
        int maxWy = (int)MathF.Ceiling(config.SphereCenter.Y + effectiveRadius + padding);
        int minWz = (int)MathF.Floor(config.SphereCenter.Z - effectiveRadius - padding);
        int maxWz = (int)MathF.Ceiling(config.SphereCenter.Z + effectiveRadius + padding);

        ChunkCoord minChunk = VoxelWorld.WorldToChunk(minWx, minWy, minWz, out _, out _, out _);
        ChunkCoord maxChunk = VoxelWorld.WorldToChunk(maxWx, maxWy, maxWz, out _, out _, out _);

        long solidCount = 0;
        long airCavityCount = 0;
        long mantleCavernCount = 0;
        long soilSurfaceCount = 0;
        long manaSeaCount = 0;
        int chunkCount = 0;

        for (int cz = minChunk.Z; cz <= maxChunk.Z; cz++)
        {
            for (int cy = minChunk.Y; cy <= maxChunk.Y; cy++)
            {
                for (int cx = minChunk.X; cx <= maxChunk.X; cx++)
                {
                    ChunkCoord coord = new(cx, cy, cz);
                    chunkCount++;

                    CarveChunkWithSeeds(
                        world,
                        in config,
                        coord,
                        in seeds,
                        out long cSolid,
                        out long cAir,
                        out long cCavern,
                        out long cSoil,
                        out long cMana);

                    solidCount += cSolid;
                    airCavityCount += cAir;
                    mantleCavernCount += cCavern;
                    soilSurfaceCount += cSoil;
                    manaSeaCount += cMana;
                }
            }
        }

        world.MarkAllChunksDirty();

        return new HollowSphereCarveReceipt(
            config.Seed,
            config.SphereCenter,
            minChunk,
            maxChunk,
            chunkCount,
            solidCount,
            airCavityCount,
            mantleCavernCount,
            soilSurfaceCount,
            manaSeaCount);
    }

    private static void FillChunkUniform(VoxelChunk chunk, in Voxel voxel)
    {
        for (int lz = 0; lz < VoxelChunk.SizeZ; lz++)
        {
            for (int ly = 0; ly < VoxelChunk.SizeY; ly++)
            {
                for (int lx = 0; lx < VoxelChunk.SizeX; lx++)
                {
                    chunk.SetVoxel(lx, ly, lz, in voxel);
                }
            }
        }
        chunk.IsDirty = true;
    }

    private static void ComputeChunkRadialBounds(
        Vector3 sphereCenter,
        int baseX,
        int baseY,
        int baseZ,
        out float rMin,
        out float rMax)
    {
        float x0 = baseX + VoxelCenterOffset;
        float y0 = baseY + VoxelCenterOffset;
        float z0 = baseZ + VoxelCenterOffset;
        float x1 = baseX + (VoxelChunk.SizeX - 1) + VoxelCenterOffset;
        float y1 = baseY + (VoxelChunk.SizeY - 1) + VoxelCenterOffset;
        float z1 = baseZ + (VoxelChunk.SizeZ - 1) + VoxelCenterOffset;

        float cx = Math.Clamp(sphereCenter.X, x0, x1) - sphereCenter.X;
        float cy = Math.Clamp(sphereCenter.Y, y0, y1) - sphereCenter.Y;
        float cz = Math.Clamp(sphereCenter.Z, z0, z1) - sphereCenter.Z;
        float minSq = (cx * cx) + (cy * cy) + (cz * cz);
        rMin = minSq > 1e-8f ? MathF.Sqrt(minSq) : 0.0f;

        float fx = MathF.Max(MathF.Abs(sphereCenter.X - x0), MathF.Abs(sphereCenter.X - x1));
        float fy = MathF.Max(MathF.Abs(sphereCenter.Y - y0), MathF.Abs(sphereCenter.Y - y1));
        float fz = MathF.Max(MathF.Abs(sphereCenter.Z - z0), MathF.Abs(sphereCenter.Z - z1));
        float maxSq = (fx * fx) + (fy * fy) + (fz * fz);
        rMax = maxSq > 1e-8f ? MathF.Sqrt(maxSq) : 0.0f;
    }

    private static void CarveChunkWithSeeds(
        VoxelWorld world,
        in HollowSphereConfig config,
        ChunkCoord coord,
        in HollowSphereDerivedSeeds seeds,
        out long solidCount,
        out long airCavityCount,
        out long mantleCavernCount,
        out long soilSurfaceCount,
        out long manaSeaCount)
    {
        VoxelChunk chunk = world.GetOrCreateChunk(coord);
        CarveChunkWithSeedsInto(
            chunk,
            in config,
            coord,
            in seeds,
            out solidCount,
            out airCavityCount,
            out mantleCavernCount,
            out soilSurfaceCount,
            out manaSeaCount);
    }

    private static void CarveChunkWithSeedsInto(
        VoxelChunk chunk,
        in HollowSphereConfig config,
        ChunkCoord coord,
        in HollowSphereDerivedSeeds seeds,
        out long solidCount,
        out long airCavityCount,
        out long mantleCavernCount,
        out long soilSurfaceCount,
        out long manaSeaCount)
    {
        int baseX = coord.X * VoxelChunk.SizeX;
        int baseY = coord.Y * VoxelChunk.SizeY;
        int baseZ = coord.Z * VoxelChunk.SizeZ;

        solidCount = 0;
        airCavityCount = 0;
        mantleCavernCount = 0;
        soilSurfaceCount = 0;
        manaSeaCount = 0;

        // Radial AABB shell early-outs for air/solid/Mana-Sea shells well outside the relief band.
        ComputeChunkRadialBounds(config.SphereCenter, baseX, baseY, baseZ, out float rMin, out float rMax);
        const int chunkVoxelCount = VoxelChunk.SizeX * VoxelChunk.SizeY * VoxelChunk.SizeZ;

        if (rMin > config.EffectiveOuterRadius + 0.05f)
        {
            FillChunkUniform(chunk, Voxel.Air);
            return;
        }

        if (config.HasManaSea && rMin > config.OuterRadius + 0.05f && rMax <= config.ManaSeaOuterRadius - 0.05f)
        {
            Voxel manaVoxel = Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 310, bioluminescence: 220, fluidVolume: 255);
            FillChunkUniform(chunk, in manaVoxel);
            manaSeaCount = chunkVoxelCount;
            return;
        }

        float bedrockInner = config.OuterRadius - config.BedrockLayerThickness;
        if (rMin >= bedrockInner + 0.05f && rMax <= config.OuterRadius - 0.05f)
        {
            Voxel bedrockVoxel = Voxel.CreateSolid(MaterialId.RockSlade, (ushort)(Voxel.StandardRoomTemperatureK + 18));
            FillChunkUniform(chunk, in bedrockVoxel);
            solidCount = chunkVoxelCount;
            return;
        }

        float minPossibleInner;
        if (config.ReliefAmplitude <= 0.0f)
        {
            minPossibleInner = config.InnerRadius;
        }
        else if (config.InnerRadius >= 100.0f)
        {
            float maxInwardReach = MathF.Max(config.ReliefAmplitude * 1.15f, config.InnerRadius >= 1500.0f ? 360.0f : 155.0f);
            float archMargin = config.CavernThreshold > 0.0f ? 30.0f : 28.0f;
            minPossibleInner = MathF.Max(4.0f, config.InnerRadius - maxInwardReach) - archMargin;
        }
        else
        {
            minPossibleInner = MathF.Max(4.0f, config.InnerRadius - (config.ReliefAmplitude * 1.65f));
        }

        if (rMax < minPossibleInner - 1.5f && rMax < config.InnerRadius - 1.5f)
        {
            FillChunkUniform(chunk, Voxel.Air);
            airCavityCount = chunkVoxelCount;
            return;
        }

        for (int lz = 0; lz < VoxelChunk.SizeZ; lz++)
        {
            int wz = baseZ + lz;
            for (int ly = 0; ly < VoxelChunk.SizeY; ly++)
            {
                int wy = baseY + ly;
                for (int lx = 0; lx < VoxelChunk.SizeX; lx++)
                {
                    int wx = baseX + lx;
                    Voxel voxel = EvaluateVoxelWithSeeds(
                        in config,
                        in seeds,
                        wx, wy, wz,
                        out bool isInnerCavity,
                        out bool isMantleCavern,
                        out bool isSoilSurface,
                        out bool isManaSea);

                    chunk.SetVoxel(lx, ly, lz, in voxel);

                    if (voxel.IsSolid)
                    {
                        solidCount++;
                        if (isSoilSurface)
                        {
                            soilSurfaceCount++;
                        }
                    }
                    else if (isManaSea)
                    {
                        manaSeaCount++;
                    }
                    else if (isInnerCavity)
                    {
                        airCavityCount++;
                    }
                    else if (isMantleCavern)
                    {
                        mantleCavernCount++;
                    }
                }
            }
        }

        chunk.IsDirty = true;
    }

    /// <summary>
    /// Evaluates the continuous Signed Distance Field (SDF) at <paramref name="worldPos"/> in meters.
    /// Convention: <c>&gt; 0</c> in air/fluid cavity/caverns/exterior, <c>0</c> on the smooth solid isosurface,
    /// <c>&lt; 0</c> inside solid crust. Thus <c>normalize(grad(SDF))</c> points outward from solid into open space.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateSdf(Vector3 worldPos, in HollowSphereConfig config)
    {
        Vector3 offset = worldPos - config.SphereCenter;
        float distSq = offset.LengthSquared();
        float r = distSq > 1e-8f ? MathF.Sqrt(distSq) : 0.0f;
        Vector3 dir = r > 1e-4f ? offset / r : Vector3.UnitX;

        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);
        SampleColumnFieldBilinear(in config, in seeds, dir, out CubeSphereColumnField col);
        float localInnerRadius = col.LocalInnerRadius;

        float dInner = localInnerRadius - r;   // > 0 inside interior cavity, < 0 inside shell
        float dOuter = r - config.OuterRadius; // < 0 inside shell, > 0 in Mana Sea / exterior
        float shellSdf = MathF.Max(dInner, dOuter);

        // Natural stone cave entrance arches & reinforced buttress shoulders (~3% of dry land, full-scale only)
        if (config.InnerRadius >= 100.0f && config.CavernThreshold > 0.0f)
        {
            EvaluateCaveEntranceArch(
                in config,
                seeds.ReliefSeed,
                seeds.CavernSeed,
                dir,
                localInnerRadius,
                r,
                out float archCrownSdf,
                out _,
                out _,
                out _);
            if (archCrownSdf < shellSdf)
            {
                shellSdf = archCrownSdf;
            }
        }

        // Arizona desert eroded spires, mushroom-capped hoodoos, and carved natural sandstone arches
        if (config.InnerRadius >= 100.0f && col.AridMesa01 > 0.14f)
        {
            float desertLandmarkSdf = EvaluateDesertLandmarkSdf(
                in config,
                seeds.ReliefSeed,
                dir,
                in col,
                worldPos.X,
                worldPos.Y,
                worldPos.Z,
                r,
                out _,
                out _);
            if (desertLandmarkSdf < shellSdf)
            {
                shellSdf = desertLandmarkSdf;
            }
        }

        if (config.CavernThreshold > 0.0f)
        {
            float depthFromInner = r - localInnerRadius;
            float distFromOuter = config.OuterRadius - r;
            float cavernSdf = EvaluateCavernSdf(
                in config,
                in seeds,
                in col,
                worldPos.X,
                worldPos.Y,
                worldPos.Z,
                r,
                dir,
                depthFromInner,
                distFromOuter,
                out _,
                out _,
                out _,
                out _);
            shellSdf = MathF.Max(shellSdf, cavernSdf);
        }

        return shellSdf;
    }

    /// <summary>
    /// Evaluates which of the 15 underground cave/biome archetypes governs <paramref name="worldPos"/>,
    /// along with local subterranean moisture and geothermal heat in <c>[0..1]</c>. Allocates 0 bytes.
    /// </summary>
    public static HollowUndergroundArchetype EvaluateUndergroundArchetypeAt(
        in HollowSphereConfig config,
        Vector3 worldPos,
        out float moisture01,
        out float thermal01)
    {
        Vector3 offset = worldPos - config.SphereCenter;
        float distSq = offset.LengthSquared();
        float r = distSq > 1e-8f ? MathF.Sqrt(distSq) : 0.0f;
        Vector3 dir = r > 1e-4f ? offset / r : Vector3.UnitX;

        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);
        SampleColumnFieldBilinear(in config, in seeds, dir, out CubeSphereColumnField col);

        float depthFromInner = MathF.Max(0.0f, r - col.LocalInnerRadius);
        float shellSpan = MathF.Max(1.0f, config.OuterRadius - col.LocalInnerRadius - config.BedrockLayerThickness);
        float shellProgress = Math.Clamp(depthFromInner / shellSpan, 0.0f, 1.0f);

        return EvaluateUndergroundArchetypeCore(
            seeds.CavernSeed,
            seeds.MoistureSeed,
            worldPos.X,
            worldPos.Y,
            worldPos.Z,
            shellProgress,
            col.Province,
            out moisture01,
            out thermal01);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static HollowUndergroundArchetype EvaluateUndergroundArchetypeCore(
        ulong cavernSeed,
        ulong moistureSeed,
        float px,
        float py,
        float pz,
        float shellProgress,
        HollowGeologicalProvince province,
        out float moisture01,
        out float thermal01)
    {
        float moistN = DeterministicNoise3D.Noise3D(
            moistureSeed ^ 0x6A09E667F3BCC909UL,
            px * 0.0085f,
            py * 0.0085f,
            pz * 0.0085f);
        moisture01 = Math.Clamp(0.5f + (moistN * 0.55f) - (shellProgress * 0.16f), 0.0f, 1.0f);

        float plumeN = DeterministicNoise3D.Noise3D(
            cavernSeed ^ 0xBB67AE8584CAA73BUL,
            px * 0.0075f,
            py * 0.0075f,
            pz * 0.0075f);
        float volcHeat = province == HollowGeologicalProvince.VolcanicIgneousBelt ? 0.24f : 0.0f;
        thermal01 = Math.Clamp((shellProgress * 0.62f) + volcHeat + (plumeN * 0.28f), 0.0f, 1.0f);

        float zoneN = DeterministicNoise3D.Noise3D(
            cavernSeed ^ 0x3C6EF372FE94F82AUL,
            px * 0.0065f,
            py * 0.0065f,
            pz * 0.0065f);
        float zone01 = Math.Clamp(0.5f + (zoneN * 0.62f), 0.0f, 0.999f);

        if (shellProgress >= 0.88f)
        {
            if (thermal01 >= 0.68f && (province == HollowGeologicalProvince.VolcanicIgneousBelt || zone01 > 0.62f))
                return HollowUndergroundArchetype.BasaltLavaTubes;
            if (zone01 < 0.45f)
                return HollowUndergroundArchetype.SladeAbyssalHollows;
            if (zone01 < 0.72f)
                return HollowUndergroundArchetype.OreVeinDwarvenDeeps;
            return province == HollowGeologicalProvince.VolcanicIgneousBelt
                ? HollowUndergroundArchetype.ObsidianRiftChasms
                : HollowUndergroundArchetype.AmethystCrystalGeodes;
        }

        switch (province)
        {
            case HollowGeologicalProvince.VolcanicIgneousBelt:
                if (thermal01 > 0.56f && zone01 < 0.44f) return HollowUndergroundArchetype.BasaltLavaTubes;
                if (zone01 < 0.72f) return HollowUndergroundArchetype.ObsidianRiftChasms;
                if (moisture01 > 0.54f) return HollowUndergroundArchetype.BioluminescentFungalGrotto;
                return HollowUndergroundArchetype.OreVeinDwarvenDeeps;

            case HollowGeologicalProvince.KarstEscarpment:
                if (shellProgress < 0.42f && moisture01 > 0.52f) return HollowUndergroundArchetype.FloodedCenoteAbyss;
                if (zone01 < 0.34f) return HollowUndergroundArchetype.KarstLimestoneCathedrals;
                if (zone01 < 0.66f) return HollowUndergroundArchetype.MarbleSculptedRotundas;
                return HollowUndergroundArchetype.AmethystCrystalGeodes;

            case HollowGeologicalProvince.SedimentaryEvaporiteBasin:
                if (shellProgress < 0.42f && zone01 < 0.28f) return HollowUndergroundArchetype.SandstoneSlotCanyons;
                if (zone01 < 0.52f) return HollowUndergroundArchetype.EvaporiteSaltPillarHalls;
                if (moisture01 > 0.52f && zone01 < 0.78f) return HollowUndergroundArchetype.BioluminescentFungalGrotto;
                return HollowUndergroundArchetype.CoalSeamMineGalleries;

            default: // PlutonicAlpineMassif
                if (shellProgress < 0.45f && zone01 < 0.42f) return HollowUndergroundArchetype.SlateFissureLabyrinths;
                if (zone01 < 0.62f) return HollowUndergroundArchetype.QuartziteMirrorCaves;
                if (zone01 < 0.84f) return HollowUndergroundArchetype.GneissFoldedVaults;
                return HollowUndergroundArchetype.OreVeinDwarvenDeeps;
        }
    }

    /// <summary>
    /// Evaluates structured subterranean caverns across 15 distinct underground archetypes
    /// (lava tubes, crystal geodes, karst cathedrals, flooded cenotes, fungal grottos, salt halls, etc.)
    /// while suppressing wiggly micro-pockets below <see cref="ShallowMicroPocketMaxDepthMeters"/> except
    /// vesicular pores inside volcanic <see cref="MaterialId.RockBasalt"/>. Allocates 0 bytes.
    /// </summary>
    private static float EvaluateCavernSdf(
        in HollowSphereConfig config,
        in HollowSphereDerivedSeeds seeds,
        in CubeSphereColumnField col,
        float px,
        float py,
        float pz,
        float r,
        Vector3 dir,
        float depthFromInner,
        float distFromOuter,
        out HollowUndergroundArchetype archetype,
        out float heightAboveFloor,
        out float moisture01,
        out float thermal01)
    {
        archetype = HollowUndergroundArchetype.KarstLimestoneCathedrals;
        heightAboveFloor = 0.0f;
        moisture01 = 0.5f;
        thermal01 = 0.3f;

        if (config.CavernThreshold <= 0.0f)
        {
            return -100.0f;
        }

        ulong reliefSeed = seeds.ReliefSeed;
        ulong cavernSeed = seeds.CavernSeed;
        ulong mineralSeed = seeds.MineralSeed;
        ulong moistureSeed = seeds.MoistureSeed;
        float localInnerRadius = col.LocalInnerRadius;

        float marginFromInner = config.InnerRadius >= 100.0f ? 48.0f : CavernMarginFromInner;
        float portalVoidSdf = -100.0f;
        if (config.InnerRadius >= 100.0f)
        {
            // Keep oceans, lakes, and deep basins on a solid rock/bedrock base (>= 180m cavern-free).
            if (localInnerRadius > config.InnerRadius + 0.25f && depthFromInner < 180.0f)
            {
                return -100.0f;
            }

            // Sculpted parametric natural cave entrance arches (~3% of dry land) opening smoothly into deep caverns.
            EvaluateCaveEntranceArch(
                in config,
                reliefSeed,
                cavernSeed,
                dir,
                localInnerRadius,
                r,
                out _,
                out portalVoidSdf,
                out _,
                out float entranceOpen01);
            if (entranceOpen01 > 0.02f)
            {
                float openT = Math.Clamp((entranceOpen01 - 0.05f) / 0.22f, 0.0f, 1.0f);
                openT = openT * openT * (3.0f - (2.0f * openT));
                marginFromInner = 48.0f * (1.0f - openT);
            }
        }
        float bandDist = MathF.Min(
            depthFromInner - marginFromInner,
            distFromOuter - (config.BedrockLayerThickness + 0.5f));
        if (bandDist <= -2.0f)
        {
            return -100.0f;
        }

        if (config.InnerRadius < 100.0f)
        {
            // Compact proving-ground spheres (12..90m): scaled structured tunnels.
            const float cFreq = 0.07f;
            float tA = DeterministicNoise3D.OctaveNoise3D(cavernSeed, px * cFreq, py * cFreq, pz * cFreq, octaves: 2);
            float tB = DeterministicNoise3D.OctaveNoise3D(cavernSeed ^ 0xA24BAED4963EE407UL, px * cFreq, py * cFreq, pz * cFreq, octaves: 2);
            float tubeDist = ((config.CavernThreshold * 1.45f) - MathF.Sqrt((tA * tA) + (tB * tB))) * 12.0f;
            return MathF.Min(bandDist, tubeDist);
        }

        float shellSpan = MathF.Max(1.0f, config.OuterRadius - localInnerRadius - config.BedrockLayerThickness);
        float shellProgress = Math.Clamp(depthFromInner / shellSpan, 0.0f, 1.0f);
        HollowGeologicalProvince province = col.Province;
        archetype = EvaluateUndergroundArchetypeCore(
            cavernSeed,
            moistureSeed,
            px,
            py,
            pz,
            shellProgress,
            province,
            out moisture01,
            out thermal01);

        // 1. Grand subterranean chambers with flat/stepped 22m-tier floors.
        float chamberField = DeterministicNoise3D.OctaveNoise3D(
            cavernSeed ^ 0x517CC1B727220A95UL,
            px * 0.011f,
            py * 0.011f,
            pz * 0.011f,
            octaves: 2,
            persistence: 0.45f,
            lacunarity: 2.0f);
        float chamberRaw = (chamberField - 0.30f) * 62.0f;
        float tierDepth = depthFromInner - (MathF.Floor(depthFromInner / 22.0f) * 22.0f);
        heightAboveFloor = 17.5f - tierDepth;
        float floorCutoff = heightAboveFloor * 2.4f;
        float chamberSdf = MathF.Min(chamberRaw, floorCutoff);

        // 2. Two intersecting low-frequency sweeping 3D tunnel networks (10-22m wide galleries).
        float tubeRad = 0.145f + (config.CavernThreshold * 0.70f);
        float t1a = DeterministicNoise3D.OctaveNoise3D(cavernSeed, px * 0.015f, py * 0.015f, pz * 0.015f, octaves: 2, persistence: 0.45f, lacunarity: 2.0f);
        float t1b = DeterministicNoise3D.OctaveNoise3D(cavernSeed ^ 0xA24BAED4963EE407UL, px * 0.015f, py * 0.015f, pz * 0.015f, octaves: 2, persistence: 0.45f, lacunarity: 2.0f);
        float tube1Dist = (tubeRad - MathF.Sqrt((t1a * t1a) + (t1b * t1b))) * 46.0f;

        float t2a = DeterministicNoise3D.OctaveNoise3D(cavernSeed ^ 0x9E3779B97F4A7C15UL, px * 0.013f, py * 0.013f, pz * 0.013f, octaves: 2, persistence: 0.45f, lacunarity: 2.0f);
        float t2b = DeterministicNoise3D.OctaveNoise3D(cavernSeed ^ 0xBF58476D1CE4E5B9UL, px * 0.013f, py * 0.013f, pz * 0.013f, octaves: 2, persistence: 0.45f, lacunarity: 2.0f);
        float tube2Dist = (tubeRad - MathF.Sqrt((t2a * t2a) + (t2b * t2b))) * 50.0f;

        float majorCavernSdf = MathF.Max(chamberSdf, MathF.Max(tube1Dist, tube2Dist));

        // 3. Archetype-specific structural shaping (zero isolated micro-pockets, purely wide macro sculpting):
        switch (archetype)
        {
            case HollowUndergroundArchetype.BasaltLavaTubes:
                // Smooth rounded arched lava tube dilation
                majorCavernSdf = MathF.Max(majorCavernSdf, tube1Dist + 3.2f);
                break;

            case HollowUndergroundArchetype.AmethystCrystalGeodes:
                // Hollow spherical/ellipsoidal crystal geode cavities carved along chamber bands
                if (chamberField > 0.29f)
                {
                    float geodeWave = MathF.Sin(px * 0.11f) * MathF.Cos(pz * 0.11f);
                    majorCavernSdf = MathF.Max(majorCavernSdf, (chamberField - 0.28f) * 38.0f - (MathF.Abs(geodeWave) * 2.5f));
                }
                break;

            case HollowUndergroundArchetype.KarstLimestoneCathedrals:
            case HollowUndergroundArchetype.EvaporiteSaltPillarHalls:
            {
                // Tall vaulted cathedral / salt halls punctuated by periodic structural pillars
                float pillarGrid = MathF.Abs(MathF.Sin(px * 0.12f)) + MathF.Abs(MathF.Sin(pz * 0.12f));
                float vaultedHall = MathF.Min((chamberField - 0.24f) * 58.0f, (19.0f - tierDepth) * 2.2f);
                if (pillarGrid < 0.28f && vaultedHall > 0.0f)
                {
                    vaultedHall = MathF.Min(vaultedHall, (pillarGrid - 0.28f) * 14.0f);
                }
                majorCavernSdf = MathF.Max(majorCavernSdf, vaultedHall);
                break;
            }

            case HollowUndergroundArchetype.FloodedCenoteAbyss:
                // Vertical cenote sinkhole shafts cutting across depth tiers
                if (chamberField > 0.15f)
                {
                    majorCavernSdf = MathF.Max(majorCavernSdf, (chamberField - 0.20f) * 52.0f);
                }
                break;

            case HollowUndergroundArchetype.BioluminescentFungalGrotto:
                // Wide, flat-floored, low-ceiling spore grottos
                majorCavernSdf = MathF.Max(majorCavernSdf, MathF.Min((chamberField - 0.22f) * 54.0f, (14.5f - tierDepth) * 2.5f));
                break;

            case HollowUndergroundArchetype.ObsidianRiftChasms:
            case HollowUndergroundArchetype.SandstoneSlotCanyons:
            {
                // Sinuous vertical fault rift / slot canyon channels
                float riftWave = DeterministicNoise3D.Noise3D(cavernSeed ^ 0x94D049BB133111EBUL, px * 0.020f, py * 0.020f, pz * 0.020f);
                float slotSdf = (0.14f - MathF.Abs(riftWave)) * 38.0f;
                if (chamberField > 0.05f)
                {
                    majorCavernSdf = MathF.Max(majorCavernSdf, slotSdf);
                }
                break;
            }

            case HollowUndergroundArchetype.CoalSeamMineGalleries:
                // Flat horizontal seam galleries
                majorCavernSdf = MathF.Max(majorCavernSdf, MathF.Min(tube1Dist + 2.4f, (16.5f - tierDepth) * 3.0f));
                break;

            case HollowUndergroundArchetype.GneissFoldedVaults:
            case HollowUndergroundArchetype.SlateFissureLabyrinths:
            {
                // Wavy folded / oblique cleavage gallery modulation inside already-carved chamber spans
                if (chamberField > 0.30f)
                {
                    float fold = MathF.Sin((px * 0.09f) + (pz * 0.09f) + (depthFromInner * 0.16f));
                    majorCavernSdf = MathF.Max(majorCavernSdf, chamberSdf + (fold * 1.2f));
                }
                break;
            }

            case HollowUndergroundArchetype.SladeAbyssalHollows:
                // Deepest abyssal hollows near outer bedrock
                majorCavernSdf += 2.0f;
                break;
        }

        // 4. Depth suppression: below ShallowMicroPocketMaxDepthMeters, suppress tiny openings and
        //    wiggly micro-pockets in non-volcanic strata; allow vesicular pores ONLY inside RockBasalt.
        //    Carved natural cave entrance throats (portalVoidSdf) smoothly breach the shallow crust.
        float deepSdf = MathF.Max(majorCavernSdf, portalVoidSdf);
        if (depthFromInner <= ShallowMicroPocketMaxDepthMeters)
        {
            float shallowKarst = DeterministicNoise3D.Noise3D(
                cavernSeed ^ 0x3C6EF372FE94F82AUL,
                px * 0.045f,
                py * 0.045f,
                pz * 0.045f);
            float shallowPocketSdf = (shallowKarst - 0.42f) * 14.0f;
            deepSdf = MathF.Max(deepSdf, shallowPocketSdf);
        }
        else if (majorCavernSdf <= 0.0f)
        {
            float vesicleNoise = DeterministicNoise3D.Noise3D(
                cavernSeed ^ 0xBB67AE8584CAA73BUL,
                px * 0.24f,
                py * 0.24f,
                pz * 0.24f);
            if (vesicleNoise > 0.38f)
            {
                float strataNoise = DeterministicNoise3D.Noise3D(mineralSeed ^ 0xA5A5A5A55A5A5A5AUL, px * 0.035f, py * 0.035f, pz * 0.035f);
                float warpedProgress = Math.Clamp(shellProgress + (strataNoise * 0.06f), 0.0f, 1.0f);
                float bedNoise = DeterministicNoise3D.Noise3D(mineralSeed ^ 0x517CC1B727220A95UL, px * 0.08f, py * 0.08f, pz * 0.08f)
                    + (MathF.Sin((r * 0.42f) + (strataNoise * 3.1f)) * 0.22f);
                HollowBiomeKind biome = col.Biome;
                MaterialId hostRock = SelectStratifiedRock(warpedProgress, strataNoise, bedNoise, biome, province);
                if (hostRock == MaterialId.RockBasalt)
                {
                    float vesicularSdf = (vesicleNoise - 0.38f) * 6.5f;
                    deepSdf = MathF.Max(deepSdf, vesicularSdf);
                }
            }
        }

        return MathF.Min(bandDist, deepSdf);
    }

    /// <summary>
    /// Computes the smooth unit surface normal <c>normalize(grad(EvaluateSdf))</c> pointing from solid
    /// toward open cavity/exterior space (zero +Y fallback bias). Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 EvaluateSdfNormal(Vector3 worldPos, in HollowSphereConfig config, float eps = 0.05f)
    {
        float step = MathF.Max(1e-3f, eps);
        float gx = EvaluateSdf(worldPos + new Vector3(step, 0.0f, 0.0f), in config) -
                   EvaluateSdf(worldPos - new Vector3(step, 0.0f, 0.0f), in config);
        float gy = EvaluateSdf(worldPos + new Vector3(0.0f, step, 0.0f), in config) -
                   EvaluateSdf(worldPos - new Vector3(0.0f, step, 0.0f), in config);
        float gz = EvaluateSdf(worldPos + new Vector3(0.0f, 0.0f, step), in config) -
                   EvaluateSdf(worldPos - new Vector3(0.0f, 0.0f, step), in config);

        Vector3 grad = new(gx, gy, gz);
        float lenSq = grad.LengthSquared();
        if (float.IsFinite(lenSq) && lenSq > 1e-12f)
        {
            return grad / MathF.Sqrt(lenSq);
        }

        Vector3 offset = worldPos - config.SphereCenter;
        float rSq = offset.LengthSquared();
        return rSq > 1e-8f ? -offset / MathF.Sqrt(rSq) : -Vector3.UnitX;
    }

    /// <summary>
    /// Fast procedural solidity check at integer voxel coordinates (wx, wy, wz) without material/slider synthesis.
    /// Matches <see cref="SampleHollowSphereVoxel"/> solidity 100%. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EvaluateVoxelIsSolid(in HollowSphereConfig config, int wx, int wy, int wz)
    {
        float px = wx + VoxelCenterOffset;
        float py = wy + VoxelCenterOffset;
        float pz = wz + VoxelCenterOffset;

        Vector3 offset = new(
            px - config.SphereCenter.X,
            py - config.SphereCenter.Y,
            pz - config.SphereCenter.Z);

        float distSq = offset.LengthSquared();
        if (distSq > config.OuterRadius * config.OuterRadius)
        {
            return false;
        }

        float r = distSq > 1e-8f ? MathF.Sqrt(distSq) : 0.0f;
        Vector3 dir = r > 1e-4f ? offset / r : Vector3.UnitX;

        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);
        SampleColumnFieldBilinear(in config, in seeds, dir, out CubeSphereColumnField col);
        float localInnerRadius = col.LocalInnerRadius;
        if (r < localInnerRadius)
        {
            if (config.InnerRadius >= 100.0f && config.CavernThreshold > 0.0f)
            {
                EvaluateCaveEntranceArch(
                    in config,
                    seeds.ReliefSeed,
                    seeds.CavernSeed,
                    dir,
                    localInnerRadius,
                    r,
                    out float archCrownSdf,
                    out _,
                    out _,
                    out _);
                if (archCrownSdf <= 0.0f)
                {
                    return true;
                }
            }
            if (config.InnerRadius >= 100.0f && col.AridMesa01 > 0.14f)
            {
                float desertLandmarkSdf = EvaluateDesertLandmarkSdf(
                    in config,
                    seeds.ReliefSeed,
                    dir,
                    in col,
                    px,
                    py,
                    pz,
                    r,
                    out _,
                    out _);
                if (desertLandmarkSdf <= 0.0f)
                {
                    return true;
                }
            }
            return false;
        }

        float depthFromInner = r - localInnerRadius;
        float distFromOuter = config.OuterRadius - r;
        if (distFromOuter <= config.BedrockLayerThickness)
        {
            return true;
        }

        if (config.CavernThreshold > 0.0f)
        {
            if (EvaluateCavernSdf(
                in config,
                in seeds,
                in col,
                px,
                py,
                pz,
                r,
                dir,
                depthFromInner,
                distFromOuter,
                out _,
                out _,
                out _,
                out _) > 0.0f)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Evaluates the local radial inner surface radius along <paramref name="radialDirection"/>
    /// (360-degree isotropic; zero +Y axis bias). Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateLocalInnerRadius(in HollowSphereConfig config, Vector3 radialDirection)
    {
        float lenSq = radialDirection.LengthSquared();
        Vector3 dir = lenSq > 1e-8f ? radialDirection / MathF.Sqrt(lenSq) : Vector3.UnitX;
        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);
        SampleColumnFieldBilinear(in config, in seeds, dir, out CubeSphereColumnField col);
        return col.LocalInnerRadius;
    }

    /// <summary>
    /// Evaluates the local inner radius along the radial direction from <see cref="HollowSphereConfig.SphereCenter"/>
    /// to <paramref name="worldPos"/>. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateLocalInnerRadiusAt(in HollowSphereConfig config, Vector3 worldPos)
    {
        Vector3 offset = worldPos - config.SphereCenter;
        float lenSq = offset.LengthSquared();
        Vector3 dir = lenSq > 1e-8f ? offset / MathF.Sqrt(lenSq) : Vector3.UnitX;
        return EvaluateLocalInnerRadius(in config, dir);
    }

    /// <summary>
    /// Pure deterministic voxel sampler at integer world coordinates (wx, wy, wz). Allocates 0 bytes.
    /// </summary>
    public static Voxel SampleHollowSphereVoxel(
        in HollowSphereConfig config,
        int worldX,
        int worldY,
        int worldZ,
        out bool isInnerCavity,
        out bool isMantleCavern)
    {
        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);

        return EvaluateVoxelWithSeeds(
            in config,
            in seeds,
            worldX, worldY, worldZ,
            out isInnerCavity,
            out isMantleCavern,
            out _,
            out _);
    }

    /// <summary>
    /// Evaluates the macro-regional geological province at <paramref name="radialDirection"/>. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static HollowGeologicalProvince EvaluateGeologicalProvinceAt(in HollowSphereConfig config, Vector3 radialDirection)
    {
        float lenSq = radialDirection.LengthSquared();
        Vector3 dir = lenSq > 1e-8f ? radialDirection / MathF.Sqrt(lenSq) : Vector3.UnitX;
        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);
        SampleColumnFieldBilinear(in config, in seeds, dir, out CubeSphereColumnField col);
        return col.Province;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static HollowGeologicalProvince EvaluateGeologicalProvinceCore(
        ulong reliefSeed,
        float innerRadius,
        Vector3 dir)
    {
        float scaleFreq = innerRadius >= 1500.0f ? MathF.Sqrt(innerRadius / 420.0f) : 1.0f;
        float provFreq = 1.10f * scaleFreq;
        float pA = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x6C62272E07BB0142UL,
            dir.X * provFreq,
            dir.Y * provFreq,
            dir.Z * provFreq,
            octaves: 2,
            persistence: 0.5f,
            lacunarity: 2.0f);
        float pB = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x9E3779B97F4A7C15UL,
            dir.X * (provFreq * 1.15f),
            dir.Y * (provFreq * 1.15f),
            dir.Z * (provFreq * 1.15f),
            octaves: 2,
            persistence: 0.5f,
            lacunarity: 2.0f);

        if (pA < -0.06f) return HollowGeologicalProvince.SedimentaryEvaporiteBasin;
        if (pB < 0.0f) return HollowGeologicalProvince.KarstEscarpment;
        if (pA < 0.14f) return HollowGeologicalProvince.VolcanicIgneousBelt;
        return HollowGeologicalProvince.PlutonicAlpineMassif;
    }

    /// <summary>
    /// Evaluates the deterministic regional biome, mountain range factor (<c>0..1</c>), moisture, and temperature
    /// at a unit radial direction on the Hollow Earth sphere using anisotropic curl-warped biome tendrils
    /// driven by altitude, moisture, and canyon/valley shade. Allocates 0 bytes.
    /// </summary>
    public static HollowBiomeKind EvaluateBiomeAt(
        in HollowSphereConfig config,
        Vector3 radialDirection,
        out float mountainFactor01,
        out float moisture01,
        out float temperature01)
    {
        float lenSq = radialDirection.LengthSquared();
        Vector3 dir = lenSq > 1e-8f ? radialDirection / MathF.Sqrt(lenSq) : Vector3.UnitX;
        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);
        SampleColumnFieldBilinear(in config, in seeds, dir, out CubeSphereColumnField col);
        mountainFactor01 = col.MountainUplift01;
        moisture01 = col.BiomeMoisture01;
        temperature01 = col.Temperature01;
        return col.Biome;
    }

    private static HollowBiomeKind EvaluateBiomeFromRelief(
        in HollowSphereConfig config,
        in HollowSphereDerivedSeeds seeds,
        Vector3 dir,
        float mountainFactor01,
        float canyonCarve01,
        float fluvialIncision01,
        HollowGeologicalProvince province,
        out float moisture01,
        out float temperature01)
    {
        ulong biomeSeed = seeds.BiomeSeed;
        float freqScale = config.InnerRadius >= 1500.0f ? MathF.Sqrt(config.InnerRadius / 420.0f) : 1.0f;

        // Two-stage anisotropic curl/advection warp so biomes crawl naturally in long organic tendrils
        // rather than forming circular/compact blobs.
        float curlFreq1 = 1.45f * freqScale;
        Vector3 adv1 = new(
            DeterministicNoise3D.Noise3D(biomeSeed ^ 0x1111111111111111UL, dir.X * curlFreq1, dir.Y * curlFreq1, dir.Z * curlFreq1),
            DeterministicNoise3D.Noise3D(biomeSeed ^ 0x2222222222222222UL, dir.X * curlFreq1, dir.Y * curlFreq1, dir.Z * curlFreq1),
            DeterministicNoise3D.Noise3D(biomeSeed ^ 0x3333333333333333UL, dir.X * curlFreq1, dir.Y * curlFreq1, dir.Z * curlFreq1));
        Vector3 curl1 = Vector3.Cross(dir, adv1);

        Vector3 midDir = Vector3.Normalize(dir + (curl1 * 0.36f));
        float curlFreq2 = 3.50f * freqScale;
        Vector3 adv2 = new(
            DeterministicNoise3D.Noise3D(biomeSeed ^ 0x4444444444444444UL, midDir.X * curlFreq2, midDir.Y * curlFreq2, midDir.Z * curlFreq2),
            DeterministicNoise3D.Noise3D(biomeSeed ^ 0x5555555555555555UL, midDir.X * curlFreq2, midDir.Y * curlFreq2, midDir.Z * curlFreq2),
            DeterministicNoise3D.Noise3D(biomeSeed ^ 0x6666666666666666UL, midDir.X * curlFreq2, midDir.Y * curlFreq2, midDir.Z * curlFreq2));
        Vector3 curl2 = Vector3.Cross(midDir, adv2);
        Vector3 tendrilDir = Vector3.Normalize(dir + (curl1 * 0.36f) + (curl2 * 0.18f));

        float rawMoist = DeterministicNoise3D.OctaveNoise3D(
            biomeSeed ^ 0x94D049BB133111EBUL,
            tendrilDir.X * (2.25f * freqScale), tendrilDir.Y * (2.25f * freqScale), tendrilDir.Z * (2.25f * freqScale),
            octaves: 3, persistence: 0.52f, lacunarity: 2.05f);
        float rawTemp = DeterministicNoise3D.OctaveNoise3D(
            biomeSeed ^ 0xBF58476D1CE4E5B9UL,
            tendrilDir.X * (1.95f * freqScale), tendrilDir.Y * (1.95f * freqScale), tendrilDir.Z * (1.95f * freqScale),
            octaves: 3, persistence: 0.52f, lacunarity: 2.05f);

        // Altitude cools, while shaded canyon floors and fluvial valleys trap moisture.
        moisture01 = Math.Clamp(
            0.50f + (0.54f * rawMoist) + (canyonCarve01 * 0.18f) + (fluvialIncision01 * 0.14f) - (mountainFactor01 * 0.12f),
            0.0f, 1.0f);
        temperature01 = Math.Clamp(
            0.50f + (0.54f * rawTemp) - (mountainFactor01 * 0.18f) - (canyonCarve01 * 0.08f),
            0.0f, 1.0f);

        if (mountainFactor01 >= 0.42f)
        {
            return (province == HollowGeologicalProvince.VolcanicIgneousBelt || temperature01 > 0.66f)
                ? HollowBiomeKind.VolcanicBasalt
                : HollowBiomeKind.AlpinePeaks;
        }

        if (moisture01 > 0.64f && temperature01 < 0.42f)
        {
            return HollowBiomeKind.AmethystCrystalGrove;
        }

        if (temperature01 > 0.63f && moisture01 < 0.46f)
        {
            return HollowBiomeKind.SunlitMesa;
        }

        if ((province == HollowGeologicalProvince.VolcanicIgneousBelt && temperature01 > 0.58f) ||
            (temperature01 > 0.70f && moisture01 >= 0.44f))
        {
            return HollowBiomeKind.VolcanicBasalt;
        }

        if (moisture01 > 0.54f)
        {
            return HollowBiomeKind.EmeraldJungle;
        }

        return HollowBiomeKind.RedwoodHighlands;
    }

    /// <summary>
    /// Evaluates the unified natural microclimate (moisture, soil fertility, slope, wind shelter,
    /// tectonic province, forest stand affinity, talus apron, and geological province) at
    /// <paramref name="radialDirection"/>. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static HollowTerrainMicroclimate EvaluateMicroclimateAt(in HollowSphereConfig config, Vector3 radialDirection)
    {
        float lenSq = radialDirection.LengthSquared();
        Vector3 dir = lenSq > 1e-8f ? radialDirection / MathF.Sqrt(lenSq) : Vector3.UnitX;
        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);
        SampleColumnFieldBilinear(in config, in seeds, dir, out CubeSphereColumnField col);
        return new HollowTerrainMicroclimate(
            col.Moisture01,
            col.Fertility01,
            col.Slope01,
            col.Shelter01,
            col.MacroProvince01,
            col.ForestStand01,
            col.TalusApron01,
            col.Biome,
            col.Province);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void DirectionToCubeFaceUv(Vector3 dir, out int face, out float u, out float v)
    {
        float ax = MathF.Abs(dir.X);
        float ay = MathF.Abs(dir.Y);
        float az = MathF.Abs(dir.Z);

        if (ax >= ay && ax >= az)
        {
            float inv = ax > 1e-8f ? 1.0f / ax : 1.0f;
            if (dir.X >= 0.0f)
            {
                face = 0;
                u = -dir.Z * inv;
                v = -dir.Y * inv;
            }
            else
            {
                face = 1;
                u = dir.Z * inv;
                v = -dir.Y * inv;
            }
        }
        else if (ay >= ax && ay >= az)
        {
            float inv = ay > 1e-8f ? 1.0f / ay : 1.0f;
            if (dir.Y >= 0.0f)
            {
                face = 2;
                u = dir.X * inv;
                v = dir.Z * inv;
            }
            else
            {
                face = 3;
                u = dir.X * inv;
                v = -dir.Z * inv;
            }
        }
        else
        {
            float inv = az > 1e-8f ? 1.0f / az : 1.0f;
            if (dir.Z >= 0.0f)
            {
                face = 4;
                u = dir.X * inv;
                v = -dir.Y * inv;
            }
            else
            {
                face = 5;
                u = -dir.X * inv;
                v = -dir.Y * inv;
            }
        }

        u = Math.Clamp(u, -1.0f, 1.0f);
        v = Math.Clamp(v, -1.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 CubeFaceUvToDirection(int face, float u, float v)
    {
        Vector3 raw = face switch
        {
            0 => new Vector3(1.0f, -v, -u),
            1 => new Vector3(-1.0f, -v, u),
            2 => new Vector3(u, 1.0f, v),
            3 => new Vector3(u, -1.0f, -v),
            4 => new Vector3(u, -v, 1.0f),
            _ => new Vector3(-u, -v, -1.0f)
        };
        return Vector3.Normalize(raw);
    }

    private static int GetOrAcquireBrickSlot(
        CubeSphereFieldLruCache cache,
        in HollowSphereConfig config,
        int face,
        int brickX,
        int brickY)
    {
        if (cache.LruClock == uint.MaxValue)
        {
            for (int i = 0; i < CubeSphereBrickCacheSlots; i++)
            {
                if (cache.Slots[i].Occupied != 0)
                {
                    cache.Slots[i].LastUsedTick = 1;
                }
            }
            cache.LruClock = 1;
        }
        uint stamp = ++cache.LruClock;

        int last = cache.LastSlot;
        if ((uint)last < CubeSphereBrickCacheSlots && cache.Slots[last].Matches(in config, face, brickX, brickY))
        {
            cache.Slots[last].LastUsedTick = stamp;
            return last;
        }

        int emptySlot = -1;
        int lruSlot = 0;
        uint oldestTick = uint.MaxValue;

        for (int i = 0; i < CubeSphereBrickCacheSlots; i++)
        {
            ref CubeSphereBrickSlot slot = ref cache.Slots[i];
            if (slot.Occupied == 0)
            {
                if (emptySlot < 0)
                {
                    emptySlot = i;
                }
                continue;
            }

            if (slot.Matches(in config, face, brickX, brickY))
            {
                slot.LastUsedTick = stamp;
                cache.LastSlot = i;
                return i;
            }

            if (slot.LastUsedTick < oldestTick)
            {
                oldestTick = slot.LastUsedTick;
                lruSlot = i;
            }
        }

        int targetSlot = emptySlot >= 0 ? emptySlot : lruSlot;
        Array.Clear(cache.Columns, targetSlot * CubeSphereBrickArea, CubeSphereBrickArea);
        cache.Slots[targetSlot] = new CubeSphereBrickSlot
        {
            Seed = config.Seed,
            InnerRadius = config.InnerRadius,
            OuterRadius = config.OuterRadius,
            ReliefAmplitude = config.ReliefAmplitude,
            ReliefFrequency = config.ReliefFrequency,
            SoilLayerThickness = config.SoilLayerThickness,
            BedrockLayerThickness = config.BedrockLayerThickness,
            Face = face,
            BrickX = brickX,
            BrickY = brickY,
            LastUsedTick = stamp,
            Occupied = 1
        };
        cache.LastSlot = targetSlot;
        return targetSlot;
    }

    private static ref readonly CubeSphereColumnField GetOrComputeColumnTexel(
        CubeSphereFieldLruCache cache,
        in HollowSphereConfig config,
        in HollowSphereDerivedSeeds seeds,
        int texelsPerFace,
        int face,
        int texelX,
        int texelY)
    {
        int brickX = texelX >> 5;
        int brickY = texelY >> 5;
        int localX = texelX & 31;
        int localY = texelY & 31;

        int slot = GetOrAcquireBrickSlot(cache, in config, face, brickX, brickY);
        int idx = (slot * CubeSphereBrickArea) + (localY * CubeSphereBrickSize) + localX;
        ref CubeSphereColumnField col = ref cache.Columns[idx];
        if (col.Valid == 0)
        {
            float invSpan = texelsPerFace > 1 ? 2.0f / (texelsPerFace - 1) : 0.0f;
            float u = (texelX * invSpan) - 1.0f;
            float v = (texelY * invSpan) - 1.0f;
            Vector3 dir = CubeFaceUvToDirection(face, u, v);
            ComputeColumnField(in config, in seeds, dir, out col);
            col.Valid = 1;
        }
        return ref col;
    }

    private static void SampleColumnFieldBilinear(
        in HollowSphereConfig config,
        in HollowSphereDerivedSeeds seeds,
        Vector3 dir,
        out CubeSphereColumnField result)
    {
        int bricksPerFace = Math.Clamp((int)MathF.Ceiling(config.InnerRadius / 8.0f), 4, 512);
        int texelsPerFace = bricksPerFace * CubeSphereBrickSize;

        DirectionToCubeFaceUv(dir, out int face, out float u, out float v);
        float fx = ((u * 0.5f) + 0.5f) * (texelsPerFace - 1);
        float fy = ((v * 0.5f) + 0.5f) * (texelsPerFace - 1);

        int ix0 = Math.Clamp((int)MathF.Floor(fx), 0, texelsPerFace - 1);
        int iy0 = Math.Clamp((int)MathF.Floor(fy), 0, texelsPerFace - 1);
        int ix1 = Math.Min(ix0 + 1, texelsPerFace - 1);
        int iy1 = Math.Min(iy0 + 1, texelsPerFace - 1);

        float tx = fx - ix0;
        float ty = fy - iy0;
        float w00 = (1.0f - tx) * (1.0f - ty);
        float w10 = tx * (1.0f - ty);
        float w01 = (1.0f - tx) * ty;
        float w11 = tx * ty;

        CubeSphereFieldLruCache cache = GetBrickCache();
        ref readonly CubeSphereColumnField c00 = ref GetOrComputeColumnTexel(cache, in config, in seeds, texelsPerFace, face, ix0, iy0);
        ref readonly CubeSphereColumnField c10 = ref GetOrComputeColumnTexel(cache, in config, in seeds, texelsPerFace, face, ix1, iy0);
        ref readonly CubeSphereColumnField c01 = ref GetOrComputeColumnTexel(cache, in config, in seeds, texelsPerFace, face, ix0, iy1);
        ref readonly CubeSphereColumnField c11 = ref GetOrComputeColumnTexel(cache, in config, in seeds, texelsPerFace, face, ix1, iy1);

        ref readonly CubeSphereColumnField nearest = ref (tx >= 0.5f
            ? ref (ty >= 0.5f ? ref c11 : ref c10)
            : ref (ty >= 0.5f ? ref c01 : ref c00));

        result = new CubeSphereColumnField
        {
            LocalInnerRadius = (c00.LocalInnerRadius * w00) + (c10.LocalInnerRadius * w10) + (c01.LocalInnerRadius * w01) + (c11.LocalInnerRadius * w11),
            MacroProvince01 = (c00.MacroProvince01 * w00) + (c10.MacroProvince01 * w10) + (c01.MacroProvince01 * w01) + (c11.MacroProvince01 * w11),
            MountainUplift01 = (c00.MountainUplift01 * w00) + (c10.MountainUplift01 * w10) + (c01.MountainUplift01 * w01) + (c11.MountainUplift01 * w11),
            CanyonCarve01 = (c00.CanyonCarve01 * w00) + (c10.CanyonCarve01 * w10) + (c01.CanyonCarve01 * w01) + (c11.CanyonCarve01 * w11),
            FluvialIncision01 = (c00.FluvialIncision01 * w00) + (c10.FluvialIncision01 * w10) + (c01.FluvialIncision01 * w01) + (c11.FluvialIncision01 * w11),
            TalusApron01 = (c00.TalusApron01 * w00) + (c10.TalusApron01 * w10) + (c01.TalusApron01 * w01) + (c11.TalusApron01 * w11),
            OceanBasin01 = (c00.OceanBasin01 * w00) + (c10.OceanBasin01 * w10) + (c01.OceanBasin01 * w01) + (c11.OceanBasin01 * w11),
            OceanDepth01 = (c00.OceanDepth01 * w00) + (c10.OceanDepth01 * w10) + (c01.OceanDepth01 * w01) + (c11.OceanDepth01 * w11),
            InlandLake01 = (c00.InlandLake01 * w00) + (c10.InlandLake01 * w10) + (c01.InlandLake01 * w01) + (c11.InlandLake01 * w11),
            LakeDepth01 = (c00.LakeDepth01 * w00) + (c10.LakeDepth01 * w10) + (c01.LakeDepth01 * w01) + (c11.LakeDepth01 * w11),
            RockHardness01 = (c00.RockHardness01 * w00) + (c10.RockHardness01 * w10) + (c01.RockHardness01 * w01) + (c11.RockHardness01 * w11),
            WatershedFlow01 = (c00.WatershedFlow01 * w00) + (c10.WatershedFlow01 * w10) + (c01.WatershedFlow01 * w01) + (c11.WatershedFlow01 * w11),
            CoastalRock01 = (c00.CoastalRock01 * w00) + (c10.CoastalRock01 * w10) + (c01.CoastalRock01 * w01) + (c11.CoastalRock01 * w11),
            Moisture01 = (c00.Moisture01 * w00) + (c10.Moisture01 * w10) + (c01.Moisture01 * w01) + (c11.Moisture01 * w11),
            Fertility01 = (c00.Fertility01 * w00) + (c10.Fertility01 * w10) + (c01.Fertility01 * w01) + (c11.Fertility01 * w11),
            Slope01 = (c00.Slope01 * w00) + (c10.Slope01 * w10) + (c01.Slope01 * w01) + (c11.Slope01 * w11),
            Shelter01 = (c00.Shelter01 * w00) + (c10.Shelter01 * w10) + (c01.Shelter01 * w01) + (c11.Shelter01 * w11),
            ForestStand01 = (c00.ForestStand01 * w00) + (c10.ForestStand01 * w10) + (c01.ForestStand01 * w01) + (c11.ForestStand01 * w11),
            BiomeMoisture01 = (c00.BiomeMoisture01 * w00) + (c10.BiomeMoisture01 * w10) + (c01.BiomeMoisture01 * w01) + (c11.BiomeMoisture01 * w11),
            Temperature01 = (c00.Temperature01 * w00) + (c10.Temperature01 * w10) + (c01.Temperature01 * w01) + (c11.Temperature01 * w11),
            AridMesa01 = (c00.AridMesa01 * w00) + (c10.AridMesa01 * w10) + (c01.AridMesa01 * w01) + (c11.AridMesa01 * w11),
            MeanderVortex01 = (c00.MeanderVortex01 * w00) + (c10.MeanderVortex01 * w10) + (c01.MeanderVortex01 * w01) + (c11.MeanderVortex01 * w11),
            BoulderPool01 = (c00.BoulderPool01 * w00) + (c10.BoulderPool01 * w10) + (c01.BoulderPool01 * w01) + (c11.BoulderPool01 * w11),
            Biome = nearest.Biome,
            Province = nearest.Province,
            Valid = 1
        };
    }

    private static void ComputeColumnField(
        in HollowSphereConfig config,
        in HollowSphereDerivedSeeds seeds,
        Vector3 dir,
        out CubeSphereColumnField col)
    {
        ulong reliefSeed = seeds.ReliefSeed;
        ulong moistureSeed = seeds.MoistureSeed;
        HollowGeologicalProvince province = EvaluateGeologicalProvinceCore(reliefSeed, config.InnerRadius, dir);

        if (config.ReliefAmplitude <= 0.0f || config.InnerRadius < 100.0f)
        {
            float localInner = EvaluateLocalInnerRadiusCore(in config, reliefSeed, dir, out float macroProv);
            float stepMeters = 4.5f;
            float angularStep = stepMeters / MathF.Max(16.0f, config.InnerRadius);
            Vector3 refAxis = MathF.Abs(dir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            Vector3 tanA = Vector3.Normalize(Vector3.Cross(refAxis, dir));
            Vector3 tanB = Vector3.Cross(dir, tanA);

            float rPosA = EvaluateLocalInnerRadiusCore(in config, reliefSeed, Vector3.Normalize(dir + (tanA * angularStep)), out _);
            float rNegA = EvaluateLocalInnerRadiusCore(in config, reliefSeed, Vector3.Normalize(dir - (tanA * angularStep)), out _);
            float rPosB = EvaluateLocalInnerRadiusCore(in config, reliefSeed, Vector3.Normalize(dir + (tanB * angularStep)), out _);
            float rNegB = EvaluateLocalInnerRadiusCore(in config, reliefSeed, Vector3.Normalize(dir - (tanB * angularStep)), out _);
            float gradA = (rPosA - rNegA) / (2.0f * stepMeters);
            float gradB = (rPosB - rNegB) / (2.0f * stepMeters);
            float slopeGrade = MathF.Sqrt((gradA * gradA) + (gradB * gradB));
            float slope01 = Math.Clamp(slopeGrade / (0.85f + slopeGrade), 0.0f, 1.0f);
            float avgNeighborR = 0.25f * (rPosA + rNegA + rPosB + rNegB);
            float concavity = (localInner - avgNeighborR) / MathF.Max(1.0f, stepMeters * 0.45f);
            float shelter01 = Math.Clamp(0.50f + (concavity * 0.42f) - (slope01 * 0.16f), 0.05f, 0.98f);

            col = new CubeSphereColumnField
            {
                LocalInnerRadius = localInner,
                MacroProvince01 = macroProv,
                RockHardness01 = 0.55f,
                Moisture01 = 0.58f,
                Fertility01 = 0.65f,
                Slope01 = slope01,
                Shelter01 = shelter01,
                ForestStand01 = 0.65f,
                BiomeMoisture01 = 0.58f,
                Temperature01 = 0.50f,
                Biome = HollowBiomeKind.EmeraldJungle,
                Province = province,
                Valid = 1
            };
            return;
        }

        EvaluateTectonicRelief(
            reliefSeed,
            config.InnerRadius,
            dir,
            out float macroProvince01,
            out float mountainUplift01,
            out float canyonCarve01,
            out float fluvialIncision01,
            out float talusApron01,
            out float oceanBasin01,
            out float oceanDepth01,
            out float inlandLake01,
            out float lakeDepth01,
            out Vector3 warpedDir,
            out float spawnMask,
            out float rockHardness01,
            out float watershedFlow01,
            out float coastalRock01,
            out float meanderVortex01,
            out float boulderPool01);

        HollowBiomeKind biome = EvaluateBiomeFromRelief(
            in config,
            in seeds,
            dir,
            mountainUplift01,
            canyonCarve01,
            fluvialIncision01,
            province,
            out float biomeMoisture01,
            out float temperature01);

        float aridMesa01 = EvaluateAridMesaFactor01(
            biome,
            biomeMoisture01,
            temperature01,
            mountainUplift01,
            oceanBasin01,
            inlandLake01,
            spawnMask);

        float localInnerR = EvaluateLocalInnerRadiusFromRelief(
            in config,
            reliefSeed,
            dir,
            province,
            macroProvince01,
            mountainUplift01,
            canyonCarve01,
            fluvialIncision01,
            talusApron01,
            oceanBasin01,
            oceanDepth01,
            inlandLake01,
            lakeDepth01,
            warpedDir,
            spawnMask,
            aridMesa01,
            watershedFlow01,
            meanderVortex01,
            boulderPool01);

        Vector3 rAxis = MathF.Abs(dir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 tA = Vector3.Normalize(Vector3.Cross(rAxis, dir));
        Vector3 tB = Vector3.Cross(dir, tA);
        float sMeters = config.InnerRadius >= 1500.0f ? 8.0f : 4.5f;
        float aStep = sMeters / MathF.Max(16.0f, config.InnerRadius);

        float nrPosA = EvaluateLocalInnerRadiusCore(in config, reliefSeed, Vector3.Normalize(dir + (tA * aStep)), out _);
        float nrNegA = EvaluateLocalInnerRadiusCore(in config, reliefSeed, Vector3.Normalize(dir - (tA * aStep)), out _);
        float nrPosB = EvaluateLocalInnerRadiusCore(in config, reliefSeed, Vector3.Normalize(dir + (tB * aStep)), out _);
        float nrNegB = EvaluateLocalInnerRadiusCore(in config, reliefSeed, Vector3.Normalize(dir - (tB * aStep)), out _);

        float gA = (nrPosA - nrNegA) / (2.0f * sMeters);
        float gB = (nrPosB - nrNegB) / (2.0f * sMeters);
        float sGrade = MathF.Sqrt((gA * gA) + (gB * gB));
        float colSlope01 = Math.Clamp(sGrade / (0.85f + sGrade), 0.0f, 1.0f);

        float avgNR = 0.25f * (nrPosA + nrNegA + nrPosB + nrNegB);
        float conc = (localInnerR - avgNR) / MathF.Max(1.0f, sMeters * 0.45f);
        float inwardElev01 = Math.Clamp((config.InnerRadius - localInnerR) / MathF.Max(20.0f, config.ReliefAmplitude * 1.4f), 0.0f, 1.0f);
        float canyonShelterBoost = canyonCarve01 > 0.25f ? (canyonCarve01 - 0.25f) * 0.42f : 0.0f;
        float colShelter01 = Math.Clamp(
            0.50f + (conc * 0.42f) + canyonShelterBoost - (inwardElev01 * 0.34f) - (colSlope01 * 0.16f),
            0.05f,
            0.98f);

        float scaleFreq = config.InnerRadius >= 1500.0f ? MathF.Sqrt(config.InnerRadius / 420.0f) : 1.0f;
        float regionalMoist = DeterministicNoise3D.OctaveNoise3D(
            moistureSeed ^ 0x94D049BB133111EBUL,
            dir.X * (3.2f * scaleFreq),
            dir.Y * (3.2f * scaleFreq),
            dir.Z * (3.2f * scaleFreq),
            octaves: 3,
            persistence: 0.5f,
            lacunarity: 2.0f);
        float colMoisture01 = Math.Clamp(
            (biomeMoisture01 * 0.52f) +
            (0.28f + (regionalMoist * 0.30f)) +
            ((colShelter01 - 0.5f) * 0.22f) +
            (canyonShelterBoost * 0.24f) +
            (watershedFlow01 * 0.16f) -
            (inwardElev01 * 0.16f),
            0.06f,
            0.98f);

        float standNoise = DeterministicNoise3D.OctaveNoise3D(
            moistureSeed ^ 0xD6E8FEB86659FD93UL,
            dir.X * (4.1f * scaleFreq),
            dir.Y * (4.1f * scaleFreq),
            dir.Z * (4.1f * scaleFreq),
            octaves: 3,
            persistence: 0.52f,
            lacunarity: 2.05f);
        float forestStand01 = Math.Clamp(0.50f + (standNoise * 0.82f) + (canyonShelterBoost * 0.25f), 0.0f, 1.0f);

        float biomeFertilityScale = biome switch
        {
            HollowBiomeKind.EmeraldJungle => 1.18f,
            HollowBiomeKind.RedwoodHighlands => 1.12f,
            HollowBiomeKind.AmethystCrystalGrove => 0.92f,
            HollowBiomeKind.AlpinePeaks => 0.72f,
            HollowBiomeKind.SunlitMesa => 0.48f,
            HollowBiomeKind.VolcanicBasalt => 0.42f,
            _ => 0.85f
        };
        float slopeRetention = Math.Clamp(1.0f - (colSlope01 * 0.72f), 0.15f, 1.0f);
        float altitudeFactor = Math.Clamp(1.0f - (inwardElev01 * 0.48f) - (mountainUplift01 * 0.18f), 0.25f, 1.0f);
        float rawFertility = ((colMoisture01 * 0.48f) + (colShelter01 * 0.30f) + (forestStand01 * 0.22f)) * biomeFertilityScale * slopeRetention * altitudeFactor;
        if (temperature01 > 0.78f && colMoisture01 < 0.35f)
        {
            rawFertility *= 0.65f;
        }
        float fertility01 = Math.Clamp(rawFertility, 0.04f, 0.98f);

        col = new CubeSphereColumnField
        {
            LocalInnerRadius = localInnerR,
            MacroProvince01 = macroProvince01,
            MountainUplift01 = mountainUplift01,
            CanyonCarve01 = canyonCarve01,
            FluvialIncision01 = fluvialIncision01,
            TalusApron01 = talusApron01,
            OceanBasin01 = oceanBasin01,
            OceanDepth01 = oceanDepth01,
            InlandLake01 = inlandLake01,
            LakeDepth01 = lakeDepth01,
            RockHardness01 = rockHardness01,
            WatershedFlow01 = watershedFlow01,
            CoastalRock01 = coastalRock01,
            Moisture01 = colMoisture01,
            Fertility01 = fertility01,
            Slope01 = colSlope01,
            Shelter01 = colShelter01,
            ForestStand01 = forestStand01,
            BiomeMoisture01 = biomeMoisture01,
            Temperature01 = temperature01,
            AridMesa01 = aridMesa01,
            MeanderVortex01 = meanderVortex01,
            BoulderPool01 = boulderPool01,
            Biome = biome,
            Province = province,
            Valid = 1
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateRidgedMultifractal3D(
        ulong seed,
        float x,
        float y,
        float z,
        int octaves = 4,
        float lacunarity = 2.08f,
        float gain = 0.52f)
    {
        float sum = 0.0f;
        float frequency = 1.0f;
        float amplitude = 0.5f;
        float weight = 1.0f;
        float norm = 0.0f;

        for (int i = 0; i < octaves; i++)
        {
            float n = DeterministicNoise3D.Noise3D(
                seed + ((ulong)i * 0x9E3779B97F4A7C15UL),
                x * frequency,
                y * frequency,
                z * frequency);
            float signal = 1.0f - MathF.Abs(n);
            signal *= signal;
            signal *= weight;
            weight = Math.Clamp(signal * 1.95f, 0.0f, 1.0f);
            sum += signal * amplitude;
            norm += amplitude;
            frequency *= lacunarity;
            amplitude *= gain;
        }

        return norm > 0.0f ? Math.Clamp(sum / norm, 0.0f, 1.0f) : 0.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleGeologyLatticeNode(
        ulong reliefSeed,
        float scaleFreq,
        Vector3 dir,
        out float elevation01,
        out float hardness01)
    {
        float macroFreq = 1.05f * scaleFreq;
        float prov = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x5555555555555555UL,
            dir.X * macroFreq,
            dir.Y * macroFreq,
            dir.Z * macroFreq,
            octaves: 2,
            persistence: 0.52f,
            lacunarity: 2.0f);
        float macro01 = Math.Clamp(0.50f + (prov * 0.85f), 0.0f, 1.0f);

        float oceanFreq = 1.08f * scaleFreq;
        float oceanRaw = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x3A8F1D9C2E7B4051UL,
            dir.X * oceanFreq,
            dir.Y * oceanFreq,
            dir.Z * oceanFreq,
            octaves: 2,
            persistence: 0.50f,
            lacunarity: 2.02f);
        float oceanT = Math.Clamp((oceanRaw - 0.105f) / 0.115f, 0.0f, 1.0f);

        float hardNoise = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x8F158014B29D4C3AUL,
            dir.X * (2.9f * scaleFreq),
            dir.Y * (2.9f * scaleFreq),
            dir.Z * (2.9f * scaleFreq),
            octaves: 2,
            persistence: 0.50f,
            lacunarity: 2.05f);
        hardness01 = Math.Clamp(0.52f + (hardNoise * 0.42f) + ((macro01 - 0.5f) * 0.28f), 0.15f, 1.0f);
        elevation01 = (macro01 * (0.78f + (0.36f * hardness01))) - (oceanT * 0.65f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SmoothMax(float a, float b, float k)
    {
        float h = Math.Clamp(0.5f + (0.5f * (b - a) / k), 0.0f, 1.0f);
        return a + ((b - a) * h) + (k * h * (1.0f - h));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateWeightedGeologyLattice(
        ulong reliefSeed,
        float scaleFreq,
        Vector3 warpedDir,
        float macroProvince01,
        float upliftBase,
        float mountainUplift01,
        float cirqueMask,
        float cirqueFlankBand,
        float canyonCarve01,
        float oceanBasin01,
        float spawnMask,
        out float rockHardness01,
        out float watershedFlow01,
        out float fluvialIncision01,
        out float talusApron01,
        out float coastalRock01,
        out float meanderVortex01,
        out float boulderPool01)
    {
        // Build orthonormal tangent basis on the sphere around warpedDir (zero +Y bias).
        float ax = MathF.Abs(warpedDir.X);
        float ay = MathF.Abs(warpedDir.Y);
        float az = MathF.Abs(warpedDir.Z);
        Vector3 seedAxis = (ax <= ay && ax <= az)
            ? Vector3.UnitX
            : (ay <= az ? Vector3.UnitY : Vector3.UnitZ);
        Vector3 tanU = Vector3.Normalize(Vector3.Cross(seedAxis, warpedDir));
        Vector3 tanV = Vector3.Cross(warpedDir, tanU);

        SampleGeologyLatticeNode(reliefSeed, scaleFreq, warpedDir, out float hCenter, out float hardCenter);
        float provFreq = 1.10f * scaleFreq;
        float provHardBias = DeterministicNoise3D.Noise3D(
            reliefSeed ^ 0x6C62272E07BB0142UL,
            warpedDir.X * provFreq,
            warpedDir.Y * provFreq,
            warpedDir.Z * provFreq);
        rockHardness01 = Math.Clamp(hardCenter + (provHardBias * 0.22f), 0.15f, 1.0f);

        // 6-tap local hex lattice + 6-tap macro catchment lattice for real downslope watershed accumulation.
        float localStep = 0.030f / MathF.Max(0.5f, scaleFreq);
        float macroStep = 0.085f / MathF.Max(0.5f, scaleFreq);

        float upslopeContrib = 0.0f;
        float macroContrib = 0.0f;
        float maxUpslopeDiff = 0.0f;
        float maxDownslopeDiff = 0.0f;
        Vector3 upslopeGrad = Vector3.Zero;

        const float cos60 = 0.5f;
        const float sin60 = 0.8660254f;
        for (int k = 0; k < 6; k++)
        {
            (float cu, float cv) = k switch
            {
                0 => (1.0f, 0.0f),
                1 => (cos60, sin60),
                2 => (-cos60, sin60),
                3 => (-1.0f, 0.0f),
                4 => (-cos60, -sin60),
                _ => (cos60, -sin60)
            };
            Vector3 offsetTan = (tanU * cu) + (tanV * cv);

            Vector3 localDir = Vector3.Normalize(warpedDir + (offsetTan * localStep));
            SampleGeologyLatticeNode(reliefSeed, scaleFreq, localDir, out float hLocal, out _);
            float diffLocal = hLocal - hCenter;
            if (diffLocal > 0.0f)
            {
                upslopeContrib += diffLocal;
                if (diffLocal > maxUpslopeDiff)
                {
                    maxUpslopeDiff = diffLocal;
                }
            }
            else
            {
                float down = -diffLocal;
                if (down > maxDownslopeDiff)
                {
                    maxDownslopeDiff = down;
                }
            }
            upslopeGrad += offsetTan * diffLocal;

            Vector3 macroDir = Vector3.Normalize(warpedDir + (offsetTan * macroStep));
            SampleGeologyLatticeNode(reliefSeed, scaleFreq, macroDir, out float hMacro, out _);
            float diffMacro = hMacro - hCenter;
            if (diffMacro > 0.0f)
            {
                macroContrib += diffMacro;
            }
        }

        // Catchment convergence along valley thalwegs (ridges have ~0 inflow, valleys accumulate macro + local runoff).
        float localConvergence = Math.Clamp(upslopeContrib * 6.5f, 0.0f, 1.0f);
        float macroConvergence = Math.Clamp(macroContrib * 3.8f, 0.0f, 1.0f);
        float valleyThalweg = Math.Clamp((localConvergence * 0.45f) + (macroConvergence * 0.55f), 0.0f, 1.0f);

        // Downslope-advected fractal dendritic river network branching along valley floors.
        Vector3 downslopeTan = -upslopeGrad;
        float gradLenSq = downslopeTan.LengthSquared();
        Vector3 flowShift = gradLenSq > 1e-8f ? (downslopeTan / MathF.Sqrt(gradLenSq)) * 0.14f : Vector3.Zero;
        Vector3 flowDir = Vector3.Normalize(warpedDir + flowShift);

        float riverWarp = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x1F83D9ABFB41BD6BUL,
            flowDir.X * (2.35f * scaleFreq),
            flowDir.Y * (2.35f * scaleFreq),
            flowDir.Z * (2.35f * scaleFreq),
            octaves: 3,
            persistence: 0.50f,
            lacunarity: 2.05f);
        float riverDetail = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x5BE0CD19137E2179UL,
            flowDir.X * (4.85f * scaleFreq),
            flowDir.Y * (4.85f * scaleFreq),
            flowDir.Z * (4.85f * scaleFreq),
            octaves: 2,
            persistence: 0.48f,
            lacunarity: 2.10f);
        float riverTributary = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x8F4C2A19E37B5D01UL,
            flowDir.X * (9.40f * scaleFreq),
            flowDir.Y * (9.40f * scaleFreq),
            flowDir.Z * (9.40f * scaleFreq),
            octaves: 2,
            persistence: 0.46f,
            lacunarity: 2.10f);

        // Smooth C1 Gaussian dendritic filaments (zero V-cusp at channel thalweg, matching ContinuousBiomeBlender)
        float mainFilament = MathF.Exp(-(riverWarp * riverWarp) * 42.0f);
        float branchFilament = MathF.Exp(-(riverDetail * riverDetail) * 38.0f);
        float tribFilament = MathF.Exp(-(riverTributary * riverTributary) * 48.0f);
        float subBasin = SmoothStep(0.14f, 0.72f, valleyThalweg);
        float tributaryBranch = Math.Clamp((branchFilament * 0.74f) + (tribFilament * 0.32f * (0.25f + (0.75f * branchFilament))), 0.0f, 1.0f);
        float fractalRiverThread = Math.Clamp(SmoothMax(mainFilament, tributaryBranch * (0.35f + (0.65f * subBasin)), 0.12f), 0.0f, 1.0f);

        watershedFlow01 = Math.Clamp(
            ((valleyThalweg * 0.48f) + (fractalRiverThread * 0.72f * (0.42f + (0.58f * valleyThalweg)))) * (1.0f - (oceanBasin01 * 0.85f)),
            0.0f,
            1.0f);

        // Stream-power incision: I = K(hardness) * Q^m * S^n shaped with smoothstepped concave valley slopes
        float erodibility = 1.18f - (0.64f * rockHardness01);
        float slopeTerm = Math.Clamp(0.36f + (maxDownslopeDiff * 3.4f) + (macroProvince01 * 0.42f), 0.24f, 1.0f);
        float rawIncision = Math.Clamp(
            erodibility * MathF.Pow(watershedFlow01, 1.12f) * MathF.Pow(slopeTerm, 0.65f) * 1.65f * (1.0f - oceanBasin01) * spawnMask,
            0.0f,
            1.0f);
        fluvialIncision01 = SmoothStep(0.08f, 0.92f, rawIncision) * (1.0f - oceanBasin01) * spawnMask;

        // Colluvium talus / scree accumulation + gentle concave alluvial bank flaring along river valleys
        float reposeThreshold = 0.042f + (0.040f * rockHardness01);
        float latticeTalus = Math.Clamp((maxUpslopeDiff - reposeThreshold) * 8.5f, 0.0f, 1.0f) *
                             Math.Clamp(localConvergence * 1.4f, 0.25f, 1.0f);
        float cliffFootMask = upliftBase > 0.04f && upliftBase < 0.42f
            ? MathF.Sin(Math.Clamp((upliftBase - 0.04f) / 0.38f, 0.0f, 1.0f) * MathF.PI)
            : 0.0f;
        float cirqueFootMask = cirqueMask * cirqueFlankBand * (1.0f - cirqueMask) * 2.4f;
        float canyonFootMask = canyonCarve01 > 0.16f && canyonCarve01 < 0.50f
            ? MathF.Sin(Math.Clamp((canyonCarve01 - 0.16f) / 0.34f, 0.0f, 1.0f) * MathF.PI) * 0.85f
            : 0.0f;
        float fluvialBankTalus = fluvialIncision01 > 0.16f && fluvialIncision01 < 0.72f && canyonCarve01 < 0.22f
            ? MathF.Sin(Math.Clamp((fluvialIncision01 - 0.16f) / 0.56f, 0.0f, 1.0f) * MathF.PI) * 0.32f
            : 0.0f;
        float combinedTalus = MathF.Max(MathF.Max(latticeTalus, cliffFootMask), MathF.Max(cirqueFootMask, MathF.Max(canyonFootMask, fluvialBankTalus)));
        talusApron01 = Math.Clamp(combinedTalus * (1.0f - oceanBasin01) * spawnMask, 0.0f, 1.0f);

        // Coastal rock-vs-dirt gradient: hard rock + steep wave-cut slope -> rocky headlands; soft rock + river delta -> dirt/sand.
        float steepCoast = Math.Clamp((MathF.Max(maxDownslopeDiff, maxUpslopeDiff) - 0.03f) * 4.2f, 0.0f, 1.0f);
        coastalRock01 = Math.Clamp(
            (MathF.Max(0.0f, rockHardness01 - 0.22f) * 0.68f) + (steepCoast * 0.44f) + (mountainUplift01 * 0.24f) - (watershedFlow01 * 0.35f),
            0.0f,
            1.0f);

        // 2,000-Year Schauberger Fluvial Geomorphology:
        // 1) Helicoidal meander vortex asymmetry (-1 = inner point-bar deposition, +1 = outer-bend vortex scour).
        float vortexPhase = DeterministicNoise3D.Noise3D(
            reliefSeed ^ 0x5CA8B316E4F20193UL,
            flowDir.X * (6.20f * scaleFreq),
            flowDir.Y * (6.20f * scaleFreq),
            flowDir.Z * (6.20f * scaleFreq));
        float signedBend = MathF.Sin((riverWarp * 9.5f) + (vortexPhase * 2.4f));
        float channelBand = SmoothStep(0.28f, 0.85f, watershedFlow01) * (1.0f - oceanBasin01) * spawnMask;
        meanderVortex01 = Math.Clamp(signedBend * channelBand, -1.0f, 1.0f);

        // 2) Boulder turbulence plunge pools downstream of resistant rock ribs along active rivers.
        float boulderRibNoise = DeterministicNoise3D.Noise3D(
            reliefSeed ^ 0xB01D3470019E3779UL,
            flowDir.X * (15.5f * scaleFreq),
            flowDir.Y * (15.5f * scaleFreq),
            flowDir.Z * (15.5f * scaleFreq));
        float poolBand = Math.Clamp((boulderRibNoise - 0.12f) / 0.42f, 0.0f, 1.0f);
        boulderPool01 = Math.Clamp(
            poolBand * poolBand * SmoothStep(0.32f, 0.88f, watershedFlow01) * (0.45f + (0.55f * rockHardness01)) * (1.0f - oceanBasin01) * spawnMask,
            0.0f,
            1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateTectonicRelief(
        ulong reliefSeed,
        float innerRadius,
        Vector3 radialDir,
        out float macroProvince01,
        out float mountainUplift01,
        out float canyonCarve01,
        out float fluvialIncision01,
        out float talusApron01,
        out float oceanBasin01,
        out float oceanDepth01,
        out float inlandLake01,
        out float lakeDepth01,
        out Vector3 warpedDir,
        out float spawnMask,
        out float rockHardness01,
        out float watershedFlow01,
        out float coastalRock01,
        out float meanderVortex01,
        out float boulderPool01)
    {
        // Distance-based 28m flat spawn clearing around cardinal spawn axes (-Y/+Y/±X),
        // smoothly transitioning via C2 quintic smootherstep over 28m..208m so the clearing and 96m planner disc stay
        // smooth while dramatic epic mountain ranges, valleys, and lakes/oceans tower right outside!
        float cardinalClear = MathF.Max(
            MathF.Abs(radialDir.Y),
            MathF.Abs(radialDir.X));
        float spawnArcMeters = innerRadius * MathF.Sqrt(MathF.Max(0.0f, 1.0f - (cardinalClear * cardinalClear)));
        float spawnT = Math.Clamp((spawnArcMeters - 28.0f) / 180.0f, 0.0f, 1.0f);
        spawnMask = spawnT * spawnT * spawnT * ((spawnT * ((spawnT * 6.0f) - 15.0f)) + 10.0f);

        float scaleFreq = innerRadius >= 1500.0f ? MathF.Sqrt(innerRadius / 420.0f) : 1.0f;

        // Low-frequency domain warp turns uniform noise into sweeping tectonic belts and curved valleys.
        float warpFreq = 1.25f * scaleFreq;
        float wx = DeterministicNoise3D.Noise3D(reliefSeed ^ 0x1337BEEF42420001UL, radialDir.X * warpFreq, radialDir.Y * warpFreq, radialDir.Z * warpFreq);
        float wy = DeterministicNoise3D.Noise3D(reliefSeed ^ 0x1337BEEF42420002UL, radialDir.X * warpFreq, radialDir.Y * warpFreq, radialDir.Z * warpFreq);
        float wz = DeterministicNoise3D.Noise3D(reliefSeed ^ 0x1337BEEF42420003UL, radialDir.X * warpFreq, radialDir.Y * warpFreq, radialDir.Z * warpFreq);
        warpedDir = Vector3.Normalize(radialDir + (new Vector3(wx, wy, wz) * 0.22f));

        // Macro tectonic province: 0..0.28 plains/basins, 0.28..0.48 smooth rolling hills (limited subset),
        // 0.48..0.64 rugged escarpments/plateaus, 0.64..1.00 wide mountain massifs.
        float macroFreq = 1.05f * scaleFreq;
        float rawProv = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x5555555555555555UL,
            warpedDir.X * macroFreq,
            warpedDir.Y * macroFreq,
            warpedDir.Z * macroFreq,
            octaves: 3,
            persistence: 0.52f,
            lacunarity: 2.0f);
        macroProvince01 = Math.Clamp(0.50f + (rawProv * 0.85f), 0.0f, 1.0f);

        // Bimodal oceanic crust basins (~28-35% of sphere): domain-warped oceanic plates with shelf -> continental slope -> abyssal floor.
        float oceanWarpFreq = 1.55f * scaleFreq;
        float owx = DeterministicNoise3D.Noise3D(reliefSeed ^ 0xA1B2C3D4E5F60718UL, warpedDir.X * oceanWarpFreq, warpedDir.Y * oceanWarpFreq, warpedDir.Z * oceanWarpFreq);
        float owy = DeterministicNoise3D.Noise3D(reliefSeed ^ 0xB2C3D4E5F6071829UL, warpedDir.X * oceanWarpFreq, warpedDir.Y * oceanWarpFreq, warpedDir.Z * oceanWarpFreq);
        float owz = DeterministicNoise3D.Noise3D(reliefSeed ^ 0xC3D4E5F60718293AUL, warpedDir.X * oceanWarpFreq, warpedDir.Y * oceanWarpFreq, warpedDir.Z * oceanWarpFreq);
        Vector3 oceanDir = Vector3.Normalize(warpedDir + (new Vector3(owx, owy, owz) * 0.18f));
        float oceanFreq = 1.08f * scaleFreq;
        float oceanRaw = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x3A8F1D9C2E7B4051UL,
            oceanDir.X * oceanFreq,
            oceanDir.Y * oceanFreq,
            oceanDir.Z * oceanFreq,
            octaves: 3,
            persistence: 0.50f,
            lacunarity: 2.02f);
        float oceanT = Math.Clamp((oceanRaw - 0.105f) / 0.115f, 0.0f, 1.0f);
        oceanBasin01 = oceanT * spawnMask;
        float abyssRaw = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed ^ 0x71D34E89B5A2C103UL,
            oceanDir.X * (2.5f * scaleFreq),
            oceanDir.Y * (2.5f * scaleFreq),
            oceanDir.Z * (2.5f * scaleFreq),
            octaves: 2,
            persistence: 0.50f,
            lacunarity: 2.0f);
        oceanDepth01 = Math.Clamp(0.50f + (abyssRaw * 0.75f), 0.0f, 1.0f);

        // Epic mountain uplift: broad S-curve foothills + sharp 4-octave Ridged Multifractal crests,
        // sharpened multi-octave (1 - |noise|) knife-edge arêtes, and glacial cirque amphitheater headwall carving.
        float upliftBase = Math.Clamp((macroProvince01 - 0.50f) / 0.50f, 0.0f, 1.0f);
        float gradualApron = upliftBase * upliftBase * (3.0f - (2.0f * upliftBase));
        float ridgeFreq = 1.95f * scaleFreq;
        float ridged = EvaluateRidgedMultifractal3D(
            reliefSeed ^ 0x243F6A8885A308D3UL,
            warpedDir.X * ridgeFreq,
            warpedDir.Y * ridgeFreq,
            warpedDir.Z * ridgeFreq,
            octaves: 4,
            lacunarity: 2.08f,
            gain: 0.52f);
        float arete = EvaluateKnifeEdgeArete3D(
            reliefSeed ^ 0xA24BAED4963EE407UL,
            warpedDir.X * (2.65f * scaleFreq),
            warpedDir.Y * (2.65f * scaleFreq),
            warpedDir.Z * (2.65f * scaleFreq));
        float areteT = Math.Clamp((upliftBase - 0.22f) / 0.48f, 0.0f, 1.0f);
        float areteBlend = areteT * areteT * (3.0f - (2.0f * areteT)) * 0.42f;
        float combinedRidge = (ridged * (1.0f - areteBlend)) + (arete * areteBlend);

        float oceanUpliftDamp = 1.0f - Math.Clamp(oceanBasin01 * 2.4f, 0.0f, 1.0f);
        float rawUplift = Math.Clamp(gradualApron * (0.32f + (0.68f * combinedRidge)) * oceanUpliftDamp * spawnMask, 0.0f, 1.0f);

        // Glacial cirque amphitheater carving into upper-mid alpine massif flanks (steep arcuate headwall + tarn floor)
        float cirqueMask = 0.0f;
        float cirqueFlankBand = 0.0f;
        if (rawUplift > 0.28f && rawUplift < 0.92f)
        {
            float cirqueFreq = 4.10f * scaleFreq;
            float cirqueNoise = DeterministicNoise3D.OctaveNoise3D(
                reliefSeed ^ 0xC17C0E5A7B913D2FUL,
                warpedDir.X * cirqueFreq,
                warpedDir.Y * cirqueFreq,
                warpedDir.Z * cirqueFreq,
                octaves: 2,
                persistence: 0.48f,
                lacunarity: 2.05f);
            if (cirqueNoise > 0.14f)
            {
                float ct = Math.Clamp((cirqueNoise - 0.14f) / 0.34f, 0.0f, 1.0f);
                cirqueMask = ct * ct * (3.0f - (2.0f * ct));
                cirqueFlankBand = MathF.Sin(Math.Clamp((rawUplift - 0.28f) / 0.64f, 0.0f, 1.0f) * MathF.PI);
            }
        }
        float cirqueCarve = cirqueMask * cirqueFlankBand * 0.19f;
        mountainUplift01 = Math.Clamp(rawUplift - cirqueCarve, 0.0f, 1.0f);

        // Seed-unique inland lakes: multi-scale domain-warped basins (+18m to +52m deep) on continental land.
        ulong lakeSeed = reliefSeed ^ 0x9E3779B97F4A7C15UL;
        Vector3 lakePhase = new(
            ((lakeSeed & 0xFFFFUL) / 65535.0f) * 17.3f,
            (((lakeSeed >> 16) & 0xFFFFUL) / 65535.0f) * 17.3f,
            (((lakeSeed >> 32) & 0xFFFFUL) / 65535.0f) * 17.3f);
        float lakeWarpFreq = 2.55f * scaleFreq;
        Vector3 lakeWarp = new(
            DeterministicNoise3D.Noise3D(lakeSeed ^ 0x1111222233334444UL, (warpedDir.X * lakeWarpFreq) + lakePhase.X, (warpedDir.Y * lakeWarpFreq) + lakePhase.Y, (warpedDir.Z * lakeWarpFreq) + lakePhase.Z),
            DeterministicNoise3D.Noise3D(lakeSeed ^ 0x5555666677778888UL, (warpedDir.X * lakeWarpFreq) + lakePhase.X, (warpedDir.Y * lakeWarpFreq) + lakePhase.Y, (warpedDir.Z * lakeWarpFreq) + lakePhase.Z),
            DeterministicNoise3D.Noise3D(lakeSeed ^ 0x9999AAAABBBBCCCCUL, (warpedDir.X * lakeWarpFreq) + lakePhase.X, (warpedDir.Y * lakeWarpFreq) + lakePhase.Y, (warpedDir.Z * lakeWarpFreq) + lakePhase.Z));
        Vector3 lakeDir = Vector3.Normalize(warpedDir + (lakeWarp * 0.24f));
        float lakeFreq = 2.35f * scaleFreq;
        float lakeRaw = DeterministicNoise3D.OctaveNoise3D(
            lakeSeed ^ 0xD4E5F60718293A4BUL,
            (lakeDir.X * lakeFreq) + lakePhase.X,
            (lakeDir.Y * lakeFreq) + lakePhase.Y,
            (lakeDir.Z * lakeFreq) + lakePhase.Z,
            octaves: 3,
            persistence: 0.52f,
            lacunarity: 2.08f);
        float lakeAllowed = (1.0f - Math.Clamp(oceanBasin01 * 4.0f, 0.0f, 1.0f)) *
                            Math.Clamp((0.52f - mountainUplift01) / 0.25f, 0.0f, 1.0f);
        float lakeT = Math.Clamp((lakeRaw - 0.25f) / 0.16f, 0.0f, 1.0f);
        inlandLake01 = (lakeT * lakeT * (3.0f - (2.0f * lakeT))) * lakeAllowed * spawnMask;
        float lakeDepthNoise = DeterministicNoise3D.Noise3D(
            lakeSeed ^ 0xF0E1D2C3B4A59687UL,
            (lakeDir.X * (1.45f * scaleFreq)) + lakePhase.X,
            (lakeDir.Y * (1.45f * scaleFreq)) + lakePhase.Y,
            (lakeDir.Z * (1.45f * scaleFreq)) + lakePhase.Z);
        lakeDepth01 = Math.Clamp(0.50f + (lakeDepthNoise * 0.72f), 0.0f, 1.0f);

        // Suppress mountain peaks right inside inland lake bowls so lakes always carve crisp basins.
        mountainUplift01 *= (1.0f - inlandLake01);

        // Giant twisty-turvy canyons: 2-stage curl advection warps meandering canyon channels into steep stepped gorges.
        float twistFreq1 = 1.30f * scaleFreq;
        Vector3 twistAdv1 = new(
            DeterministicNoise3D.Noise3D(reliefSeed ^ 0x6A09E667F3BCC909UL, warpedDir.X * twistFreq1, warpedDir.Y * twistFreq1, warpedDir.Z * twistFreq1),
            DeterministicNoise3D.Noise3D(reliefSeed ^ 0xBB67AE8584CAA73BUL, warpedDir.X * twistFreq1, warpedDir.Y * twistFreq1, warpedDir.Z * twistFreq1),
            DeterministicNoise3D.Noise3D(reliefSeed ^ 0x3C6EF372FE94F82AUL, warpedDir.X * twistFreq1, warpedDir.Y * twistFreq1, warpedDir.Z * twistFreq1));
        Vector3 twistCurl1 = Vector3.Cross(warpedDir, twistAdv1);
        float twistFreq2 = 3.10f * scaleFreq;
        Vector3 twistAdv2 = new(
            DeterministicNoise3D.Noise3D(reliefSeed ^ 0xA54FF53A5F1D36F1UL, warpedDir.X * twistFreq2, warpedDir.Y * twistFreq2, warpedDir.Z * twistFreq2),
            DeterministicNoise3D.Noise3D(reliefSeed ^ 0x510E527FADE682D1UL, warpedDir.X * twistFreq2, warpedDir.Y * twistFreq2, warpedDir.Z * twistFreq2),
            DeterministicNoise3D.Noise3D(reliefSeed ^ 0x9B05688C2B3E6C1FUL, warpedDir.X * twistFreq2, warpedDir.Y * twistFreq2, warpedDir.Z * twistFreq2));
        Vector3 twistCurl2 = Vector3.Cross(warpedDir, twistAdv2);
        Vector3 canyonDir = Vector3.Normalize(warpedDir + (twistCurl1 * 0.24f) + (twistCurl2 * 0.09f));

        float beltFreq = 1.35f * scaleFreq;
        float canyonBelt = DeterministicNoise3D.Noise3D(
            reliefSeed ^ 0x7F4A7C159E3779B9UL,
            warpedDir.X * beltFreq,
            warpedDir.Y * beltFreq,
            warpedDir.Z * beltFreq);
        canyonCarve01 = 0.0f;
        if (canyonBelt > 0.02f)
        {
            float canyonFreq = 2.45f * scaleFreq;
            float chan = MathF.Abs(DeterministicNoise3D.Noise3D(
                reliefSeed ^ 0x9FB21C651E98DF25UL,
                canyonDir.X * canyonFreq,
                canyonDir.Y * canyonFreq,
                canyonDir.Z * canyonFreq));
            if (chan < 0.125f)
            {
                float t = 1.0f - (chan / 0.125f);
                // Stepped high-verticality gorge profile with natural mid-wall ledges at ~47% depth
                float steppedProfile = t < 0.45f
                    ? (t / 0.45f) * 0.44f
                    : (t < 0.62f ? 0.44f + (((t - 0.45f) / 0.17f) * 0.06f) : 0.50f + (((t - 0.62f) / 0.38f) * 0.50f));
                float beltStrength = Math.Clamp((canyonBelt - 0.02f) / 0.42f, 0.0f, 1.0f);
                canyonCarve01 = steppedProfile * beltStrength * (1.0f - oceanBasin01) * spawnMask;
            }
        }

        // Weighted geology lattice (rock hardness, uplift, watershed flow, colluvium talus, coastal gradient, Schauberger vortex/pools).
        EvaluateWeightedGeologyLattice(
            reliefSeed,
            scaleFreq,
            warpedDir,
            macroProvince01,
            upliftBase,
            mountainUplift01,
            cirqueMask,
            cirqueFlankBand,
            canyonCarve01,
            oceanBasin01,
            spawnMask,
            out rockHardness01,
            out watershedFlow01,
            out fluvialIncision01,
            out talusApron01,
            out coastalRock01,
            out meanderVortex01,
            out boulderPool01);

        // Hard resistant lithology preserves taller mountain ranges while soft strata erode into winding valleys.
        mountainUplift01 = Math.Clamp(mountainUplift01 * (0.86f + (0.28f * rockHardness01)), 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateMountainRange01(ulong reliefSeed, Vector3 radialDir, float freqScale = 1.0f)
    {
        float innerApprox = freqScale > 1.05f ? 420.0f * (freqScale * freqScale) : 420.0f;
        EvaluateTectonicRelief(reliefSeed, innerApprox, radialDir, out _, out float mountainUplift01, out _, out _, out _, out _, out _, out _, out _, out _, out _, out _, out _, out _, out _, out _);
        return mountainUplift01;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateAridMesaFactor01(
        HollowBiomeKind biome,
        float biomeMoisture01,
        float temperature01,
        float mountainUplift01,
        float oceanBasin01,
        float inlandLake01,
        float spawnMask)
    {
        float baseArid = biome == HollowBiomeKind.SunlitMesa
            ? SmoothStep(0.63f, 0.68f, temperature01) * SmoothStep(0.46f, 0.40f, biomeMoisture01)
            : 0.0f;
        float reliefAllow = Math.Clamp(1.0f - (mountainUplift01 * 2.2f), 0.0f, 1.0f) *
                            Math.Clamp(1.0f - (oceanBasin01 * 4.5f), 0.0f, 1.0f) *
                            Math.Clamp(1.0f - (inlandLake01 * 3.0f), 0.0f, 1.0f);
        return Math.Clamp(baseArid * reliefAllow * spawnMask, 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateLocalInnerRadiusCore(in HollowSphereConfig config, ulong reliefSeed, Vector3 radialDir) =>
        EvaluateLocalInnerRadiusCore(in config, reliefSeed, radialDir, out _);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateLocalInnerRadiusCore(
        in HollowSphereConfig config,
        ulong reliefSeed,
        Vector3 radialDir,
        out float macroProvince01)
    {
        if (config.ReliefAmplitude <= 0.0f)
        {
            macroProvince01 = 0.5f;
            return config.InnerRadius;
        }

        if (config.InnerRadius >= 100.0f)
        {
            EvaluateTectonicRelief(
                reliefSeed,
                config.InnerRadius,
                radialDir,
                out macroProvince01,
                out float mountainUplift01,
                out float canyonCarve01,
                out float fluvialIncision01,
                out float talusApron01,
                out float oceanBasin01,
                out float oceanDepth01,
                out float inlandLake01,
                out float lakeDepth01,
                out Vector3 warpedDir,
                out float spawnMask,
                out _,
                out float watershedFlow01,
                out _,
                out float meanderVortex01,
                out float boulderPool01);

            GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);
            HollowGeologicalProvince geoProvince = EvaluateGeologicalProvinceCore(reliefSeed, config.InnerRadius, radialDir);
            HollowBiomeKind biome = EvaluateBiomeFromRelief(
                in config,
                in seeds,
                radialDir,
                mountainUplift01,
                canyonCarve01,
                fluvialIncision01,
                geoProvince,
                out float biomeMoisture01,
                out float temperature01);
            float aridMesa01 = EvaluateAridMesaFactor01(
                biome,
                biomeMoisture01,
                temperature01,
                mountainUplift01,
                oceanBasin01,
                inlandLake01,
                spawnMask);

            return EvaluateLocalInnerRadiusFromRelief(
                in config,
                reliefSeed,
                radialDir,
                geoProvince,
                macroProvince01,
                mountainUplift01,
                canyonCarve01,
                fluvialIncision01,
                talusApron01,
                oceanBasin01,
                oceanDepth01,
                inlandLake01,
                lakeDepth01,
                warpedDir,
                spawnMask,
                aridMesa01,
                watershedFlow01,
                meanderVortex01,
                boulderPool01);
        }

        macroProvince01 = 0.5f;
        float f = config.ReliefFrequency;
        float n = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed,
            radialDir.X * f,
            radialDir.Y * f,
            radialDir.Z * f,
            octaves: 4,
            persistence: 0.5f,
            lacunarity: 2.0f);

        float compactLocalR = config.InnerRadius + (n * config.ReliefAmplitude);
        float compactMin = MathF.Max(4.0f, config.InnerRadius - (config.ReliefAmplitude * 1.65f));
        float compactMax = config.OuterRadius - MathF.Max(3.5f, config.BedrockLayerThickness + 1.0f);
        return Math.Clamp(compactLocalR, compactMin, compactMax);
    }

    private static float EvaluateLocalInnerRadiusFromRelief(
        in HollowSphereConfig config,
        ulong reliefSeed,
        Vector3 radialDir,
        HollowGeologicalProvince geoProvince,
        float macroProvince01,
        float mountainUplift01,
        float canyonCarve01,
        float fluvialIncision01,
        float talusApron01,
        float oceanBasin01,
        float oceanDepth01,
        float inlandLake01,
        float lakeDepth01,
        Vector3 warpedDir,
        float spawnMask,
        float aridMesa01,
        float watershedFlow01,
        float meanderVortex01,
        float boulderPool01)
    {

            float scaleFreq = config.InnerRadius >= 1500.0f ? MathF.Sqrt(config.InnerRadius / 420.0f) : 1.0f;
            float hillFreq = 2.85f * scaleFreq;
            float hillNoise = DeterministicNoise3D.OctaveNoise3D(
                reliefSeed,
                warpedDir.X * hillFreq,
                warpedDir.Y * hillFreq,
                warpedDir.Z * hillFreq,
                octaves: 3,
                persistence: 0.48f,
                lacunarity: 2.0f);

            // Damp hill undulation across lowland plains AND restrict smooth rolling hills to ~20% subset
            // (0.28..0.48), keeping escarpments, jagged crags, and canyonlands crisp.
            float plainFlatten = Math.Clamp((0.28f - macroProvince01) / 0.28f, 0.0f, 1.0f);
            bool inRollingHillBand = macroProvince01 >= 0.28f && macroProvince01 <= 0.48f;
            float hillWeight = inRollingHillBand ? 1.0f : (1.0f - (plainFlatten * 0.82f)) * 0.72f;
            float hillOffset = hillNoise * (config.ReliefAmplitude * 0.28f) * hillWeight;

            // High-frequency crag & escarpment sharpness outside rolling hills
            float detailFreq = MathF.Max(config.ReliefFrequency * 0.65f, 5.8f * scaleFreq);
            float detailNoise = DeterministicNoise3D.OctaveNoise3D(
                reliefSeed ^ 0xA24BAED4963EE407UL,
                warpedDir.X * detailFreq,
                warpedDir.Y * detailFreq,
                warpedDir.Z * detailFreq,
                octaves: 3,
                persistence: 0.50f,
                lacunarity: 2.05f);
            float cragBoost = geoProvince == HollowGeologicalProvince.KarstEscarpment || geoProvince == HollowGeologicalProvince.PlutonicAlpineMassif
                ? (1.0f - MathF.Abs(detailNoise)) * (config.ReliefAmplitude * 0.14f) * (inRollingHillBand ? 0.2f : 1.0f)
                : 0.0f;
            float detailOffset = (detailNoise * (config.ReliefAmplitude * 0.11f) * hillWeight) - cragBoost;

            // Sharp karst escarpment benching vs smooth rolling hills
            float terraceStepMeters = Math.Clamp(config.ReliefAmplitude * 0.12f, 4.5f, 18.0f);
            float baseOffset = (hillOffset + detailOffset) * spawnMask;
            float tierScaled = baseOffset / terraceStepMeters;
            float tierFloor = MathF.Floor(tierScaled);
            float tierFrac = tierScaled - tierFloor;
            float riserT = Math.Clamp((tierFrac - 0.72f) / 0.28f, 0.0f, 1.0f);
            float smoothRiser = riserT * riserT * (3.0f - (2.0f * riserT));
            float terracedOffset = (tierFloor + smoothRiser) * terraceStepMeters;
            float terraceBlend = geoProvince == HollowGeologicalProvince.KarstEscarpment
                ? 0.58f
                : (inRollingHillBand ? 0.15f : 0.30f * hillWeight);
            float oceanAndLakeDamp = (1.0f - Math.Clamp(oceanBasin01 * 2.5f, 0.0f, 1.0f)) *
                                     (1.0f - Math.Clamp(inlandLake01 * 1.35f, 0.0f, 1.0f));
            float shapedHillOffset = ((baseOffset * (1.0f - terraceBlend)) + (terracedOffset * terraceBlend)) * oceanAndLakeDamp;

            // Bimodal oceanic crust depression (+60m to +115m on 10km/20km, +60m to +92m on 420m)
            // with a gentle coastal beach shelf (0..+6m) before plunging down the continental slope.
            float oceanCarve = 0.0f;
            if (oceanBasin01 > 0.0f)
            {
                float maxAbyss = config.InnerRadius >= 1500.0f ? 115.0f : 92.0f;
                float targetAbyss = 60.0f + (oceanDepth01 * (maxAbyss - 60.0f));
                if (oceanBasin01 < 0.14f)
                {
                    float shelfT = oceanBasin01 / 0.14f;
                    oceanCarve = shelfT * shelfT * 6.0f;
                }
                else if (oceanBasin01 < 0.36f)
                {
                    float slopeT = (oceanBasin01 - 0.14f) / 0.22f;
                    float smoothSlope = slopeT * slopeT * (3.0f - (2.0f * slopeT));
                    oceanCarve = 6.0f + (smoothSlope * 54.0f);
                }
                else
                {
                    float abyssT = (oceanBasin01 - 0.36f) / 0.64f;
                    float smoothAbyss = abyssT * abyssT * (3.0f - (2.0f * abyssT));
                    oceanCarve = 60.0f + (smoothAbyss * (targetAbyss - 60.0f));
                }
            }

            // Seed-unique inland lake basins (+18m to +52m deep below waterTableRadius)
            float lakeCarve = 0.0f;
            if (inlandLake01 > 0.0f)
            {
                float targetLakeDepth = 18.0f + (lakeDepth01 * 34.0f);
                lakeCarve = inlandLake01 * targetLakeDepth;
            }

            // Broad lowland basins when macroProvince01 dips below 0.26
            float basinCarve = 0.0f;
            if (macroProvince01 < 0.26f)
            {
                float bt = (0.26f - macroProvince01) / 0.26f;
                basinCarve = bt * bt * (config.InnerRadius >= 1500.0f ? 8.5f : 4.2f) * spawnMask * oceanAndLakeDamp;
            }

            // Giant twisty-turvy canyons with high verticality and stepped cliff walls
            float provinceCanyonMult = geoProvince == HollowGeologicalProvince.KarstEscarpment ? 1.25f : 1.0f;
            float canyonDepth = (config.InnerRadius >= 1500.0f ? 105.0f : 42.0f) * provinceCanyonMult;
            float canyonOffset = canyonCarve01 * canyonDepth;

            // Stream-power fluvial valley incision + 2,000-year Schauberger meander vortex scouring & boulder turbulence plunge pools
            float fluvialDepth = config.InnerRadius >= 1500.0f ? 26.0f : 11.0f;
            float channelMask = SmoothStep(0.32f, 0.65f, fluvialIncision01);
            float vortexDepth = (meanderVortex01 > 0.0f
                ? meanderVortex01 * (config.InnerRadius >= 1500.0f ? 3.2f : 1.8f)
                : meanderVortex01 * (config.InnerRadius >= 1500.0f ? 1.4f : 0.8f)) * channelMask;
            float poolDepth = boulderPool01 > 0.35f
                ? SmoothStep(0.35f, 0.92f, boulderPool01) * (config.InnerRadius >= 1500.0f ? 4.2f : 2.2f) * channelMask
                : 0.0f;
            float fluvialOffset = (fluvialIncision01 * fluvialDepth) + vortexDepth + poolDepth;

            // Arizona stepped mesas & flat-topped buttes in desert/arid biomes (SunlitMesa)
            float mesaPlateauLift = 0.0f;
            if (aridMesa01 > 0.05f && canyonCarve01 < 0.28f && fluvialIncision01 < 0.48f)
            {
                float mesaFreq = 5.4f * scaleFreq;
                float mesaNoise = DeterministicNoise3D.OctaveNoise3D(
                    reliefSeed ^ 0xA81207A94E5A0001UL,
                    warpedDir.X * mesaFreq,
                    warpedDir.Y * mesaFreq,
                    warpedDir.Z * mesaFreq,
                    octaves: 2,
                    persistence: 0.50f,
                    lacunarity: 2.0f);
                float butteNoise = DeterministicNoise3D.Noise3D(
                    reliefSeed ^ 0xB77E009911AA2233UL,
                    warpedDir.X * (13.5f * scaleFreq),
                    warpedDir.Y * (13.5f * scaleFreq),
                    warpedDir.Z * (13.5f * scaleFreq));

                // Broad stepped mesa tablelands with steep stepped sandstone risers
                float mesaPlateauT = SmoothStep(0.06f, 0.16f, mesaNoise);
                float mesaMidStepT = SmoothStep(0.16f, 0.24f, mesaNoise);
                float mesaTopStepT = SmoothStep(0.28f, 0.36f, mesaNoise);
                float mesaScaleH = config.InnerRadius >= 1500.0f ? 42.0f : 22.0f;
                float broadMesa = ((mesaPlateauT * 0.42f) + (mesaMidStepT * 0.34f) + (mesaTopStepT * 0.24f)) * mesaScaleH;

                // Isolated steep-walled flat-topped desert buttes rising from the mesa pediment
                float butteT = SmoothStep(0.32f, 0.42f, butteNoise);
                float butteCap = SmoothStep(0.42f, 0.50f, butteNoise);
                float butteScaleH = config.InnerRadius >= 1500.0f ? 32.0f : 16.0f;
                float butteLift = ((butteT * 0.65f) + (butteCap * 0.35f)) * butteScaleH;

                float riverClear = 1.0f - SmoothStep(0.18f, 0.52f, fluvialIncision01);
                float canyonClear = 1.0f - SmoothStep(0.10f, 0.32f, canyonCarve01);
                mesaPlateauLift = (broadMesa + (butteLift * (0.45f + (0.55f * mesaPlateauT)))) * aridMesa01 * riverClear * canyonClear;
            }

            // Epic ridged multifractal mountain massifs soaring -140m to -280m+ inward toward the Dragon Sun:
            // multi-octave (1 - |noise|) knife-edge arêtes, cliff strata terracing, and talus slope scree accumulation.
            float maxPeak = config.InnerRadius >= 8000.0f ? 380.0f : (config.InnerRadius >= 1500.0f ? 280.0f : 125.0f);
            float summitCrest = 0.0f;
            if (mountainUplift01 > 0.38f)
            {
                float crestSpine = EvaluateKnifeEdgeArete3D(
                    reliefSeed ^ 0x4B1D5E7F9A2C3011UL,
                    warpedDir.X * detailFreq,
                    warpedDir.Y * detailFreq,
                    warpedDir.Z * detailFreq);
                summitCrest = ((crestSpine * 0.72f) + (MathF.Max(0.0f, detailNoise) * 0.28f)) *
                              (mountainUplift01 - 0.38f) * 0.48f * maxPeak;
            }

            float rawMountainSpan = (mountainUplift01 * maxPeak) + summitCrest;
            if (mountainUplift01 > 0.22f && rawMountainSpan > 12.0f)
            {
                float alpineStrataStep = config.InnerRadius >= 1500.0f ? 14.0f : 6.5f;
                float strataScaled = rawMountainSpan / alpineStrataStep;
                float strataFloor = MathF.Floor(strataScaled);
                float strataFrac = strataScaled - strataFloor;
                float strataRiserT = Math.Clamp((strataFrac - 0.68f) / 0.32f, 0.0f, 1.0f);
                float strataSmooth = strataRiserT * strataRiserT * (3.0f - (2.0f * strataRiserT));
                float terracedMountain = (strataFloor + strataSmooth) * alpineStrataStep;
                float cliffWallBand = MathF.Sin(Math.Clamp((mountainUplift01 - 0.22f) / 0.68f, 0.0f, 1.0f) * MathF.PI);
                float strataBlend = cliffWallBand * (geoProvince == HollowGeologicalProvince.PlutonicAlpineMassif ? 0.28f : 0.20f);
                rawMountainSpan = (rawMountainSpan * (1.0f - strataBlend)) + (terracedMountain * strataBlend);
            }

            float talusLift = talusApron01 * (config.InnerRadius >= 1500.0f ? 16.5f : 7.0f);
            float mountainHeight = rawMountainSpan + talusLift;

            // Bimodal continental elevation lift keeps non-oceanic plains and rolling hills naturally dry above sea level
            // (with smooth coastal drop toward ocean & inland lake shorelines) while oceans and lakes plunge below waterTableRadius.
            float coastSlopeFade = Math.Clamp(1.0f - (oceanBasin01 * 5.0f), 0.0f, 1.0f) *
                                   Math.Clamp(1.0f - (inlandLake01 * 2.5f), 0.0f, 1.0f);
            float continentalLift = Math.Clamp(config.ReliefAmplitude * 0.075f, 3.5f, 24.0f) * coastSlopeFade * spawnMask;

            // Keep the 28m spawn clearing dry as a lush inland meadow (~14m above waterTableRadius) and smoothly transition outward
            float spawnDryLift = (1.0f - spawnMask) * -14.0f;
            float offset = spawnDryLift - continentalLift + shapedHillOffset + oceanCarve + lakeCarve + basinCarve + canyonOffset + fluvialOffset - mountainHeight - mesaPlateauLift;
            float localR = config.InnerRadius + offset;

            // Angle-of-repose slumping near water: smoothly relax steep unconsolidated shoreline/riverbank soil lips toward ~33 degrees
            float waterTableR = config.InnerRadius + 0.35f;
            float nearWaterDelta = localR - waterTableR;
            if (spawnMask > 0.01f && nearWaterDelta > -4.5f && nearWaterDelta < -0.5f && canyonCarve01 < 0.25f && mountainUplift01 < 0.28f && aridMesa01 < 0.30f)
            {
                float shoreWindow = SmoothStep(-4.5f, -2.5f, nearWaterDelta) * (1.0f - SmoothStep(-1.5f, -0.5f, nearWaterDelta));
                float bankRelax = shoreWindow * 0.28f;
                localR += bankRelax * (0.55f + (0.45f * (1.0f - MathF.Abs(meanderVortex01))));
            }

            // Gentle wind-swept coastal sand dune ripples (~0.8m-2.2m peak-to-trough) across [-4m..+6m] beach shelves.
            float beachDelta = localR - waterTableR;
            if (spawnMask > 0.001f && beachDelta > -4.0f && beachDelta < 6.0f)
            {
                float upperFade = Math.Clamp((beachDelta + 4.0f) / 1.6f, 0.0f, 1.0f);
                float lowerFade = Math.Clamp((6.0f - beachDelta) / 2.2f, 0.0f, 1.0f);
                float reliefDamp = (1.0f - Math.Clamp(mountainUplift01 * 3.0f, 0.0f, 1.0f)) *
                                   (1.0f - Math.Clamp(canyonCarve01 * 3.0f, 0.0f, 1.0f));
                float duneMask = upperFade * upperFade * (3.0f - (2.0f * upperFade)) *
                                 lowerFade * lowerFade * (3.0f - (2.0f * lowerFade)) *
                                 reliefDamp * spawnMask;

                if (duneMask > 0.001f)
                {
                    Vector3 surfMeters = radialDir * config.InnerRadius;
                    float duneWarp = DeterministicNoise3D.Noise3D(
                        reliefSeed ^ 0xD04E5A4D12345678UL,
                        surfMeters.X * 0.028f,
                        surfMeters.Y * 0.028f,
                        surfMeters.Z * 0.028f);
                    float windProj = (surfMeters.X * 0.78f) + (surfMeters.Y * 0.24f) + (surfMeters.Z * 0.58f);
                    float dunePhase = (windProj * 0.26f) + (duneWarp * 2.6f);
                    float asymmetricWave = MathF.Sin(dunePhase) + (0.28f * MathF.Sin((2.0f * dunePhase) - 0.65f));
                    float crossRipple = DeterministicNoise3D.Noise3D(
                        reliefSeed ^ 0xBADC0FFEE0DDF00DUL,
                        surfMeters.X * 0.075f,
                        surfMeters.Y * 0.075f,
                        surfMeters.Z * 0.075f);
                    float duneHeightScale = DeterministicNoise3D.Noise3D(
                        reliefSeed ^ 0x5A4D7E11D04E0001UL,
                        surfMeters.X * 0.018f,
                        surfMeters.Y * 0.018f,
                        surfMeters.Z * 0.018f);
                    float halfAmp = 0.75f + (0.35f * duneHeightScale);
                    float duneOffset = ((asymmetricWave * 0.78f) + (crossRipple * 0.22f)) * halfAmp * duneMask;
                    localR -= duneOffset;
                }
            }

            float maxInwardReach = MathF.Max(config.ReliefAmplitude * 1.15f, config.InnerRadius >= 1500.0f ? 360.0f : 155.0f);
            float minSafe = MathF.Max(4.0f, config.InnerRadius - maxInwardReach);
            float maxSafe = config.OuterRadius - MathF.Max(3.5f, config.BedrockLayerThickness + 1.0f);
            return Math.Clamp(localR, minSafe, maxSafe);
        }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateKnifeEdgeArete3D(ulong seed, float x, float y, float z)
    {
        float sum = 0.0f;
        float frequency = 1.0f;
        float amplitude = 0.55f;
        float norm = 0.0f;

        for (int i = 0; i < 3; i++)
        {
            float n = DeterministicNoise3D.Noise3D(
                seed + ((ulong)i * 0x517CC1B727220A95UL),
                x * frequency,
                y * frequency,
                z * frequency);
            float ridge = 1.0f - MathF.Abs(n);
            ridge *= ridge * ridge;
            sum += ridge * amplitude;
            norm += amplitude;
            frequency *= 2.12f;
            amplitude *= 0.48f;
        }

        return norm > 0.0f ? Math.Clamp(sum / norm, 0.0f, 1.0f) : 0.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateCaveEntranceArch(
        in HollowSphereConfig config,
        ulong reliefSeed,
        ulong cavernSeed,
        Vector3 dir,
        float localInnerRadius,
        float r,
        out float archCrownSdf,
        out float portalVoidSdf,
        out float shoulderReinforce01,
        out float entranceOpen01)
    {
        archCrownSdf = 100.0f;
        portalVoidSdf = -100.0f;
        shoulderReinforce01 = 0.0f;
        entranceOpen01 = 0.0f;

        if (config.InnerRadius < 100.0f || config.CavernThreshold <= 0.0f)
        {
            return;
        }

        float waterTableRadius = config.InnerRadius + 0.35f;
        if (localInnerRadius > waterTableRadius - 0.5f)
        {
            return;
        }

        float depthFromInner = r - localInnerRadius;
        if (depthFromInner < -14.0f || depthFromInner > 58.0f)
        {
            return;
        }

        float cardinalClear = MathF.Max(MathF.Abs(dir.Y), MathF.Abs(dir.X));
        float spawnArcMeters = config.InnerRadius * MathF.Sqrt(MathF.Max(0.0f, 1.0f - (cardinalClear * cardinalClear)));
        if (spawnArcMeters < 48.0f)
        {
            return;
        }

        // Continuous noise-gated cave entrance arch pockets targeting ~3% of dry land surface area.
        float angularFreq = Math.Clamp(config.InnerRadius / 24.0f, 18.0f, 420.0f);
        const float gateThreshold = 0.445f;
        float pocketNoise = DeterministicNoise3D.Noise3D(
            cavernSeed ^ 0x51C4A9E2F3B18047UL,
            dir.X * angularFreq,
            dir.Y * angularFreq,
            dir.Z * angularFreq);
        if (pocketNoise <= gateThreshold - 0.055f)
        {
            return;
        }

        float shoulderT = Math.Clamp((pocketNoise - (gateThreshold - 0.045f)) / 0.065f, 0.0f, 1.0f);
        float shoulderZone = shoulderT * shoulderT * (3.0f - (2.0f * shoulderT));

        float portalCore = Math.Clamp((pocketNoise - gateThreshold) / 0.16f, 0.0f, 1.0f);
        float portalOpenT = Math.Clamp((portalCore - 0.04f) / 0.28f, 0.0f, 1.0f);
        float portalOpen = portalOpenT * portalOpenT * (3.0f - (2.0f * portalOpenT));

        float ribbon = DeterministicNoise3D.Noise3D(
            cavernSeed ^ 0xA4093822299F31D0UL,
            dir.X * (angularFreq * 1.35f),
            dir.Y * (angularFreq * 1.35f),
            dir.Z * (angularFreq * 1.35f));
        float u = MathF.Abs(ribbon) / 0.30f;
        float archSpanOpen = u < 0.85f ? 1.0f - ((u * u) / (0.85f * 0.85f)) : 0.0f;
        entranceOpen01 = portalOpen * archSpanOpen;

        float shoulderEnvelope = Math.Clamp(1.12f - (u * 0.65f), 0.0f, 1.0f) * shoulderZone;
        shoulderReinforce01 = shoulderZone * Math.Clamp(1.25f - u, 0.0f, 1.0f);

        float heightAbove = localInnerRadius - r;
        if (shoulderEnvelope > 0.01f && depthFromInner <= 14.0f)
        {
            float vaultClearance = 6.5f * entranceOpen01;
            float crownThick = (3.4f + (1.4f * (1.0f - archSpanOpen))) * shoulderZone;
            float outerTop = (vaultClearance + crownThick) * shoulderEnvelope;
            float innerBottom = (6.5f * entranceOpen01) - (3.5f * (1.0f - entranceOpen01));
            archCrownSdf = MathF.Max(innerBottom - heightAbove, heightAbove - outerTop);
        }

        if (entranceOpen01 > 0.01f)
        {
            float throatT = Math.Clamp((entranceOpen01 - 0.12f) / 0.36f, 0.0f, 1.0f);
            float throatSmooth = throatT * throatT * (3.0f - (2.0f * throatT));
            float maxThroatDepth = 52.0f * throatSmooth;
            float underVaultDist = (6.5f * entranceOpen01) - heightAbove;
            float depthDist = maxThroatDepth - depthFromInner;
            float throatWallDist = (entranceOpen01 - 0.08f) * 18.0f;
            portalVoidSdf = MathF.Min(underVaultDist, MathF.Min(depthDist, throatWallDist));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float HashGridCell01(ulong seed, int cx, int cy, int cz, ulong salt)
    {
        unchecked
        {
            ulong h = seed ^ salt;
            h ^= (ulong)(uint)cx * 0x9E3779B97F4A7C15UL;
            h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
            h ^= (ulong)(uint)cy * 0x94D049BB133111EBUL;
            h = (h ^ (h >> 27)) * 0xD6E8FEB86659FD93UL;
            h ^= (ulong)(uint)cz * 0x517CC1B727220A95UL;
            h ^= h >> 31;
            return (h & 0xFFFFFFUL) / 16777215.0f;
        }
    }

    /// <summary>
    /// Evaluates continuous 3D SDF for Arizona desert eroded spires, mushroom-capped hoodoos,
    /// and carved natural sandstone arches in <see cref="HollowBiomeKind.SunlitMesa"/> / arid domains.
    /// Convention matches <see cref="EvaluateSdf"/>: &lt; 0 solid, &gt; 0 air. Allocates 0 bytes.
    /// </summary>
    private static float EvaluateDesertLandmarkSdf(
        in HollowSphereConfig config,
        ulong reliefSeed,
        Vector3 dir,
        in CubeSphereColumnField col,
        float px,
        float py,
        float pz,
        float r,
        out bool isArchSpan,
        out bool isCaprock)
    {
        isArchSpan = false;
        isCaprock = false;

        if (config.InnerRadius < 100.0f ||
            col.AridMesa01 <= 0.14f ||
            col.OceanBasin01 > 0.10f ||
            col.InlandLake01 > 0.15f ||
            col.FluvialIncision01 > 0.42f ||
            col.Slope01 > 0.60f)
        {
            return 100.0f;
        }

        float cardinalClear = MathF.Max(MathF.Abs(dir.Y), MathF.Abs(dir.X));
        float spawnArcMeters = config.InnerRadius * MathF.Sqrt(MathF.Max(0.0f, 1.0f - (cardinalClear * cardinalClear)));
        if (spawnArcMeters < 48.0f)
        {
            return 100.0f;
        }

        float heightAbove = col.LocalInnerRadius - r;
        if (heightAbove < -2.5f || heightAbove > 28.0f)
        {
            return 100.0f;
        }

        const float cellSize = 28.0f;
        int cx = (int)MathF.Floor(px / cellSize);
        int cy = (int)MathF.Floor(py / cellSize);
        int cz = (int)MathF.Floor(pz / cellSize);

        float kindRoll = HashGridCell01(reliefSeed, cx, cy, cz, 0xA51207A94E5A1111UL);
        float spawnDensity = 0.34f * col.AridMesa01;
        if (kindRoll >= spawnDensity)
        {
            return 100.0f;
        }

        float ox = 0.36f + (0.28f * HashGridCell01(reliefSeed, cx, cy, cz, 0x1111222233334444UL));
        float oy = 0.36f + (0.28f * HashGridCell01(reliefSeed, cx, cy, cz, 0x5555666677778888UL));
        float oz = 0.36f + (0.28f * HashGridCell01(reliefSeed, cx, cy, cz, 0x9999AAAABBBBCCCCUL));
        Vector3 anchorWorld = new((cx + ox) * cellSize, (cy + oy) * cellSize, (cz + oz) * cellSize);
        Vector3 rel = new Vector3(px, py, pz) - anchorWorld;

        // Project onto tangent plane perpendicular to radial dir
        float radialDelta = Vector3.Dot(rel, dir);
        Vector3 tanOffset = rel - (dir * radialDelta);

        float h1 = HashGridCell01(reliefSeed, cx, cy, cz, 0xD4E5F60718293A4BUL);
        float h2 = HashGridCell01(reliefSeed, cx, cy, cz, 0xF0E1D2C3B4A59687UL);
        float h3 = HashGridCell01(reliefSeed, cx, cy, cz, 0x71D34E89B5A2C103UL);

        float fluteNoise = DeterministicNoise3D.Noise3D(reliefSeed ^ 0x4E5A517E00001234UL, px * 0.22f, py * 0.22f, pz * 0.22f);

        // ~35% of desert landmarks are sculpted natural rock arches; ~65% are hoodoos & eroded spires
        if (kindRoll >= spawnDensity * 0.65f)
        {
            isArchSpan = true;
            Vector3 refAxis = MathF.Abs(dir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            Vector3 tanU = Vector3.Normalize(Vector3.Cross(refAxis, dir));
            Vector3 tanV = Vector3.Cross(dir, tanU);
            float theta = h1 * MathF.PI * 2.0f;
            float cosT = MathF.Cos(theta);
            float sinT = MathF.Sin(theta);
            Vector3 archAlong = (tanU * cosT) + (tanV * sinT);
            Vector3 archNormal = (tanU * -sinT) + (tanV * cosT);

            float along = Vector3.Dot(tanOffset, archAlong);
            float thick = Vector3.Dot(tanOffset, archNormal);

            float spanHalf = 5.2f + (h2 * 2.6f); // <= 7.8m (strictly inside 10.08m cell margin)
            float archHeight = 12.5f + (h3 * 9.5f);
            float finHalfThick = 1.45f + (h1 * 0.85f) + (fluteNoise * 0.28f);

            float spanRatio = along / (spanHalf * 1.08f);
            float crownProfile = archHeight * MathF.Sqrt(MathF.Max(0.0f, 1.0f - (spanRatio * spanRatio)));
            float endBound = MathF.Abs(along) - spanHalf;
            float vertBound = MathF.Max(heightAbove - crownProfile, -heightAbove - 2.0f);
            float finSdf = MathF.Max(MathF.Max(MathF.Abs(thick) - finHalfThick, endBound), vertBound);

            // Carved elliptical air tunnel underneath the sandstone bridge
            float openHalf = spanHalf * 0.58f;
            float openHeight = archHeight * 0.62f;
            float uOpen = along / openHalf;
            float vOpen = MathF.Max(0.0f, heightAbove + 0.6f) / openHeight;
            float ellipR = MathF.Sqrt((uOpen * uOpen) + (vOpen * vOpen));
            float openingSdf = (ellipR - 1.0f) * MathF.Min(openHalf, openHeight);

            float archSdf = MathF.Max(finSdf, -openingSdf);
            isCaprock = heightAbove > archHeight * 0.72f;
            return archSdf;
        }

        // Tall eroded spires & mushroom-capped hoodoos
        float perpDist = tanOffset.Length();
        float spireHeight = 10.0f + (h1 * 14.0f);
        if (heightAbove > spireHeight + 1.5f)
        {
            return 100.0f;
        }

        float uH = Math.Clamp(heightAbove / spireHeight, 0.0f, 1.0f);
        float baseRadius = 2.4f + (h2 * 1.4f);
        float strataLedging = MathF.Sin((heightAbove * 1.65f) + (h3 * 6.28f)) * 0.22f;
        bool isHoodoo = h3 > 0.38f;

        float profileRadius;
        if (isHoodoo)
        {
            // Wide talus plinth -> eroded narrow shale neck -> wider overhanging basalt/sandstone caprock
            float plinth = uH < 0.24f ? (0.24f - uH) * 2.4f : 0.0f;
            float neckPinch = MathF.Exp(-((uH - 0.62f) * (uH - 0.62f)) * 28.0f) * 0.52f;
            float capBulge = uH > 0.76f ? MathF.Sin(Math.Clamp((uH - 0.76f) / 0.24f, 0.0f, 1.0f) * MathF.PI) * 0.42f : 0.0f;
            isCaprock = uH >= 0.76f;
            profileRadius = (baseRadius * (0.76f + plinth - neckPinch + capBulge)) + (strataLedging * (1.0f - uH * 0.5f)) + (fluteNoise * 0.24f);
        }
        else
        {
            // Tall jagged sandstone spire with stepped ledges tapering toward pinnacle
            float taper = MathF.Pow(1.0f - (uH * 0.84f), 0.72f);
            isCaprock = uH >= 0.82f;
            profileRadius = (baseRadius * taper) + (strataLedging * 0.28f) + (fluteNoise * 0.22f);
        }

        profileRadius = Math.Clamp(profileRadius, 0.45f, 4.2f);
        float spireSdf = MathF.Max(perpDist - profileRadius, MathF.Max(heightAbove - spireHeight, -heightAbove - 2.0f));
        return spireSdf;
    }

    /// <summary>
    /// Deterministically discovers cliff-drop waterfall anchors across the 360-degree Hollow Earth cavity
    /// where upper jungle terraces spill into lower basins. Allocates 0 bytes.
    /// </summary>
    public static int GenerateWaterfallAnchors(in HollowSphereConfig config, Span<HollowWaterfallAnchor> output)
    {
        if (output.IsEmpty || config.InnerRadius < 100.0f)
        {
            return 0;
        }

        GetDerivedSeeds(config.Seed, out HollowSphereDerivedSeeds seeds);
        ulong wfSeed = seeds.WaterfallSeed;
        const float goldenAngle = 2.39996323f;
        const int candidates = 768;
        int written = 0;

        for (int i = 0; i < candidates && written < output.Length; i++)
        {
            float t = (i + 0.5f) / candidates;
            float y = 1.0f - (2.0f * t);
            float radXZ = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle + ((wfSeed & 0xFFUL) * 0.01f);
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * radXZ, y, MathF.Sin(phi) * radXZ));

            float rCenter = EvaluateLocalInnerRadius(in config, dir);
            Vector3 refAxis = MathF.Abs(dir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            Vector3 tanA = Vector3.Normalize(Vector3.Cross(refAxis, dir));
            Vector3 tanB = Vector3.Cross(dir, tanA);

            float maxDrop = 0.0f;
            Vector3 bestOutwardTan = tanA;
            for (int k = 0; k < 4; k++)
            {
                Vector3 stepDir = k switch { 0 => tanA, 1 => -tanA, 2 => tanB, _ => -tanB };
                Vector3 probeDir = Vector3.Normalize(dir + stepDir * (7.0f / config.InnerRadius));
                float rProbe = EvaluateLocalInnerRadius(in config, probeDir);
                float drop = rProbe - rCenter;
                if (drop > maxDrop)
                {
                    maxDrop = drop;
                    bestOutwardTan = stepDir;
                }
            }

            if (maxDrop >= 4.2f)
            {
                Vector3 topPos = config.SphereCenter + (dir * (rCenter - 0.35f));
                float width = 2.8f + Math.Clamp((maxDrop - 4.2f) * 0.6f, 0.0f, 5.5f);
                if (maxDrop >= 11.0f && written + 1 < output.Length)
                {
                    // Multi-step mountain valley cascade: upper ledge drop + lower stepped plunge
                    float upperDrop = maxDrop * 0.54f;
                    output[written++] = new HollowWaterfallAnchor(
                        topPos,
                        upDirection: -dir,
                        forwardDirection: bestOutwardTan,
                        dropHeightMeters: upperDrop + 1.0f,
                        widthMeters: width * 0.90f);

                    Vector3 stepDir2 = Vector3.Normalize(dir + bestOutwardTan * (8.5f / config.InnerRadius));
                    float rStep2 = EvaluateLocalInnerRadius(in config, stepDir2);
                    Vector3 stepPos2 = config.SphereCenter + (stepDir2 * (rStep2 - 0.35f));
                    output[written++] = new HollowWaterfallAnchor(
                        stepPos2,
                        upDirection: -stepDir2,
                        forwardDirection: bestOutwardTan,
                        dropHeightMeters: (maxDrop - upperDrop) + 2.0f,
                        widthMeters: width * 1.15f);
                }
                else
                {
                    output[written++] = new HollowWaterfallAnchor(
                        topPos,
                        upDirection: -dir,
                        forwardDirection: bestOutwardTan,
                        dropHeightMeters: maxDrop + 1.5f,
                        widthMeters: width);
                }
            }
        }

        return written;
    }

    private static Voxel EvaluateVoxelWithSeeds(
        in HollowSphereConfig config,
        in HollowSphereDerivedSeeds seeds,
        int wx,
        int wy,
        int wz,
        out bool isInnerCavity,
        out bool isMantleCavern,
        out bool isSoilSurface,
        out bool isManaSea)
    {
        float px = wx + VoxelCenterOffset;
        float py = wy + VoxelCenterOffset;
        float pz = wz + VoxelCenterOffset;

        Vector3 offset = new(
            px - config.SphereCenter.X,
            py - config.SphereCenter.Y,
            pz - config.SphereCenter.Z);

        float distSq = offset.LengthSquared();
        float effectiveOuter = config.EffectiveOuterRadius;
        if (distSq > effectiveOuter * effectiveOuter)
        {
            isInnerCavity = false;
            isMantleCavern = false;
            isSoilSurface = false;
            isManaSea = false;
            return Voxel.Air;
        }

        float r = distSq > 1e-8f ? MathF.Sqrt(distSq) : 0.0f;
        if (r > config.OuterRadius)
        {
            isInnerCavity = false;
            isMantleCavern = false;
            isSoilSurface = false;
            if (r <= config.ManaSeaOuterRadius)
            {
                isManaSea = true;
                return Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 310, bioluminescence: 220, fluidVolume: 255);
            }

            isManaSea = false;
            return Voxel.Air;
        }

        isManaSea = false;
        Vector3 dir = r > 1e-4f ? offset / r : Vector3.UnitX;

        ulong reliefSeed = seeds.ReliefSeed;
        ulong cavernSeed = seeds.CavernSeed;
        ulong mineralSeed = seeds.MineralSeed;
        ulong moistureSeed = seeds.MoistureSeed;

        SampleColumnFieldBilinear(in config, in seeds, dir, out CubeSphereColumnField col);
        float localInnerRadius = col.LocalInnerRadius;
        bool isOverworld = config.InnerRadius >= 100.0f;
        float waterTableRadius = config.InnerRadius + 0.35f;

        if (r < localInnerRadius)
        {
            isInnerCavity = true;
            isMantleCavern = false;
            isSoilSurface = false;

            if (isOverworld)
            {
                // Surface lakes, fractal river channels & terraced rimstone ponds
                float terraceBowl = DeterministicNoise3D.Noise3D(
                    reliefSeed ^ 0x517CC1B727220A95UL,
                    dir.X * 14.0f,
                    dir.Y * 14.0f,
                    dir.Z * 14.0f);
                bool isTerracePond = terraceBowl > 0.56f && r >= localInnerRadius - 0.35f && r <= localInnerRadius + 1.15f;
                bool isFractalRiver = col.WatershedFlow01 > 0.64f &&
                                      col.FluvialIncision01 > 0.28f &&
                                      col.OceanBasin01 < 0.25f &&
                                      col.Slope01 < 0.48f &&
                                      r >= localInnerRadius - 0.95f &&
                                      r <= localInnerRadius + 1.25f;

                if ((localInnerRadius > waterTableRadius && r >= waterTableRadius) || isTerracePond || isFractalRiver)
                {
                    return Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 294, bioluminescence: 64, fluidVolume: 255);
                }

                // Sculpted natural stone cave entrance arches & reinforced buttress shoulders (~3% of dry land)
                if (config.CavernThreshold > 0.0f)
                {
                    EvaluateCaveEntranceArch(
                        in config,
                        reliefSeed,
                        cavernSeed,
                        dir,
                        localInnerRadius,
                        r,
                        out float archCrownSdf,
                        out _,
                        out float shoulderReinforce01,
                        out _);
                    if (archCrownSdf <= 0.0f)
                    {
                        isInnerCavity = false;
                        float archCrag = DeterministicNoise3D.Noise3D(mineralSeed, px * 0.16f, py * 0.16f, pz * 0.16f);
                        return SelectCaveArchStoneVoxel(col.Biome, col.Province, archCrag, col.BiomeMoisture01, shoulderReinforce01);
                    }
                }

                // Arizona desert eroded spires, mushroom-capped hoodoos, and carved natural sandstone arches
                if (col.AridMesa01 > 0.14f)
                {
                    float desertLandmarkSdf = EvaluateDesertLandmarkSdf(
                        in config,
                        reliefSeed,
                        dir,
                        in col,
                        px,
                        py,
                        pz,
                        r,
                        out bool isArchSpan,
                        out bool isCaprock);
                    if (desertLandmarkSdf <= 0.0f)
                    {
                        isInnerCavity = false;
                        return SelectArizonaMesaStratumVoxel(
                            mineralSeed,
                            px,
                            py,
                            pz,
                            localInnerRadius - r,
                            col.Moisture01,
                            isArchSpan,
                            isCaprock);
                    }
                }
            }

            return Voxel.Air;
        }

        isInnerCavity = false;
        float depthFromInner = r - localInnerRadius;
        float distFromOuter = config.OuterRadius - r;

        // Outer bedrock crust is always solid and watertight.
        if (distFromOuter <= config.BedrockLayerThickness)
        {
            isMantleCavern = false;
            isSoilSurface = false;
            ushort bedrockTemp = (ushort)(Voxel.StandardRoomTemperatureK + 18);
            return Voxel.CreateSolid(MaterialId.RockSlade, bedrockTemp);
        }

        // Deterministic mantle caverns strictly inside the mid-shell band so inner soil and outer crust remain intact.
        float cavernSdf = -100.0f;
        HollowUndergroundArchetype cavernArchetype = HollowUndergroundArchetype.KarstLimestoneCathedrals;
        float heightAboveFloor = 0.0f;
        float cavernMoisture01 = 0.5f;
        float cavernThermal01 = 0.3f;

        if (config.CavernThreshold > 0.0f)
        {
            cavernSdf = EvaluateCavernSdf(
                in config,
                in seeds,
                in col,
                px,
                py,
                pz,
                r,
                dir,
                depthFromInner,
                distFromOuter,
                out cavernArchetype,
                out heightAboveFloor,
                out cavernMoisture01,
                out cavernThermal01);

            if (cavernSdf > 0.0f)
            {
                isMantleCavern = true;
                isSoilSurface = false;
                if (isOverworld)
                {
                    if (cavernArchetype == HollowUndergroundArchetype.FloodedCenoteAbyss &&
                        heightAboveFloor >= 0.0f &&
                        heightAboveFloor < 6.5f)
                    {
                        return Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 290, bioluminescence: 84, fluidVolume: 255);
                    }

                    if (cavernArchetype == HollowUndergroundArchetype.BasaltLavaTubes &&
                        heightAboveFloor >= 0.0f &&
                        heightAboveFloor < 2.0f)
                    {
                        return Voxel.CreateFluid(MaterialId.LiquidMagma, temperatureK: 1380, bioluminescence: 235, fluidVolume: 255);
                    }
                }

                return Voxel.Air;
            }
        }

        isMantleCavern = false;

        // Inner living surface crust: soil/humus depth driven by slope, talus scree aprons, and geological province.
        HollowGeologicalProvince province = col.Province;
        if (isOverworld && config.CavernThreshold > 0.0f && depthFromInner < 14.0f)
        {
            EvaluateCaveEntranceArch(
                in config,
                reliefSeed,
                cavernSeed,
                dir,
                localInnerRadius,
                r,
                out _,
                out _,
                out float shoulderReinforce01,
                out float entranceOpen01);
            if (cavernSdf > -3.5f || shoulderReinforce01 > 0.02f || entranceOpen01 > 0.005f)
            {
                isSoilSurface = false;
                float archCrag = DeterministicNoise3D.Noise3D(mineralSeed, px * 0.16f, py * 0.16f, pz * 0.16f);
                return SelectCaveArchStoneVoxel(col.Biome, province, archCrag, col.BiomeMoisture01, MathF.Max(shoulderReinforce01, 0.25f));
            }
        }

        float shellSpan = MathF.Max(1.0f, config.OuterRadius - localInnerRadius - config.BedrockLayerThickness);
        float shellProgress = Math.Clamp(depthFromInner / shellSpan, 0.0f, 1.0f);
        EvaluateTiltedWarpedStrataCoords(
            mineralSeed,
            px,
            py,
            pz,
            r,
            depthFromInner,
            shellSpan,
            col.Province,
            out float warpedProgress,
            out float strataNoise,
            out float tiltedBedCoord,
            out float bedNoise,
            out float igneousDike01);

        if (depthFromInner < config.SoilLayerThickness * 1.25f)
        {
            var micro = new HollowTerrainMicroclimate(
                col.Moisture01,
                col.Fertility01,
                col.Slope01,
                col.Shelter01,
                col.MacroProvince01,
                col.ForestStand01,
                col.TalusApron01,
                col.Biome,
                province);
            HollowBiomeKind surfaceBiome = col.Biome;
            float crag = DeterministicNoise3D.Noise3D(mineralSeed, px * 0.16f, py * 0.16f, pz * 0.16f);
            float moisture01 = col.Moisture01;

            if (isOverworld)
            {
                float inwardHeight = config.InnerRadius - localInnerRadius;
                float rockPeakStart = MathF.Max(32.0f, config.ReliefAmplitude * 0.24f);
                float snowPeakStart = MathF.Max(46.0f, config.ReliefAmplitude * 0.40f);
                if (inwardHeight > rockPeakStart ||
                    (surfaceBiome == HollowBiomeKind.AlpinePeaks && (micro.Slope01 > 0.48f || depthFromInner >= config.SoilLayerThickness * 0.45f || inwardHeight > rockPeakStart * 0.80f)))
                {
                    isSoilSurface = false;
                    if (surfaceBiome == HollowBiomeKind.VolcanicBasalt || province == HollowGeologicalProvince.VolcanicIgneousBelt)
                    {
                        MaterialId volcMat = inwardHeight > 54.0f
                            ? (crag > 0.0f ? MaterialId.RockObsidian : MaterialId.RockRhyolite)
                            : (crag > 0.0f ? MaterialId.RockBasalt : MaterialId.RockDacite);
                        return Voxel.CreateSolid(volcMat, (ushort)(Voxel.StandardRoomTemperatureK + 42));
                    }

                    if (surfaceBiome == HollowBiomeKind.AlpinePeaks)
                    {
                        float scaleFreq = config.InnerRadius >= 1500.0f ? MathF.Sqrt(config.InnerRadius / 420.0f) : 1.0f;
                        float cirqueGlacierField = DeterministicNoise3D.OctaveNoise3D(
                            reliefSeed ^ 0xC17C0E5A7B913D2FUL,
                            dir.X * (4.10f * scaleFreq),
                            dir.Y * (4.10f * scaleFreq),
                            dir.Z * (4.10f * scaleFreq),
                            octaves: 2,
                            persistence: 0.48f,
                            lacunarity: 2.05f);

                        // Glacial cirque bowls & high alpine ridges hold blue glacial ice + packed snow,
                        // while sheer knife-edge arêtes & headwalls (Slope01 > 0.62) expose stratified cliff rock.
                        bool inSnowZone = inwardHeight > snowPeakStart || (cirqueGlacierField > 0.16f && inwardHeight > snowPeakStart * 0.72f);
                        if (inSnowZone && micro.Slope01 <= 0.62f && depthFromInner < config.SoilLayerThickness * 0.90f)
                        {
                            MaterialId peakMat = (cirqueGlacierField > 0.22f || crag > 0.22f)
                                ? MaterialId.SolidIce
                                : MaterialId.SolidSnow;
                            var snowSliders = new VoxelSliderVector(moisture01 * 0.5f, floraGrowth01: 0.0f, aggregateGravel01: 0.05f);
                            return Voxel.CreateSolid(peakMat, (ushort)(Voxel.StandardRoomTemperatureK - 20), 0, snowSliders);
                        }

                        // Cliff strata terracing + talus scree clasts on steep alpine rock walls
                        if (micro.Talus01 > 0.40f && micro.Slope01 < 0.56f)
                        {
                            var talusSliders = new VoxelSliderVector(moisture01 * 0.35f, floraGrowth01: 0.0f, aggregateGravel01: 0.85f);
                            MaterialId talusRock = crag > 0.15f ? MaterialId.RockGneiss : MaterialId.RockGranite;
                            return Voxel.CreateSolid(talusRock, Voxel.StandardRoomTemperatureK, 0, talusSliders);
                        }

                        MaterialId alpineCliffMat = SelectTiltedStratifiedRock(
                            Math.Clamp(warpedProgress + 0.18f, 0.0f, 1.0f),
                            strataNoise,
                            tiltedBedCoord,
                            bedNoise,
                            surfaceBiome,
                            province,
                            igneousDike01);
                        var cliffSliders = new VoxelSliderVector(moisture01 * 0.30f, floraGrowth01: 0.0f, aggregateGravel01: 0.68f);
                        return Voxel.CreateSolid(alpineCliffMat, Voxel.StandardRoomTemperatureK, 0, cliffSliders);
                    }

                    MaterialId highRock = SelectTiltedStratifiedRock(warpedProgress, strataNoise, tiltedBedCoord, bedNoise, surfaceBiome, province, igneousDike01);
                    return Voxel.CreateSolid(highRock, Voxel.StandardRoomTemperatureK);
                }

                // Steep vertical cliffs (Slope01 > 0.46f, plus desert mesa/butte escarpments): expose underlying warped/tilted strata rock
                bool isSteepCliff = micro.Slope01 > 0.46f ||
                                    (col.AridMesa01 > 0.35f && micro.Slope01 > 0.34f);
                if (isSteepCliff)
                {
                    isSoilSurface = false;
                    if (surfaceBiome == HollowBiomeKind.SunlitMesa || col.AridMesa01 > 0.48f)
                    {
                        return SelectArizonaMesaStratumVoxel(
                            mineralSeed,
                            px,
                            py,
                            pz,
                            inwardHeight - depthFromInner,
                            moisture01,
                            isArchSpan: false,
                            isCaprock: depthFromInner < 1.4f && micro.Slope01 < 0.48f);
                    }

                    MaterialId exposedCliffRock = SelectTiltedStratifiedRock(
                        warpedProgress,
                        strataNoise,
                        tiltedBedCoord,
                        bedNoise,
                        surfaceBiome,
                        province,
                        igneousDike01);
                    var exposedCliffSliders = new VoxelSliderVector(moisture01 * 0.30f, floraGrowth01: 0.0f, aggregateGravel01: 0.66f);
                    return Voxel.CreateSolid(exposedCliffRock, Voxel.StandardRoomTemperatureK, 0, exposedCliffSliders);
                }

                bool inGentleBeachBand =
                    localInnerRadius >= waterTableRadius - 4.0f &&
                    localInnerRadius <= waterTableRadius + 6.0f &&
                    micro.Slope01 < 0.42f;

                // Thermal talus / scree aprons at cliff & cirque bases accumulate coarse angular scree
                if (micro.Talus01 > 0.38f && crag > 0.08f && !inGentleBeachBand)
                {
                    isSoilSurface = crag <= 0.32f;
                    MaterialId screeMat = crag > 0.32f
                        ? SelectTiltedStratifiedRock(warpedProgress, strataNoise, tiltedBedCoord, bedNoise, surfaceBiome, province, igneousDike01)
                        : (moisture01 > 0.50f ? MaterialId.SoilClay : MaterialId.SoilSand);
                    var screeSliders = new VoxelSliderVector(moisture01 * 0.55f, floraGrowth01: micro.Fertility01 * 0.4f, aggregateGravel01: 0.82f);
                    return Voxel.CreateSolid(screeMat, Voxel.StandardRoomTemperatureK, 0, screeSliders);
                }
                bool isCoastalShelf =
                    isOverworld &&
                    inGentleBeachBand &&
                    (col.OceanBasin01 > 0.05f ||
                     col.InlandLake01 > 0.05f ||
                     (localInnerRadius >= waterTableRadius - 3.25f &&
                      col.CanyonCarve01 < 0.32f &&
                      col.MountainUplift01 < 0.22f &&
                      surfaceBiome != HollowBiomeKind.VolcanicBasalt &&
                      surfaceBiome != HollowBiomeKind.AlpinePeaks));

                if (isCoastalShelf && depthFromInner < MathF.Max(3.0f, config.SoilLayerThickness))
                {
                    float rockGrad = col.CoastalRock01 + (crag * 0.16f);
                    if (rockGrad > 0.68f || micro.Slope01 >= 0.42f)
                    {
                        isSoilSurface = false;
                        var coastRockSliders = new VoxelSliderVector(moisture01: 0.38f, floraGrowth01: 0.0f, aggregateGravel01: 0.78f);
                        MaterialId coastRock = SelectTiltedStratifiedRock(warpedProgress, strataNoise, tiltedBedCoord, bedNoise, surfaceBiome, province, igneousDike01);
                        return Voxel.CreateSolid(coastRock, Voxel.StandardRoomTemperatureK, 0, coastRockSliders);
                    }

                    isSoilSurface = true;
                    float beachMoisture = localInnerRadius >= waterTableRadius - 0.8f
                        ? 0.42f
                        : Math.Clamp(0.10f + (0.32f * ((localInnerRadius - (waterTableRadius - 4.0f)) / 3.2f)), 0.10f, 0.42f);
                    MaterialId coastSoil = col.WatershedFlow01 > 0.72f && col.FluvialIncision01 > 0.35f
                        ? (crag < 0.0f ? MaterialId.SoilSilt : MaterialId.SoilClay)
                        : MaterialId.SoilWhiteSand;
                    var beachSliders = new VoxelSliderVector(moisture01: beachMoisture, floraGrowth01: 0.06f, aggregateGravel01: 0.08f);
                    return Voxel.CreateSolid(coastSoil, Voxel.StandardRoomTemperatureK, 0, beachSliders);
                }
            }

            // 2,000-Year Schauberger Fluvial Geomorphology + Bedrock-Reinforced River Banks & Beds:
            // Fine silt/clay colloidal bed seal on immediate channel floor -> bedrock-reinforced sub-bed & bank anchor ->
            // boulder turbulence rock ribs around plunge pools -> point-bar silt/sand on inner bends.
            float fluvial01 = col.FluvialIncision01;
            float flow01 = col.WatershedFlow01;
            float gorge01 = col.CanyonCarve01;
            bool isFluvialBed = isOverworld && ((fluvial01 > 0.58f) || (flow01 > 0.70f && fluvial01 > 0.34f));
            bool isSteepGorgeWall = isOverworld && ((gorge01 > 0.36f && micro.Slope01 > 0.40f) || (fluvial01 > 0.34f && micro.Slope01 > 0.48f));
            bool isFluvialBank = isOverworld && !isFluvialBed && !isSteepGorgeWall && (fluvial01 > 0.22f || flow01 > 0.46f);

            if (isFluvialBed || isSteepGorgeWall)
            {
                // Boulder turbulence ribs along river margins expose resistant granite/basalt boulders (below shallow rooting skin)
                if (!isSteepGorgeWall && col.BoulderPool01 > 0.24f && col.BoulderPool01 < 0.50f && crag > 0.18f && depthFromInner >= 0.75f && depthFromInner < 1.85f)
                {
                    isSoilSurface = false;
                    MaterialId boulderMat = (province == HollowGeologicalProvince.VolcanicIgneousBelt || surfaceBiome == HollowBiomeKind.VolcanicBasalt)
                        ? MaterialId.RockBasalt
                        : MaterialId.RockGranite;
                    var boulderSliders = new VoxelSliderVector(Math.Clamp(moisture01 + 0.15f, 0.30f, 0.96f), floraGrowth01: 0.0f, aggregateGravel01: 0.88f);
                    return Voxel.CreateSolid(boulderMat, Voxel.StandardRoomTemperatureK, 0, boulderSliders);
                }

                // Schauberger fine silt/clay bed sealing on non-gorge river floors (preventing drainage into porous earth)
                if (!isSteepGorgeWall && depthFromInner < 1.05f && col.BoulderPool01 < 0.75f && micro.Slope01 < 0.36f)
                {
                    isSoilSurface = true;
                    MaterialId sealMat = (col.MeanderVortex01 < -0.15f || crag < -0.18f) ? MaterialId.SoilSilt : MaterialId.SoilClay;
                    var sealSliders = new VoxelSliderVector(Math.Clamp(moisture01 + 0.22f, 0.45f, 0.98f), floraGrowth01: 0.14f, aggregateGravel01: 0.14f);
                    return Voxel.CreateSolid(sealMat, Voxel.StandardRoomTemperatureK, 0, sealSliders);
                }

                // Bedrock-reinforced sub-bed and gorge walls prevent bank collapse and downcutting blowouts
                isSoilSurface = false;
                MaterialId bedRockMat = (province == HollowGeologicalProvince.VolcanicIgneousBelt ||
                                         surfaceBiome == HollowBiomeKind.VolcanicBasalt ||
                                         (province != HollowGeologicalProvince.PlutonicAlpineMassif && crag < 0.08f))
                    ? MaterialId.RockBasalt
                    : MaterialId.RockGranite;
                var bedRockSliders = new VoxelSliderVector(Math.Clamp(moisture01 + 0.12f, 0.25f, 0.95f), floraGrowth01: 0.0f, aggregateGravel01: 0.72f);
                return Voxel.CreateSolid(bedRockMat, Voxel.StandardRoomTemperatureK, 0, bedRockSliders);
            }

            // Pre-weathered stability: steep slopes (>0.50) shed loose soil to expose solid bedrock/strata
            float effectiveSoilThickness = micro.Slope01 > 0.50f ? 0.0f : EvaluateSurfaceSoilThickness(in config, in micro);
            if (isFluvialBank && effectiveSoilThickness > 0.0f)
            {
                // Keep thin sealed topsoil/clay skin (>= 0.75m for riparian rooting) anchored immediately on reinforced bedrock beneath
                effectiveSoilThickness = Math.Clamp(effectiveSoilThickness * (1.0f - (SmoothStep(0.18f, 0.68f, fluvial01) * 0.72f)), 0.75f, 1.45f);
            }

            if (depthFromInner < effectiveSoilThickness)
            {
                if (isFluvialBank && (fluvial01 >= 0.28f || depthFromInner >= effectiveSoilThickness * 0.35f))
                {
                    isSoilSurface = true;
                    // Inner meander point bars accumulate fine silt/sand; outer banks pack cohesive clay over bedrock
                    MaterialId bankSealMat = col.MeanderVortex01 < -0.25f && depthFromInner < 0.75f
                        ? MaterialId.SoilSilt
                        : MaterialId.SoilClay;
                    var bankClaySliders = new VoxelSliderVector(
                        Math.Clamp(moisture01 + 0.16f, 0.35f, 0.98f),
                        floraGrowth01: Math.Clamp(micro.Fertility01 * 0.55f, 0.05f, 0.55f),
                        aggregateGravel01: Math.Clamp(0.20f + (crag * 0.18f), 0.06f, 0.44f));
                    return Voxel.CreateSolid(bankSealMat, Voxel.StandardRoomTemperatureK, 0, bankClaySliders);
                }

                bool isShallowGrassTurf =
                    isOverworld &&
                    depthFromInner < 2.5f &&
                    micro.Slope01 < 0.48f &&
                    surfaceBiome != HollowBiomeKind.VolcanicBasalt &&
                    surfaceBiome != HollowBiomeKind.SunlitMesa;

                if (crag > 0.58f && !isShallowGrassTurf)
                {
                    isSoilSurface = false;
                    var rockSliders = new VoxelSliderVector(moisture01 * 0.4f, 0.0f, 0.65f);
                    if (isOverworld)
                    {
                        if (crag > 0.78f)
                        {
                            MaterialId surfaceOre = SelectSurfaceOutcropOre(surfaceBiome, province, moisture01);
                            return Voxel.CreateSolid(surfaceOre, Voxel.StandardRoomTemperatureK, 0, rockSliders);
                        }
                        if (crag > 0.70f)
                        {
                            if (surfaceBiome == HollowBiomeKind.AmethystCrystalGrove)
                            {
                                return Voxel.CreateSolid(MaterialId.GemAmethyst, Voxel.StandardRoomTemperatureK, bioluminescence: 120, rockSliders);
                            }
                            if (surfaceBiome == HollowBiomeKind.VolcanicBasalt)
                            {
                                return Voxel.CreateSolid(MaterialId.RockBasalt, (ushort)(Voxel.StandardRoomTemperatureK + 28), 0, rockSliders);
                            }
                            if (surfaceBiome == HollowBiomeKind.SunlitMesa)
                            {
                                return Voxel.CreateSolid(MaterialId.RockSandstone, Voxel.StandardRoomTemperatureK, 0, rockSliders);
                            }
                            if (surfaceBiome == HollowBiomeKind.AlpinePeaks)
                            {
                                return Voxel.CreateSolid(MaterialId.RockQuartzite, Voxel.StandardRoomTemperatureK, 0, rockSliders);
                            }
                            return Voxel.CreateSolid(MaterialId.GemCrystal, Voxel.StandardRoomTemperatureK, bioluminescence: 165, rockSliders);
                        }
                        if (crag > 0.64f)
                        {
                            MaterialId ironMat = moisture01 > 0.58f ? MaterialId.OreLimonite : MaterialId.OreHematite;
                            return Voxel.CreateSolid(ironMat, Voxel.StandardRoomTemperatureK, 0, rockSliders);
                        }
                    }
                    MaterialId cragRock = SelectSurfaceCragRock(surfaceBiome, province, moisture01);
                    return Voxel.CreateSolid(cragRock, Voxel.StandardRoomTemperatureK, 0, rockSliders);
                }

                if (isOverworld)
                {
                    if (surfaceBiome == HollowBiomeKind.SunlitMesa)
                    {
                        isSoilSurface = depthFromInner < 1.1f && micro.Slope01 < 0.30f;
                        if (isSoilSurface)
                        {
                            MaterialId desertFloorMat = crag < -0.18f ? MaterialId.SoilSilt : MaterialId.SoilSand;
                            return Voxel.CreateSolid(desertFloorMat, Voxel.StandardRoomTemperatureK);
                        }

                        return SelectArizonaMesaStratumVoxel(
                            mineralSeed,
                            px,
                            py,
                            pz,
                            (config.InnerRadius - localInnerRadius) - depthFromInner,
                            moisture01,
                            isArchSpan: false,
                            isCaprock: depthFromInner < 1.5f);
                    }

                    if (surfaceBiome == HollowBiomeKind.VolcanicBasalt)
                    {
                        isSoilSurface = false;
                        MaterialId basaltMat = crag > 0.28f
                            ? MaterialId.RockObsidian
                            : (crag > 0.0f ? MaterialId.RockBasalt : (crag > -0.28f ? MaterialId.RockAndesite : MaterialId.RockRhyolite));
                        return Voxel.CreateSolid(basaltMat, (ushort)(Voxel.StandardRoomTemperatureK + 28));
                    }

                    if (surfaceBiome == HollowBiomeKind.AmethystCrystalGrove && crag > 0.32f)
                    {
                        isSoilSurface = false;
                        MaterialId groveMat = crag > 0.45f ? MaterialId.RockMarble : MaterialId.RockLimestone;
                        return Voxel.CreateSolid(groveMat, Voxel.StandardRoomTemperatureK);
                    }
                }

                isSoilSurface = true;
                MaterialId soilMat = SelectSurfaceSoil(surfaceBiome, moisture01, micro.Fertility01, crag, depthFromInner, effectiveSoilThickness);
                float gravel01 = Math.Clamp(0.15f + (crag * 0.25f) + (micro.Talus01 * 0.25f), 0.02f, 0.75f);
                var soilSliders = new VoxelSliderVector(moisture01, floraGrowth01: micro.Fertility01, aggregateGravel01: gravel01);
                return Voxel.CreateSolid(soilMat, Voxel.StandardRoomTemperatureK, 0, soilSliders);
            }

            // Bedrock-reinforced river banks: solid dense bedrock anchors directly beneath river banks so they never slump/collapse
            if (isFluvialBank)
            {
                isSoilSurface = false;
                MaterialId bankRockMat = (province == HollowGeologicalProvince.VolcanicIgneousBelt ||
                                          surfaceBiome == HollowBiomeKind.VolcanicBasalt ||
                                          (province != HollowGeologicalProvince.PlutonicAlpineMassif && crag < 0.08f))
                    ? MaterialId.RockBasalt
                    : MaterialId.RockGranite;
                var bankRockSliders = new VoxelSliderVector(Math.Clamp(moisture01 + 0.10f, 0.20f, 0.92f), floraGrowth01: 0.0f, aggregateGravel01: 0.68f);
                return Voxel.CreateSolid(bankRockMat, Voxel.StandardRoomTemperatureK, 0, bankRockSliders);
            }
        }

        // Bedrock-reinforced river sub-bed & bank roots extending 8.5m deep beneath channels so banks remain structurally anchored
        if (isOverworld && depthFromInner < 8.5f && (col.FluvialIncision01 > 0.34f || col.WatershedFlow01 > 0.56f) && col.OceanBasin01 < 0.25f)
        {
            isSoilSurface = false;
            MaterialId bankAnchorMat = (province == HollowGeologicalProvince.VolcanicIgneousBelt || col.Biome == HollowBiomeKind.VolcanicBasalt)
                ? MaterialId.RockBasalt
                : (province == HollowGeologicalProvince.KarstEscarpment ? MaterialId.RockDolomite : MaterialId.RockGranite);
            var anchorSliders = new VoxelSliderVector(Math.Clamp(col.Moisture01 + 0.10f, 0.20f, 0.92f), floraGrowth01: 0.0f, aggregateGravel01: 0.72f);
            return Voxel.CreateSolid(bankAnchorMat, Voxel.StandardRoomTemperatureK, 0, anchorSliders);
        }

        isSoilSurface = false;
        HollowBiomeKind biome = isOverworld ? col.Biome : HollowBiomeKind.EmeraldJungle;

        // Stratified shell rock + mineral/crystal veins toward outer crust:
        // Warped, tilted multi-layer sedimentary/metamorphic/igneous strata + cross-cutting dikes.
        float veinNoise = DeterministicNoise3D.Noise3D(mineralSeed ^ 0x9E3779B97F4A7C15UL, px * 0.19f, py * 0.19f, pz * 0.19f);
        float veinTypeNoise = DeterministicNoise3D.Noise3D(moistureSeed ^ 0x9FB21C651E98DF25UL, px * 0.11f, py * 0.11f, pz * 0.11f);
        ushort rockTemp = (ushort)(Voxel.StandardRoomTemperatureK + (int)(shellProgress * 12.0f));

        if (veinNoise > 0.55f)
        {
            MaterialId gemMat = SelectStratumGem(warpedProgress, biome, province, veinTypeNoise, out byte bio);
            return Voxel.CreateSolid(gemMat, rockTemp, bioluminescence: bio);
        }
        if (veinNoise < -0.52f)
        {
            MaterialId oreMat = SelectStratumOre(warpedProgress, province, veinTypeNoise);
            return Voxel.CreateSolid(oreMat, rockTemp);
        }

        if (isOverworld && config.CavernThreshold > 0.0f && cavernSdf > -0.65f)
        {
            if (depthFromInner < 18.0f)
            {
                EvaluateCaveEntranceArch(
                    in config,
                    reliefSeed,
                    cavernSeed,
                    dir,
                    localInnerRadius,
                    r,
                    out _,
                    out _,
                    out float archShoulder01,
                    out _);
                if (archShoulder01 > 0.18f)
                {
                    return SelectCaveArchStoneVoxel(biome, province, bedNoise, cavernMoisture01, archShoulder01);
                }
            }

            return SelectArchetypeWallVoxel(
                cavernArchetype,
                heightAboveFloor,
                bedNoise,
                veinTypeNoise,
                cavernThermal01,
                cavernMoisture01,
                rockTemp);
        }

        MaterialId rockMat = SelectTiltedStratifiedRock(warpedProgress, strataNoise, tiltedBedCoord, bedNoise, biome, province, igneousDike01);
        return Voxel.CreateSolid(rockMat, rockTemp);
    }

    /// <summary>
    /// Computes warped, regionally tilted geological strata coordinates (dip plane + anticline/syncline folds + igneous dikes).
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateTiltedWarpedStrataCoords(
        ulong mineralSeed,
        float px,
        float py,
        float pz,
        float r,
        float depthFromInner,
        float shellSpan,
        HollowGeologicalProvince province,
        out float warpedProgress,
        out float strataNoise,
        out float tiltedBedCoord,
        out float bedNoise,
        out float igneousDike01)
    {
        float shellProgress = Math.Clamp(depthFromInner / MathF.Max(1.0f, shellSpan), 0.0f, 1.0f);

        // Regional tectonic dip vector (tilts bedding planes naturally across 8-28 degrees)
        float dipX = DeterministicNoise3D.Noise3D(mineralSeed ^ 0x1A2B3C4D5E6F0001UL, px * 0.0045f, py * 0.0045f, pz * 0.0045f);
        float dipY = DeterministicNoise3D.Noise3D(mineralSeed ^ 0x1A2B3C4D5E6F0002UL, px * 0.0045f, py * 0.0045f, pz * 0.0045f);
        float dipZ = DeterministicNoise3D.Noise3D(mineralSeed ^ 0x1A2B3C4D5E6F0003UL, px * 0.0045f, py * 0.0045f, pz * 0.0045f);
        float tiltOffset = ((px * dipX) + (py * dipY) + (pz * dipZ)) * 0.24f;

        // Multi-scale folding warp (anticlines, synclines, and undulating sedimentary lenses)
        float macroFold = DeterministicNoise3D.OctaveNoise3D(
            mineralSeed ^ 0xA5A5A5A55A5A5A5AUL,
            px * 0.018f,
            py * 0.018f,
            pz * 0.018f,
            octaves: 2,
            persistence: 0.50f,
            lacunarity: 2.0f);
        float microRipple = DeterministicNoise3D.Noise3D(
            mineralSeed ^ 0x517CC1B727220A95UL,
            px * 0.065f,
            py * 0.065f,
            pz * 0.065f);

        strataNoise = macroFold;
        tiltedBedCoord = r + tiltOffset + (macroFold * 11.5f) + (microRipple * 2.4f);
        bedNoise = (microRipple * 0.55f) + (MathF.Sin(tiltedBedCoord * 0.46f) * 0.45f);

        float provinceDepthShift = province switch
        {
            HollowGeologicalProvince.SedimentaryEvaporiteBasin => -0.07f,
            HollowGeologicalProvince.PlutonicAlpineMassif => 0.09f,
            _ => 0.0f
        };
        float foldProgressShift = (macroFold * 0.065f) + (MathF.Sin(tiltOffset * 0.045f) * 0.025f);
        warpedProgress = Math.Clamp(shellProgress + foldProgressShift + provinceDepthShift, 0.0f, 1.0f);

        // Steeply angled igneous dikes/sills cutting across older strata
        float dikeField = MathF.Abs(DeterministicNoise3D.Noise3D(
            mineralSeed ^ 0xD16E50001234ABCDUL,
            (px + (tiltOffset * 0.5f)) * 0.024f,
            (py - (tiltOffset * 0.3f)) * 0.024f,
            (pz + (tiltOffset * 0.4f)) * 0.024f));
        igneousDike01 = dikeField < 0.038f ? Math.Clamp(1.0f - (dikeField / 0.038f), 0.0f, 1.0f) : 0.0f;
    }

    /// <summary>
    /// Selects Arizona red-rock desert strata (dark red/ochre sandstone, terracotta mudstone, red shale,
    /// dolomite bands, and resistant volcanic basalt caprock) for mesas, buttes, spires, hoodoos, and arches.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Voxel SelectArizonaMesaStratumVoxel(
        ulong mineralSeed,
        float px,
        float py,
        float pz,
        float elevMeters,
        float moisture01,
        bool isArchSpan,
        bool isCaprock)
    {
        float strataWarp = DeterministicNoise3D.Noise3D(mineralSeed ^ 0xA81207A94E5A7777UL, px * 0.055f, py * 0.055f, pz * 0.055f);
        float fineBand = DeterministicNoise3D.Noise3D(mineralSeed ^ 0x9E3779B97F4A1234UL, px * 0.16f, py * 0.16f, pz * 0.16f);
        float bandCoord = (elevMeters * 0.58f) + (strataWarp * 2.6f);
        float bandPhase = bandCoord - MathF.Floor(bandCoord);

        MaterialId mat;
        if (isCaprock && fineBand > -0.15f)
        {
            mat = fineBand > 0.25f ? MaterialId.RockBasalt : MaterialId.RockSandstone;
        }
        else if (isArchSpan)
        {
            // Carved natural rock arches: Navajo/Wingate-style cross-bedded red sandstone & terracotta mudstone ribs
            mat = bandPhase < 0.62f
                ? MaterialId.RockSandstone
                : (bandPhase < 0.84f ? MaterialId.RockMudstone : (fineBand > 0.22f ? MaterialId.RockDolomite : MaterialId.RockShale));
        }
        else if (bandPhase < 0.34f)
        {
            mat = MaterialId.RockSandstone; // Ochre / crimson Entrada & Navajo sandstone
        }
        else if (bandPhase < 0.58f)
        {
            mat = MaterialId.RockMudstone; // Terracotta Moenkopi / Chinle redbed mudstone
        }
        else if (bandPhase < 0.74f)
        {
            mat = MaterialId.RockShale; // Dark rust-red Chinle shale
        }
        else if (bandPhase < 0.88f)
        {
            mat = fineBand > 0.0f ? MaterialId.RockDolomite : MaterialId.RockLimestone; // Pale ochre/buff carbonate ledge
        }
        else if (fineBand > 0.28f)
        {
            mat = MaterialId.RockBasalt; // Dark volcanic basalt sill / caprock
        }
        else
        {
            mat = fineBand > 0.0f ? MaterialId.OreHematite : MaterialId.OreLimonite; // Iron-oxide crimson/ochre streak
        }

        var sliders = new VoxelSliderVector(
            moisture01: Math.Clamp(moisture01 * 0.35f, 0.04f, 0.45f),
            floraGrowth01: 0.0f,
            aggregateGravel01: mat is MaterialId.RockBasalt or MaterialId.RockDolomite ? 0.72f : 0.48f);
        return Voxel.CreateSolid(mat, (ushort)(Voxel.StandardRoomTemperatureK + 8), 0, sliders);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId SelectTiltedStratifiedRock(
        float warpedProgress,
        float strataNoise,
        float tiltedBedCoord,
        float bedNoise,
        HollowBiomeKind biome,
        HollowGeologicalProvince province,
        float igneousDike01)
    {
        // Cross-cutting igneous dikes intrude through overlying sedimentary/metamorphic beds
        if (igneousDike01 > 0.48f)
        {
            if (province == HollowGeologicalProvince.VolcanicIgneousBelt || biome == HollowBiomeKind.VolcanicBasalt)
            {
                return bedNoise > 0.28f ? MaterialId.RockObsidian : MaterialId.RockBasalt;
            }
            return bedNoise > 0.05f ? MaterialId.RockBasalt : MaterialId.RockGranite;
        }

        // Cyclic thin & thick tilted bedding phase in [0..1)
        float cycle = (tiltedBedCoord * 0.125f) - MathF.Floor(tiltedBedCoord * 0.125f);

        if (warpedProgress < 0.34f)
        {
            // Upper Sedimentary Zone: distinct alternating tilted beds of sandstone, limestone, shale, mudstone, dolomite, chalk, chert, coal, rock salt
            if (strataNoise > 0.18f && cycle > 0.88f)
            {
                return warpedProgress < 0.17f ? MaterialId.RockLignite : MaterialId.RockBituminousCoal;
            }
            if ((strataNoise < -0.18f || province == HollowGeologicalProvince.SedimentaryEvaporiteBasin) && cycle < 0.10f)
            {
                return MaterialId.RockRockSalt;
            }

            if (province == HollowGeologicalProvince.KarstEscarpment)
            {
                if (cycle < 0.34f) return MaterialId.RockLimestone;
                if (cycle < 0.58f) return MaterialId.RockDolomite;
                if (cycle < 0.72f) return MaterialId.RockChert;
                if (cycle < 0.84f) return MaterialId.RockChalk;
                return bedNoise > 0.0f ? MaterialId.RockSandstone : MaterialId.RockLimestone;
            }

            if (biome == HollowBiomeKind.SunlitMesa)
            {
                if (cycle < 0.36f) return MaterialId.RockSandstone;
                if (cycle < 0.58f) return MaterialId.RockMudstone;
                if (cycle < 0.74f) return MaterialId.RockShale;
                if (cycle < 0.88f) return MaterialId.RockDolomite;
                return MaterialId.RockBasalt;
            }

            if (cycle < 0.22f) return MaterialId.RockSandstone;
            if (cycle < 0.40f) return MaterialId.RockLimestone;
            if (cycle < 0.56f) return MaterialId.RockShale;
            if (cycle < 0.69f) return MaterialId.RockDolomite;
            if (cycle < 0.81f) return MaterialId.RockMudstone;
            if (cycle < 0.91f) return MaterialId.RockChalk;
            return MaterialId.RockChert;
        }

        if (warpedProgress < 0.66f)
        {
            // Mid-Crust Metamorphic Band: folded foliated beds of slate, phyllite, schist, marble, quartzite, gneiss
            if (province == HollowGeologicalProvince.PlutonicAlpineMassif)
            {
                if (cycle < 0.30f) return MaterialId.RockGneiss;
                if (cycle < 0.56f) return MaterialId.RockQuartzite;
                if (cycle < 0.76f) return MaterialId.RockSchist;
                if (cycle < 0.89f) return MaterialId.RockPhyllite;
                return MaterialId.RockSlate;
            }

            if (province == HollowGeologicalProvince.KarstEscarpment && cycle < 0.38f)
            {
                return MaterialId.RockMarble;
            }

            if (cycle < 0.20f) return MaterialId.RockSlate;
            if (cycle < 0.37f) return MaterialId.RockPhyllite;
            if (cycle < 0.55f) return MaterialId.RockSchist;
            if (cycle < 0.71f) return MaterialId.RockMarble;
            if (cycle < 0.86f) return MaterialId.RockQuartzite;
            return MaterialId.RockGneiss;
        }

        // Deep Igneous Crust: layered flood basalts & extrusives vs intrusive batholiths
        bool isVolcanicDeep = province == HollowGeologicalProvince.VolcanicIgneousBelt ||
            (province != HollowGeologicalProvince.PlutonicAlpineMassif && (strataNoise > 0.16f || biome == HollowBiomeKind.VolcanicBasalt));
        if (isVolcanicDeep)
        {
            if (cycle < 0.34f) return MaterialId.RockBasalt;
            if (cycle < 0.54f) return MaterialId.RockAndesite;
            if (cycle < 0.72f) return MaterialId.RockDacite;
            if (cycle < 0.88f) return MaterialId.RockRhyolite;
            return MaterialId.RockObsidian;
        }

        if (cycle < 0.44f) return MaterialId.RockGranite;
        if (cycle < 0.74f) return MaterialId.RockDiorite;
        return MaterialId.RockGabbro;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Voxel SelectCaveArchStoneVoxel(
        HollowBiomeKind biome,
        HollowGeologicalProvince province,
        float crag,
        float moisture01,
        float shoulderReinforce01)
    {
        MaterialId archMat = province switch
        {
            HollowGeologicalProvince.VolcanicIgneousBelt =>
                crag > 0.20f ? MaterialId.RockBasalt : MaterialId.RockAndesite,
            HollowGeologicalProvince.KarstEscarpment =>
                crag > 0.28f ? MaterialId.RockMarble : MaterialId.RockLimestone,
            HollowGeologicalProvince.PlutonicAlpineMassif =>
                crag > 0.24f ? MaterialId.RockQuartzite : (crag < -0.18f ? MaterialId.RockGneiss : MaterialId.RockGranite),
            _ => biome == HollowBiomeKind.SunlitMesa
                ? MaterialId.RockSandstone
                : (crag > 0.12f ? MaterialId.RockDolomite : MaterialId.RockLimestone)
        };

        float mossFlora01 = biome is HollowBiomeKind.EmeraldJungle or HollowBiomeKind.RedwoodHighlands or HollowBiomeKind.AmethystCrystalGrove
            ? Math.Clamp(moisture01 * 0.65f * (1.0f - (shoulderReinforce01 * 0.3f)), 0.0f, 0.55f)
            : 0.0f;
        var sliders = new VoxelSliderVector(
            moisture01: moisture01 * 0.45f,
            floraGrowth01: mossFlora01,
            aggregateGravel01: 0.68f);
        return Voxel.CreateSolid(archMat, Voxel.StandardRoomTemperatureK, 0, sliders);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Voxel SelectArchetypeWallVoxel(
        HollowUndergroundArchetype archetype,
        float heightAboveFloor,
        float bedNoise,
        float veinNoise,
        float thermal01,
        float moisture01,
        ushort baseTemp)
    {
        bool nearFloor = heightAboveFloor >= -2.5f && heightAboveFloor <= 1.2f;
        var sliders = new VoxelSliderVector(moisture01, floraGrowth01: archetype == HollowUndergroundArchetype.BioluminescentFungalGrotto ? 0.85f : 0.0f, aggregateGravel01: 0.45f);
        ushort hotTemp = (ushort)(baseTemp + (int)(thermal01 * 48.0f));

        return archetype switch
        {
            HollowUndergroundArchetype.BasaltLavaTubes =>
                Voxel.CreateSolid(bedNoise > 0.35f ? MaterialId.RockObsidian : MaterialId.RockBasalt, hotTemp, bioluminescence: 0, sliders),

            HollowUndergroundArchetype.AmethystCrystalGeodes =>
                veinNoise > -0.10f
                    ? Voxel.CreateSolid(veinNoise > 0.28f ? MaterialId.GemCrystal : MaterialId.GemAmethyst, baseTemp, bioluminescence: 175, sliders)
                    : Voxel.CreateSolid(MaterialId.RockQuartzite, baseTemp, 0, sliders),

            HollowUndergroundArchetype.KarstLimestoneCathedrals =>
                Voxel.CreateSolid(bedNoise > 0.15f ? MaterialId.RockLimestone : MaterialId.RockDolomite, baseTemp, 0, sliders),

            HollowUndergroundArchetype.FloodedCenoteAbyss =>
                Voxel.CreateSolid(bedNoise > 0.10f ? MaterialId.RockLimestone : MaterialId.RockChalk, baseTemp, 0, sliders),

            HollowUndergroundArchetype.BioluminescentFungalGrotto =>
                nearFloor
                    ? Voxel.CreateSolid(veinNoise > 0.15f ? MaterialId.FloraBioluminescentFungus : MaterialId.SoilHumus, baseTemp, bioluminescence: (byte)(veinNoise > 0.15f ? 185 : 0), sliders)
                    : Voxel.CreateSolid(bedNoise > 0.0f ? MaterialId.RockShale : MaterialId.RockMudstone, baseTemp, 0, sliders),

            HollowUndergroundArchetype.EvaporiteSaltPillarHalls =>
                Voxel.CreateSolid(bedNoise > -0.15f ? MaterialId.RockRockSalt : MaterialId.RockDolomite, baseTemp, 0, sliders),

            HollowUndergroundArchetype.ObsidianRiftChasms =>
                Voxel.CreateSolid(bedNoise > -0.12f ? MaterialId.RockObsidian : MaterialId.RockRhyolite, hotTemp, 0, sliders),

            HollowUndergroundArchetype.CoalSeamMineGalleries =>
                Voxel.CreateSolid(bedNoise > 0.05f ? MaterialId.RockBituminousCoal : (bedNoise > -0.25f ? MaterialId.RockShale : MaterialId.RockMudstone), baseTemp, 0, sliders),

            HollowUndergroundArchetype.GneissFoldedVaults =>
                Voxel.CreateSolid(bedNoise > -0.05f ? MaterialId.RockGneiss : MaterialId.RockSchist, baseTemp, 0, sliders),

            HollowUndergroundArchetype.SandstoneSlotCanyons =>
                Voxel.CreateSolid(nearFloor && veinNoise > 0.15f ? MaterialId.SoilSand : MaterialId.RockSandstone, baseTemp, 0, sliders),

            HollowUndergroundArchetype.QuartziteMirrorCaves =>
                Voxel.CreateSolid(bedNoise > -0.10f ? MaterialId.RockQuartzite : MaterialId.RockChert, baseTemp, 0, sliders),

            HollowUndergroundArchetype.SlateFissureLabyrinths =>
                Voxel.CreateSolid(bedNoise > -0.05f ? MaterialId.RockSlate : MaterialId.RockPhyllite, baseTemp, 0, sliders),

            HollowUndergroundArchetype.MarbleSculptedRotundas =>
                Voxel.CreateSolid(MaterialId.RockMarble, baseTemp, 0, sliders),

            HollowUndergroundArchetype.OreVeinDwarvenDeeps =>
                Voxel.CreateSolid(
                    veinNoise > 0.28f ? MaterialId.OreNativeGold
                    : (veinNoise > 0.06f ? MaterialId.OreMagnetite
                    : (veinNoise > -0.16f ? MaterialId.OreCassiterite
                    : (veinNoise > -0.34f ? MaterialId.OreHematite : MaterialId.RockGranite))),
                    hotTemp,
                    0,
                    sliders),

            _ => // SladeAbyssalHollows
                Voxel.CreateSolid(bedNoise > -0.20f ? MaterialId.RockSlade : MaterialId.RockGabbro, hotTemp, 0, sliders)
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateSurfaceSoilThickness(in HollowSphereConfig config, in HollowTerrainMicroclimate micro)
    {
        if (config.InnerRadius < 100.0f)
        {
            return config.SoilLayerThickness;
        }

        // Steep bare crags shed topsoil; talus aprons hold coarse scree; sheltered basins accumulate deep soil.
        float slopeFade = Math.Clamp(1.0f - (micro.Slope01 * 1.15f), 0.12f, 1.0f);
        float shelterScale = 0.78f + (micro.Shelter01 * 0.45f);
        float talusScale = 1.0f + (micro.Talus01 * 0.25f);
        return Math.Clamp(config.SoilLayerThickness * slopeFade * shelterScale * talusScale, 0.75f, config.SoilLayerThickness * 1.25f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId SelectSurfaceOutcropOre(HollowBiomeKind biome, HollowGeologicalProvince province, float moisture01)
    {
        if (province == HollowGeologicalProvince.VolcanicIgneousBelt || biome == HollowBiomeKind.VolcanicBasalt)
        {
            return moisture01 > 0.50f ? MaterialId.OreTetrahedrite : MaterialId.OreCinnabar;
        }
        if (province == HollowGeologicalProvince.KarstEscarpment || biome == HollowBiomeKind.SunlitMesa)
        {
            return MaterialId.OreMalachite;
        }
        if (province == HollowGeologicalProvince.PlutonicAlpineMassif || biome == HollowBiomeKind.AlpinePeaks)
        {
            return moisture01 > 0.50f ? MaterialId.OreCassiterite : MaterialId.OreNativeSilver;
        }
        if (biome == HollowBiomeKind.RedwoodHighlands)
        {
            return MaterialId.OreBauxite;
        }
        return MaterialId.OreNativeGold;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId SelectSurfaceCragRock(HollowBiomeKind biome, HollowGeologicalProvince province, float moisture01)
    {
        return province switch
        {
            HollowGeologicalProvince.VolcanicIgneousBelt => biome == HollowBiomeKind.VolcanicBasalt ? MaterialId.RockBasalt : MaterialId.RockAndesite,
            HollowGeologicalProvince.KarstEscarpment => moisture01 > 0.55f ? MaterialId.RockMarble : MaterialId.RockDolomite,
            HollowGeologicalProvince.PlutonicAlpineMassif => biome == HollowBiomeKind.AlpinePeaks ? MaterialId.RockQuartzite : MaterialId.RockGranite,
            _ => biome == HollowBiomeKind.SunlitMesa ? MaterialId.RockSandstone : (moisture01 > 0.62f ? MaterialId.RockChalk : MaterialId.RockLimestone)
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId SelectSurfaceSoil(
        HollowBiomeKind biome,
        float moisture01,
        float fertility01,
        float crag,
        float depthFromInner,
        float soilLayerThickness)
    {
        if (biome == HollowBiomeKind.SunlitMesa || moisture01 < 0.36f)
        {
            return crag < -0.15f ? MaterialId.SoilSilt : MaterialId.SoilSand;
        }
        if (moisture01 > 0.68f)
        {
            return crag < 0.05f ? MaterialId.SoilPeat : MaterialId.SoilClay;
        }
        if (depthFromInner > soilLayerThickness * 0.62f)
        {
            return crag < 0.0f ? MaterialId.SoilClay : MaterialId.SoilSilt;
        }
        if (fertility01 > 0.56f || moisture01 > 0.54f)
        {
            return crag < -0.08f ? MaterialId.SoilHumus : MaterialId.SoilLoam;
        }
        return crag < -0.18f ? MaterialId.SoilSilt : MaterialId.SoilLoam;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId SelectStratifiedRock(
        float warpedProgress,
        float strataNoise,
        float bedNoise,
        HollowBiomeKind biome,
        HollowGeologicalProvince province)
    {
        if (warpedProgress < 0.34f)
        {
            // Upper Sedimentary Zone weighted by province:
            // Basins favor Shale/Mudstone/Coal/RockSalt/Chalk; Karst favors Limestone/Dolomite/Chert.
            if (strataNoise > 0.20f && MathF.Abs(bedNoise) < 0.14f)
            {
                return warpedProgress < 0.17f ? MaterialId.RockLignite : MaterialId.RockBituminousCoal;
            }
            if ((strataNoise < -0.20f || province == HollowGeologicalProvince.SedimentaryEvaporiteBasin) && MathF.Abs(bedNoise) < 0.13f)
            {
                return MaterialId.RockRockSalt;
            }

            if (province == HollowGeologicalProvince.KarstEscarpment)
            {
                if (bedNoise > 0.30f) return MaterialId.RockLimestone;
                if (bedNoise > 0.05f) return MaterialId.RockDolomite;
                if (bedNoise > -0.20f) return MaterialId.RockChert;
                if (bedNoise > -0.40f) return MaterialId.RockChalk;
                return MaterialId.RockSandstone;
            }

            if (bedNoise > 0.46f) return MaterialId.RockLimestone;
            if (bedNoise > 0.26f) return MaterialId.RockDolomite;
            if (bedNoise > 0.08f) return MaterialId.RockSandstone;
            if (bedNoise > -0.10f) return MaterialId.RockChalk;
            if (bedNoise > -0.28f) return MaterialId.RockShale;
            if (bedNoise > -0.46f) return MaterialId.RockMudstone;
            return MaterialId.RockChert;
        }

        if (warpedProgress < 0.66f)
        {
            // Mid-Crust Metamorphic Band weighted by province
            if (province == HollowGeologicalProvince.PlutonicAlpineMassif)
            {
                if (bedNoise > 0.32f) return MaterialId.RockQuartzite;
                if (bedNoise > 0.06f) return MaterialId.RockGneiss;
                if (bedNoise > -0.22f) return MaterialId.RockSchist;
                if (bedNoise > -0.42f) return MaterialId.RockPhyllite;
                return MaterialId.RockSlate;
            }

            if (bedNoise > 0.40f) return MaterialId.RockMarble;
            if (bedNoise > 0.18f) return MaterialId.RockQuartzite;
            if (bedNoise > -0.02f) return MaterialId.RockSlate;
            if (bedNoise > -0.22f) return MaterialId.RockPhyllite;
            if (bedNoise > -0.42f) return MaterialId.RockSchist;
            return MaterialId.RockGneiss;
        }

        // Deep Igneous Crust: Volcanic igneous belts & extrusives vs Plutonic alpine batholiths
        bool isVolcanicDeep = province == HollowGeologicalProvince.VolcanicIgneousBelt ||
            (province != HollowGeologicalProvince.PlutonicAlpineMassif && (strataNoise > 0.18f || biome == HollowBiomeKind.VolcanicBasalt));
        if (isVolcanicDeep)
        {
            if (bedNoise > 0.36f) return MaterialId.RockObsidian;
            if (bedNoise > 0.10f) return MaterialId.RockBasalt;
            if (bedNoise > -0.14f) return MaterialId.RockAndesite;
            if (bedNoise > -0.36f) return MaterialId.RockDacite;
            return MaterialId.RockRhyolite;
        }

        if (bedNoise > 0.18f) return MaterialId.RockGranite;
        if (bedNoise > -0.18f) return MaterialId.RockDiorite;
        return MaterialId.RockGabbro;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId SelectStratumOre(float warpedProgress, HollowGeologicalProvince province, float veinTypeNoise)
    {
        if (warpedProgress < 0.34f)
        {
            if (province == HollowGeologicalProvince.KarstEscarpment && veinTypeNoise > -0.12f && veinTypeNoise < 0.18f)
            {
                return MaterialId.OreMalachite;
            }
            if (veinTypeNoise > 0.30f) return MaterialId.OreHematite;
            if (veinTypeNoise > 0.12f) return MaterialId.OreLimonite;
            if (veinTypeNoise > -0.04f) return MaterialId.OreBauxite;
            if (veinTypeNoise > -0.20f) return MaterialId.OreMalachite;
            if (veinTypeNoise > -0.36f) return MaterialId.OreGalena;
            return MaterialId.OreSphalerite;
        }

        if (warpedProgress < 0.66f)
        {
            if (province == HollowGeologicalProvince.VolcanicIgneousBelt && veinTypeNoise > 0.10f)
            {
                return MaterialId.OreCinnabar;
            }
            if (veinTypeNoise > 0.30f) return MaterialId.OreNativeGold;
            if (veinTypeNoise > 0.12f) return MaterialId.OreNativeSilver;
            if (veinTypeNoise > -0.04f) return MaterialId.OreCassiterite;
            if (veinTypeNoise > -0.20f) return MaterialId.OreTetrahedrite;
            if (veinTypeNoise > -0.36f) return MaterialId.OreCinnabar;
            return MaterialId.OreSkyStone;
        }

        if (province == HollowGeologicalProvince.PlutonicAlpineMassif && veinTypeNoise < -0.25f)
        {
            return MaterialId.OreNativePlatinum;
        }
        if (veinTypeNoise > 0.25f) return MaterialId.OreMagnetite;
        if (veinTypeNoise > 0.04f) return MaterialId.OreNativePlatinum;
        if (veinTypeNoise > -0.18f) return MaterialId.OreKimberlite;
        if (veinTypeNoise > -0.36f) return MaterialId.OreSkyStone;
        return MaterialId.OreNativeGold;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId SelectStratumGem(
        float warpedProgress,
        HollowBiomeKind biome,
        HollowGeologicalProvince province,
        float veinTypeNoise,
        out byte bioluminescence)
    {
        if ((biome == HollowBiomeKind.AmethystCrystalGrove || province == HollowGeologicalProvince.VolcanicIgneousBelt) && veinTypeNoise > 0.18f)
        {
            bioluminescence = 120;
            return MaterialId.GemAmethyst;
        }

        if (warpedProgress < 0.34f)
        {
            if (veinTypeNoise > 0.20f)
            {
                bioluminescence = 0;
                return MaterialId.GemOpal;
            }
            if (veinTypeNoise > -0.15f)
            {
                bioluminescence = 180;
                return MaterialId.GemCrystal;
            }
            bioluminescence = 120;
            return MaterialId.GemAmethyst;
        }

        if (warpedProgress < 0.66f)
        {
            bioluminescence = 0;
            if (veinTypeNoise > 0.24f) return MaterialId.GemEmerald;
            if (veinTypeNoise > 0.0f) return MaterialId.GemLapisLazuli;
            if (veinTypeNoise > -0.24f) return MaterialId.GemRuby;
            return MaterialId.GemSapphire;
        }

        if (veinTypeNoise > 0.18f)
        {
            bioluminescence = 0;
            return MaterialId.GemDiamond;
        }
        if (veinTypeNoise > -0.08f)
        {
            bioluminescence = 0;
            return MaterialId.GemRuby;
        }
        if (veinTypeNoise > -0.30f)
        {
            bioluminescence = 0;
            return MaterialId.GemSapphire;
        }
        bioluminescence = 180;
        return MaterialId.GemCrystal;
    }
}
