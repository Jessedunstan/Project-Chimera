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
    /// <c>OuterRadius = 5760m</c>, <c>ManaSeaOuterRadius = 5920m</c>) — 141x the interior surface area of
    /// <see cref="CreateFullScale"/> with dramatic 400% verticality continental mountain ranges and regional biomes.
    /// </summary>
    public static HollowSphereConfig CreateTenKmScale(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default) => new(
        seed: seed,
        sphereCenter: sphereCenter,
        innerRadius: 5000.0f,
        outerRadius: 5760.0f,
        reliefAmplitude: 320.0f,
        reliefFrequency: 18.0f,
        soilLayerThickness: 7.0f,
        bedrockLayerThickness: 12.0f,
        cavernThreshold: 0.095f,
        manaSeaOuterRadius: 5920.0f);

    /// <summary>
    /// Creates a 20 km interior diameter Hollow Earth configuration (<c>InnerRadius = 10000m</c>,
    /// <c>OuterRadius = 11080m</c>, <c>ManaSeaOuterRadius = 11260m</c>) — 4x the interior surface area of
    /// <see cref="CreateTenKmScale"/> with vast 400% verticality continental mountain chains and deep regional biomes.
    /// </summary>
    public static HollowSphereConfig CreateTwentyKmScale(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default) => new(
        seed: seed,
        sphereCenter: sphereCenter,
        innerRadius: 10000.0f,
        outerRadius: 11080.0f,
        reliefAmplitude: 460.0f,
        reliefFrequency: 26.0f,
        soilLayerThickness: 7.5f,
        bedrockLayerThickness: 14.0f,
        cavernThreshold: 0.095f,
        manaSeaOuterRadius: 11260.0f);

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
        ReliefAmplitude = Math.Clamp(reliefAmplitude, 0.0f, MathF.Max(0.0f, (outerRadius - innerRadius) * 0.45f));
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
    private const float MaxEagerCarveRadius = 160.0f;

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

        // Stratigraphy must be null so DualContourMesher uses pure 3D 27-tap SDF rather than flat-Y surface overrides.
        var mesher = new DualContourMesher(stratigraphy: null);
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

        var mesher = new DualContourMesher(stratigraphy: null);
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

        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_relief"u8);
        ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_caverns"u8);
        ulong mineralSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_minerals"u8);
        ulong moistureSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_moisture"u8);

        CarveChunkWithSeeds(
            world,
            in config,
            coord,
            reliefSeed,
            cavernSeed,
            mineralSeed,
            moistureSeed,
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

        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_relief"u8);
        ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_caverns"u8);
        ulong mineralSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_minerals"u8);
        ulong moistureSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_moisture"u8);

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
                        reliefSeed,
                        cavernSeed,
                        mineralSeed,
                        moistureSeed,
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

    private static void CarveChunkWithSeeds(
        VoxelWorld world,
        in HollowSphereConfig config,
        ChunkCoord coord,
        ulong reliefSeed,
        ulong cavernSeed,
        ulong mineralSeed,
        ulong moistureSeed,
        out long solidCount,
        out long airCavityCount,
        out long mantleCavernCount,
        out long soilSurfaceCount,
        out long manaSeaCount)
    {
        int baseX = coord.X * VoxelChunk.SizeX;
        int baseY = coord.Y * VoxelChunk.SizeY;
        int baseZ = coord.Z * VoxelChunk.SizeZ;
        VoxelChunk chunk = world.GetOrCreateChunk(coord);

        solidCount = 0;
        airCavityCount = 0;
        mantleCavernCount = 0;
        soilSurfaceCount = 0;
        manaSeaCount = 0;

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
                        reliefSeed,
                        cavernSeed,
                        mineralSeed,
                        moistureSeed,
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

        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_relief"u8);
        float localInnerRadius = EvaluateLocalInnerRadiusCore(in config, reliefSeed, dir);

        float dInner = localInnerRadius - r;   // > 0 inside interior cavity, < 0 inside shell
        float dOuter = r - config.OuterRadius; // < 0 inside shell, > 0 in Mana Sea / exterior
        float shellSdf = MathF.Max(dInner, dOuter);

        // Natural stone arches & cliff overhangs bridging across multi-tier canyons (full-scale only)
        if (config.InnerRadius >= 100.0f)
        {
            float archSdf = EvaluateArchOverhangSdf(worldPos, localInnerRadius, r, reliefSeed);
            if (archSdf < shellSdf)
            {
                shellSdf = archSdf;
            }
        }

        if (config.CavernThreshold > 0.0f)
        {
            float depthFromInner = r - localInnerRadius;
            float distFromOuter = config.OuterRadius - r;
            float bandDist = MathF.Min(
                depthFromInner - CavernMarginFromInner,
                distFromOuter - (config.BedrockLayerThickness + 0.5f));

            if (bandDist > -2.0f)
            {
                ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_caverns"u8);
                float wormA = DeterministicNoise3D.OctaveNoise3D(
                    cavernSeed,
                    worldPos.X * 0.09f,
                    worldPos.Y * 0.09f,
                    worldPos.Z * 0.09f,
                    octaves: 3);
                float pocketGate = DeterministicNoise3D.Noise3D(
                    cavernSeed ^ 0x517CC1B727220A95UL,
                    worldPos.X * 0.055f,
                    worldPos.Y * 0.055f,
                    worldPos.Z * 0.055f);

                float gateDist = (pocketGate - 0.12f) * 8.0f;
                float wormDist = (config.CavernThreshold - MathF.Abs(wormA)) * 12.0f;
                float cavernSdf = MathF.Min(bandDist, MathF.Min(gateDist, wormDist));
                shellSdf = MathF.Max(shellSdf, cavernSdf);
            }
        }

        return shellSdf;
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

        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_relief"u8);
        float localInnerRadius = EvaluateLocalInnerRadiusCore(in config, reliefSeed, dir);
        if (r < localInnerRadius)
        {
            if (config.InnerRadius >= 100.0f &&
                EvaluateArchOverhangSdf(new Vector3(px, py, pz), localInnerRadius, r, reliefSeed) <= 0.0f)
            {
                return true;
            }
            return false;
        }

        float depthFromInner = r - localInnerRadius;
        float distFromOuter = config.OuterRadius - r;
        if (distFromOuter <= config.BedrockLayerThickness)
        {
            return true;
        }

        if (config.CavernThreshold > 0.0f &&
            depthFromInner >= CavernMarginFromInner &&
            distFromOuter >= config.BedrockLayerThickness + 0.5f)
        {
            ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_caverns"u8);
            float wormA = DeterministicNoise3D.OctaveNoise3D(
                cavernSeed,
                px * 0.09f,
                py * 0.09f,
                pz * 0.09f,
                octaves: 3);
            float pocketGate = DeterministicNoise3D.Noise3D(
                cavernSeed ^ 0x517CC1B727220A95UL,
                px * 0.055f,
                py * 0.055f,
                pz * 0.055f);

            if (pocketGate > 0.12f && MathF.Abs(wormA) < config.CavernThreshold)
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
        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_relief"u8);
        return EvaluateLocalInnerRadiusCore(in config, reliefSeed, radialDirection);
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
        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_relief"u8);
        ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_caverns"u8);
        ulong mineralSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_minerals"u8);
        ulong moistureSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_moisture"u8);

        return EvaluateVoxelWithSeeds(
            in config,
            reliefSeed,
            cavernSeed,
            mineralSeed,
            moistureSeed,
            worldX, worldY, worldZ,
            out isInnerCavity,
            out isMantleCavern,
            out _,
            out _);
    }

    /// <summary>
    /// Evaluates the deterministic regional biome, mountain range factor (<c>0..1</c>), moisture, and temperature
    /// at a unit radial direction on the Hollow Earth sphere. Allocates 0 bytes.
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
        ulong reliefSeed = config.Seed ^ 0x4E67C6A7B8F91D23UL;
        float freqScale = config.InnerRadius >= 1500.0f ? MathF.Sqrt(config.InnerRadius / 420.0f) : 1.0f;

        mountainFactor01 = EvaluateMountainRange01(reliefSeed, dir, freqScale);
        moisture01 = Math.Clamp(
            0.50f + 0.50f * DeterministicNoise3D.OctaveNoise3D(
                reliefSeed ^ 0x94D049BB133111EBUL,
                dir.X * (2.1f * freqScale), dir.Y * (2.1f * freqScale), dir.Z * (2.1f * freqScale),
                octaves: 3, persistence: 0.5f, lacunarity: 2.0f),
            0.0f, 1.0f);
        temperature01 = Math.Clamp(
            0.50f + 0.50f * DeterministicNoise3D.OctaveNoise3D(
                reliefSeed ^ 0xBF58476D1CE4E5B9UL,
                dir.X * (1.85f * freqScale), dir.Y * (1.85f * freqScale), dir.Z * (1.85f * freqScale),
                octaves: 3, persistence: 0.5f, lacunarity: 2.0f),
            0.0f, 1.0f);

        if (mountainFactor01 >= 0.42f)
        {
            return temperature01 > 0.68f ? HollowBiomeKind.VolcanicBasalt : HollowBiomeKind.AlpinePeaks;
        }

        if (moisture01 > 0.68f && temperature01 < 0.38f)
        {
            return HollowBiomeKind.AmethystCrystalGrove;
        }

        if (temperature01 > 0.66f && moisture01 < 0.42f)
        {
            return HollowBiomeKind.SunlitMesa;
        }

        if (temperature01 > 0.72f && moisture01 >= 0.42f)
        {
            return HollowBiomeKind.VolcanicBasalt;
        }

        if (moisture01 > 0.56f)
        {
            return HollowBiomeKind.EmeraldJungle;
        }

        return HollowBiomeKind.RedwoodHighlands;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateMountainRange01(ulong reliefSeed, Vector3 radialDir, float freqScale = 1.0f)
    {
        // Keep exact cardinal proof spawn axes gentle so players spawn on clear ground,
        // while towering mountain ranges surround the horizon.
        float cardinalClear = MathF.Max(
            MathF.Abs(radialDir.Y),
            MathF.Abs(radialDir.X));
        float spawnMask = Math.Clamp((0.975f - cardinalClear) / 0.12f, 0.0f, 1.0f);

        ulong mSeed = reliefSeed ^ 0x5555555555555555UL;
        float ridge = 1.0f - MathF.Abs(DeterministicNoise3D.OctaveNoise3D(
            mSeed,
            radialDir.X * (2.35f * freqScale),
            radialDir.Y * (2.35f * freqScale),
            radialDir.Z * (2.35f * freqScale),
            octaves: 4,
            persistence: 0.52f,
            lacunarity: 2.05f));
        float belt = DeterministicNoise3D.Noise3D(
            mSeed ^ 0x243F6A8885A308D3UL,
            radialDir.X * (1.45f * freqScale),
            radialDir.Y * (1.45f * freqScale),
            radialDir.Z * (1.45f * freqScale));
        float beltMask = Math.Clamp((belt + 0.15f) / 0.65f, 0.0f, 1.0f);
        float sharpened = MathF.Pow(Math.Clamp(ridge, 0.0f, 1.0f), 2.35f);
        return Math.Clamp(sharpened * beltMask * spawnMask, 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateLocalInnerRadiusCore(in HollowSphereConfig config, ulong reliefSeed, Vector3 radialDir)
    {
        if (config.ReliefAmplitude <= 0.0f)
        {
            return config.InnerRadius;
        }

        float f = config.ReliefFrequency;
        float n = DeterministicNoise3D.OctaveNoise3D(
            reliefSeed,
            radialDir.X * f,
            radialDir.Y * f,
            radialDir.Z * f,
            octaves: 4,
            persistence: 0.5f,
            lacunarity: 2.0f);

        float offset = n * config.ReliefAmplitude;

        // Full-scale Hollow Earth (420m+ inner sphere): Overworld biome adaptation
        // with 400% verticality multifractal ridges, spires, steep canyon walls, and terraced plateaus.
        if (config.InnerRadius >= 100.0f)
        {
            ulong ridgeSeed = reliefSeed ^ 0xA24BAED4963EE407UL;
            float ridgeRaw = DeterministicNoise3D.OctaveNoise3D(
                ridgeSeed,
                radialDir.X * (f * 0.85f),
                radialDir.Y * (f * 0.85f),
                radialDir.Z * (f * 0.85f),
                octaves: 3,
                persistence: 0.5f,
                lacunarity: 2.0f);
            float ridge01 = 1.0f - MathF.Abs(ridgeRaw);
            float ridgeCubed = ridge01 * ridge01 * ridge01;

            float spireRaw = DeterministicNoise3D.OctaveNoise3D(
                ridgeSeed ^ 0x517CC1B727220A95UL,
                radialDir.X * (f * 2.15f),
                radialDir.Y * (f * 2.15f),
                radialDir.Z * (f * 2.15f),
                octaves: 3,
                persistence: 0.55f,
                lacunarity: 2.1f);
            float spire01 = 1.0f - MathF.Abs(spireRaw);
            float spireSharp = spire01 * spire01 * spire01;

            float ridgeBoost =
                ((ridgeCubed - 0.16f) * (config.ReliefAmplitude * 0.52f)) +
                (spireSharp * ridge01 * (config.ReliefAmplitude * 0.45f));

            // Meandering canyon river channels carved radially outward into the crust
            ulong riverSeed = reliefSeed ^ 0x9FB21C651E98DF25UL;
            float riverWarp = DeterministicNoise3D.Noise3D(
                riverSeed,
                radialDir.X * (f * 0.55f),
                radialDir.Y * (f * 0.55f),
                radialDir.Z * (f * 0.55f));
            float riverChannel = MathF.Abs(riverWarp);
            float canyonScale = Math.Clamp(config.ReliefAmplitude / 18.0f, 1.0f, 4.5f);
            float riverCarve = 0.0f;
            if (riverChannel < 0.14f)
            {
                float t = 1.0f - (riverChannel / 0.14f);
                float wallProfile = t * (0.35f + (0.65f * t));
                riverCarve = wallProfile * (5.2f * canyonScale);
            }

            // Broad lowland lake basins
            float lakeNoise = DeterministicNoise3D.Noise3D(
                riverSeed ^ 0x3C6EF372FE94F82AUL,
                radialDir.X * (f * 0.35f),
                radialDir.Y * (f * 0.35f),
                radialDir.Z * (f * 0.35f));
            if (lakeNoise > 0.32f)
            {
                float lt = (lakeNoise - 0.32f) / 0.68f;
                riverCarve += lt * lt * (4.5f * canyonScale);
            }

            // Multi-tier smooth-stepped travertine / canyon-wall terraces
            float terraceStepMeters = Math.Clamp(config.ReliefAmplitude * 0.16f, 4.8f, 22.0f);
            float baseOffset = (offset * 0.72f) - ridgeBoost;
            float tierScaled = baseOffset / terraceStepMeters;
            float tierFloor = MathF.Floor(tierScaled);
            float tierFrac = tierScaled - tierFloor;
            // Smoothstep plateau with steep cliff risers (0..0.72 flat shelf, 0.72..1.0 steep riser)
            float riserT = Math.Clamp((tierFrac - 0.72f) / 0.28f, 0.0f, 1.0f);
            float smoothRiser = riserT * riserT * (3.0f - 2.0f * riserT);
            float terracedOffset = (tierFloor + smoothRiser) * terraceStepMeters;

            offset = (baseOffset * 0.32f) + (terracedOffset * 0.68f) + riverCarve;

            // Giant surface-world-style mountain ranges & jagged spires soaring inward toward the center sun
            float freqScale = config.InnerRadius >= 1500.0f ? MathF.Sqrt(config.InnerRadius / 420.0f) : 1.0f;
            float mountain01 = EvaluateMountainRange01(reliefSeed, radialDir, freqScale);
            if (mountain01 > 0.20f)
            {
                float peakT = Math.Clamp((mountain01 - 0.20f) / 0.80f, 0.0f, 1.0f);
                float maxPeak = config.InnerRadius >= 1500.0f ? 360.0f : 140.0f;
                float spireMultiplier = 1.0f + (spireSharp * 0.35f);
                float mountainHeight = peakT * peakT * maxPeak * spireMultiplier;
                offset -= mountainHeight;
            }
        }

        float localR = config.InnerRadius + offset;
        float maxInwardReach = MathF.Max(config.ReliefAmplitude * 1.65f, config.InnerRadius >= 1500.0f ? 380.0f : 155.0f);
        float minSafe = MathF.Max(4.0f, config.InnerRadius - maxInwardReach);
        float maxSafe = config.OuterRadius - MathF.Max(3.5f, config.BedrockLayerThickness + 1.0f);
        return Math.Clamp(localR, minSafe, maxSafe);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateArchOverhangSdf(Vector3 worldPos, float localInnerRadius, float r, ulong reliefSeed)
    {
        float heightAbove = localInnerRadius - r;
        if (heightAbove <= -2.5f || heightAbove >= 15.0f)
        {
            return 100.0f;
        }

        ulong archSeed = reliefSeed ^ 0x6A09E667F3BCC909UL;
        float archField = DeterministicNoise3D.Noise3D(archSeed, worldPos.X * 0.032f, worldPos.Y * 0.032f, worldPos.Z * 0.032f);
        float archRibbon = MathF.Abs(DeterministicNoise3D.Noise3D(archSeed ^ 0xBB67AE8584CAA73BUL, worldPos.X * 0.055f, worldPos.Y * 0.055f, worldPos.Z * 0.055f));
        if (archField < 0.44f || archRibbon > 0.14f)
        {
            return 100.0f;
        }

        float archSpan01 = Math.Clamp((archField - 0.44f) / 0.26f, 0.0f, 1.0f);
        float bandCenter = archSpan01 * 9.5f;
        float halfThick = 1.65f + (1.0f - archSpan01) * 2.4f;
        float verticalSdf = MathF.Abs(heightAbove - bandCenter) - halfThick;
        float ribbonSdf = (archRibbon - 0.14f) * 14.0f;
        return MathF.Max(verticalSdf, ribbonSdf);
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

        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_relief"u8);
        ulong wfSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_waterfalls"u8);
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

            float rCenter = EvaluateLocalInnerRadiusCore(in config, reliefSeed, dir);
            Vector3 refAxis = MathF.Abs(dir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            Vector3 tanA = Vector3.Normalize(Vector3.Cross(refAxis, dir));
            Vector3 tanB = Vector3.Cross(dir, tanA);

            float maxDrop = 0.0f;
            Vector3 bestOutwardTan = tanA;
            for (int k = 0; k < 4; k++)
            {
                Vector3 stepDir = k switch { 0 => tanA, 1 => -tanA, 2 => tanB, _ => -tanB };
                Vector3 probeDir = Vector3.Normalize(dir + stepDir * (7.0f / config.InnerRadius));
                float rProbe = EvaluateLocalInnerRadiusCore(in config, reliefSeed, probeDir);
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
                    float rStep2 = EvaluateLocalInnerRadiusCore(in config, reliefSeed, stepDir2);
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
        ulong reliefSeed,
        ulong cavernSeed,
        ulong mineralSeed,
        ulong moistureSeed,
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

        float localInnerRadius = EvaluateLocalInnerRadiusCore(in config, reliefSeed, dir);
        bool isOverworld = config.InnerRadius >= 100.0f;
        float waterTableRadius = config.InnerRadius + 0.35f;

        if (r < localInnerRadius)
        {
            isInnerCavity = true;
            isMantleCavern = false;
            isSoilSurface = false;

            if (isOverworld)
            {
                // Surface lakes, river channels & terraced rimstone ponds
                float terraceBowl = DeterministicNoise3D.Noise3D(
                    reliefSeed ^ 0x517CC1B727220A95UL,
                    dir.X * 14.0f,
                    dir.Y * 14.0f,
                    dir.Z * 14.0f);
                bool isTerracePond = terraceBowl > 0.56f && r >= localInnerRadius - 0.35f && r <= localInnerRadius + 1.15f;

                if ((localInnerRadius > waterTableRadius && r >= waterTableRadius) || isTerracePond)
                {
                    return Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 294, bioluminescence: 64, fluidVolume: 255);
                }

                // Natural stone arches & mossy cliff overhangs
                if (EvaluateArchOverhangSdf(new Vector3(px, py, pz), localInnerRadius, r, reliefSeed) <= 0.0f)
                {
                    return Voxel.CreateSolid(MaterialId.SoilLoam, Voxel.StandardRoomTemperatureK);
                }

                // Lush bioluminescent ground moss/fungus tufts (smooth multi-tier trees are rendered by RadialFloraField)
                float heightAboveGround = localInnerRadius - r;
                if (localInnerRadius <= waterTableRadius - 0.4f && heightAboveGround > 0.02f && heightAboveGround <= 0.95f)
                {
                    ulong floraSeed = reliefSeed ^ 0xD6E8FEB86659FD93UL;
                    float tuftNoise = DeterministicNoise3D.Noise3D(
                        floraSeed ^ 0x3C6EF372FE94F82AUL,
                        px * 0.45f,
                        py * 0.45f,
                        pz * 0.45f);
                    if (tuftNoise > 0.58f)
                    {
                        HollowBiomeKind tuftBiome = EvaluateBiomeAt(in config, dir, out _, out _, out _);
                        if (tuftBiome != HollowBiomeKind.VolcanicBasalt && tuftBiome != HollowBiomeKind.SunlitMesa)
                        {
                            if (tuftBiome == HollowBiomeKind.AmethystCrystalGrove)
                            {
                                return Voxel.CreateSolid(MaterialId.SoilHumus, Voxel.StandardRoomTemperatureK);
                            }

                            return Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus, Voxel.StandardRoomTemperatureK, bioluminescence: 145);
                        }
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
        if (config.CavernThreshold > 0.0f &&
            depthFromInner >= CavernMarginFromInner &&
            distFromOuter >= config.BedrockLayerThickness + 0.5f)
        {
            float wormA = DeterministicNoise3D.OctaveNoise3D(
                cavernSeed,
                px * 0.09f,
                py * 0.09f,
                pz * 0.09f,
                octaves: 3);
            float pocketGate = DeterministicNoise3D.Noise3D(
                cavernSeed ^ 0x517CC1B727220A95UL,
                px * 0.055f,
                py * 0.055f,
                pz * 0.055f);

            if (pocketGate > 0.12f && MathF.Abs(wormA) < config.CavernThreshold)
            {
                isMantleCavern = true;
                isSoilSurface = false;
                return Voxel.Air;
            }
        }

        isMantleCavern = false;

        // Inner living surface crust: soil/humus capable of radial grass/moss growth, with occasional rock crags.
        if (depthFromInner < config.SoilLayerThickness)
        {
            float crag = DeterministicNoise3D.Noise3D(mineralSeed, px * 0.16f, py * 0.16f, pz * 0.16f);
            float moistureNoise = DeterministicNoise3D.Noise3D(moistureSeed, px * 0.07f, py * 0.07f, pz * 0.07f);
            float moisture01 = Math.Clamp(0.55f + (moistureNoise * 0.35f), 0.10f, 0.95f);
            HollowBiomeKind biome = isOverworld ? EvaluateBiomeAt(in config, dir, out _, out _, out _) : HollowBiomeKind.EmeraldJungle;

            if (crag > 0.58f)
            {
                isSoilSurface = false;
                var rockSliders = new VoxelSliderVector(moisture01 * 0.4f, 0.0f, 0.65f);
                if (isOverworld)
                {
                    if (crag > 0.78f) return Voxel.CreateSolid(MaterialId.OreNativeGold, Voxel.StandardRoomTemperatureK, 0, rockSliders);
                    if (crag > 0.70f)
                    {
                        if (biome == HollowBiomeKind.AmethystCrystalGrove)
                        {
                            return Voxel.CreateSolid(MaterialId.RockBasalt, Voxel.StandardRoomTemperatureK, 0, rockSliders);
                        }
                        if (biome == HollowBiomeKind.VolcanicBasalt)
                        {
                            return Voxel.CreateSolid(MaterialId.RockBasalt, (ushort)(Voxel.StandardRoomTemperatureK + 28), 0, rockSliders);
                        }
                        if (biome == HollowBiomeKind.SunlitMesa)
                        {
                            return Voxel.CreateSolid(MaterialId.RockSandstone, Voxel.StandardRoomTemperatureK, 0, rockSliders);
                        }
                        return Voxel.CreateSolid(MaterialId.GemCrystal, Voxel.StandardRoomTemperatureK, bioluminescence: 165, rockSliders);
                    }
                    if (crag > 0.64f) return Voxel.CreateSolid(MaterialId.OreHematite, Voxel.StandardRoomTemperatureK, 0, rockSliders);
                }
                return Voxel.CreateSolid(MaterialId.RockLimestone, Voxel.StandardRoomTemperatureK, 0, rockSliders);
            }

            if (isOverworld)
            {
                float inwardHeight = config.InnerRadius - localInnerRadius;
                float rockPeakStart = MathF.Max(38.0f, config.ReliefAmplitude * 0.55f);
                float snowPeakStart = MathF.Max(50.0f, config.ReliefAmplitude * 0.88f);
                if (inwardHeight > rockPeakStart)
                {
                    isSoilSurface = false;
                    if (biome == HollowBiomeKind.VolcanicBasalt)
                    {
                        MaterialId volcMat = inwardHeight > 54.0f ? MaterialId.RockObsidian : MaterialId.RockBasalt;
                        return Voxel.CreateSolid(volcMat, (ushort)(Voxel.StandardRoomTemperatureK + 42));
                    }

                    if (biome == HollowBiomeKind.AlpinePeaks && inwardHeight > snowPeakStart)
                    {
                        MaterialId peakMat = crag > 0.25f ? MaterialId.SolidIce : MaterialId.SolidSnow;
                        return Voxel.CreateSolid(peakMat, (ushort)(Voxel.StandardRoomTemperatureK - 20));
                    }

                    return Voxel.CreateSolid(MaterialId.RockGranite, Voxel.StandardRoomTemperatureK);
                }

                if (biome == HollowBiomeKind.SunlitMesa)
                {
                    isSoilSurface = depthFromInner < 1.5f;
                    MaterialId mesaMat = depthFromInner < 1.5f ? MaterialId.SoilSand : MaterialId.RockSandstone;
                    return Voxel.CreateSolid(mesaMat, Voxel.StandardRoomTemperatureK);
                }

                if (biome == HollowBiomeKind.VolcanicBasalt)
                {
                    isSoilSurface = false;
                    MaterialId basaltMat = crag > 0.20f ? MaterialId.RockObsidian : MaterialId.RockBasalt;
                    return Voxel.CreateSolid(basaltMat, (ushort)(Voxel.StandardRoomTemperatureK + 28));
                }

                if (biome == HollowBiomeKind.AmethystCrystalGrove && crag > 0.32f)
                {
                    isSoilSurface = false;
                    return Voxel.CreateSolid(MaterialId.RockLimestone, Voxel.StandardRoomTemperatureK);
                }
            }

            isSoilSurface = true;
            MaterialId soilMat = crag < -0.20f ? MaterialId.SoilHumus : MaterialId.SoilLoam;
            float gravel01 = Math.Clamp(0.15f + (crag * 0.25f), 0.02f, 0.45f);
            var soilSliders = new VoxelSliderVector(moisture01, floraGrowth01: 0.0f, aggregateGravel01: gravel01);
            return Voxel.CreateSolid(soilMat, Voxel.StandardRoomTemperatureK, 0, soilSliders);
        }

        isSoilSurface = false;

        // Stratified shell rock + mineral/crystal veins toward outer crust.
        float shellSpan = MathF.Max(1.0f, config.OuterRadius - localInnerRadius - config.BedrockLayerThickness);
        float shellProgress = Math.Clamp(depthFromInner / shellSpan, 0.0f, 1.0f);

        float veinNoise = DeterministicNoise3D.Noise3D(mineralSeed ^ 0x9E3779B97F4A7C15UL, px * 0.19f, py * 0.19f, pz * 0.19f);
        if (veinNoise > 0.62f)
        {
            HollowBiomeKind subBiome = isOverworld ? EvaluateBiomeAt(in config, dir, out _, out _, out _) : HollowBiomeKind.EmeraldJungle;
            if (subBiome == HollowBiomeKind.AmethystCrystalGrove)
            {
                return Voxel.CreateSolid(MaterialId.RockLimestone, Voxel.StandardRoomTemperatureK);
            }
            if (subBiome == HollowBiomeKind.VolcanicBasalt)
            {
                return Voxel.CreateSolid(MaterialId.RockObsidian, Voxel.StandardRoomTemperatureK);
            }
            if (subBiome == HollowBiomeKind.SunlitMesa)
            {
                return Voxel.CreateSolid(MaterialId.RockSandstone, Voxel.StandardRoomTemperatureK);
            }
            return Voxel.CreateSolid(MaterialId.GemCrystal, Voxel.StandardRoomTemperatureK, bioluminescence: 180);
        }
        if (veinNoise < -0.60f)
        {
            return Voxel.CreateSolid(MaterialId.OreHematite, Voxel.StandardRoomTemperatureK);
        }

        MaterialId rockMat = shellProgress < 0.35f
            ? MaterialId.RockLimestone
            : (shellProgress < 0.72f ? MaterialId.RockGranite : MaterialId.RockBasalt);

        ushort rockTemp = (ushort)(Voxel.StandardRoomTemperatureK + (int)(shellProgress * 12.0f));
        return Voxel.CreateSolid(rockMat, rockTemp);
    }
}
