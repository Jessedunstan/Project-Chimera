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
/// Configuration for carving a mini spherical portal planetoid inside <see cref="VoxelWorld"/>.
/// Pure C# unmanaged struct; <see cref="Radius"/> is clamped to <c>50m..300m</c> and
/// <see cref="GravitySign"/> defaults to <c>-1.0f</c> (inward gravity toward <see cref="SphereCenter"/>).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct PlanetoidConfig : IEquatable<PlanetoidConfig>
{
    public const float MinRadius = 50.0f;
    public const float MinFloatingRadius = 16.0f;
    public const float MaxRadius = 300.0f;

    public readonly ulong Seed;
    public readonly Vector3 SphereCenter;
    public readonly float Radius;
    public readonly float CoreRadius;
    public readonly float ReliefAmplitude;
    public readonly float ReliefFrequency;
    public readonly float SoilLayerThickness;
    public readonly float CavernThreshold;
    public readonly float GravitySign;
    public readonly bool HasSolidCore;

    public float EffectiveOuterRadius => Radius + ReliefAmplitude;

    public static PlanetoidConfig Default => new(
        seed: HollowEarthSeedMirror.CanonicalTestSeed,
        sphereCenter: Vector3.Zero,
        radius: 50.0f,
        hasSolidCore: true,
        coreRadius: 8.0f,
        reliefAmplitude: 3.25f,
        reliefFrequency: 2.8f,
        soilLayerThickness: 3.0f,
        cavernThreshold: 0.085f,
        gravitySign: -1.0f);

    public static PlanetoidConfig CreateDestructibleCore(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default,
        float radius = 50.0f,
        float reliefAmplitude = 3.0f,
        float cavernThreshold = 0.08f) => new(
        seed: seed,
        sphereCenter: sphereCenter,
        radius: radius,
        hasSolidCore: false,
        coreRadius: 0.0f,
        reliefAmplitude: reliefAmplitude,
        reliefFrequency: 2.8f,
        soilLayerThickness: 3.0f,
        cavernThreshold: cavernThreshold,
        gravitySign: -1.0f);

    /// <summary>
    /// Creates a compact destructible floating planetoid configuration (<c>16m..300m</c> radius, e.g. <c>26m..42m</c>)
    /// suitable for suspension inside the 420m Hollow Earth cavity.
    /// </summary>
    public static PlanetoidConfig CreateFloating(
        ulong seed,
        Vector3 sphereCenter,
        float radius,
        float reliefAmplitude = 2.4f,
        float reliefFrequency = 2.8f,
        float soilLayerThickness = 2.5f,
        float cavernThreshold = 0.08f,
        bool hasSolidCore = false,
        float coreRadius = 0.0f) => new(
        seed: seed,
        sphereCenter: sphereCenter,
        radius: radius,
        hasSolidCore: hasSolidCore,
        coreRadius: coreRadius,
        reliefAmplitude: reliefAmplitude,
        reliefFrequency: reliefFrequency,
        soilLayerThickness: soilLayerThickness,
        cavernThreshold: cavernThreshold,
        gravitySign: -1.0f,
        allowCompactFloatingRadius: true);

    public PlanetoidConfig WithCenter(Vector3 sphereCenter) => new(
        seed: Seed,
        sphereCenter: sphereCenter,
        radius: Radius,
        hasSolidCore: HasSolidCore,
        coreRadius: CoreRadius,
        reliefAmplitude: ReliefAmplitude,
        reliefFrequency: ReliefFrequency,
        soilLayerThickness: SoilLayerThickness,
        cavernThreshold: CavernThreshold,
        gravitySign: GravitySign,
        allowCompactFloatingRadius: Radius < MinRadius);

    public PlanetoidConfig(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default,
        float radius = 50.0f,
        bool hasSolidCore = true,
        float coreRadius = 8.0f,
        float reliefAmplitude = 3.25f,
        float reliefFrequency = 2.8f,
        float soilLayerThickness = 3.0f,
        float cavernThreshold = 0.085f,
        float gravitySign = -1.0f,
        bool allowCompactFloatingRadius = false)
    {
        float minR = allowCompactFloatingRadius ? MinFloatingRadius : MinRadius;
        float clampedRadius = float.IsFinite(radius)
            ? Math.Clamp(radius, minR, MaxRadius)
            : minR;

        Seed = seed;
        SphereCenter = sphereCenter;
        Radius = clampedRadius;
        HasSolidCore = hasSolidCore;
        CoreRadius = hasSolidCore
            ? Math.Clamp(float.IsFinite(coreRadius) ? coreRadius : 8.0f, 2.0f, clampedRadius * 0.40f)
            : Math.Clamp(float.IsFinite(coreRadius) ? coreRadius : 0.0f, 0.0f, clampedRadius * 0.25f);
        ReliefAmplitude = Math.Clamp(
            float.IsFinite(reliefAmplitude) ? reliefAmplitude : 3.25f,
            0.0f,
            clampedRadius * 0.22f);
        ReliefFrequency = MathF.Max(0.25f, float.IsFinite(reliefFrequency) ? reliefFrequency : 2.8f);
        SoilLayerThickness = Math.Clamp(
            float.IsFinite(soilLayerThickness) ? soilLayerThickness : 3.0f,
            1.0f,
            MathF.Max(1.0f, clampedRadius * 0.15f));
        CavernThreshold = Math.Clamp(
            float.IsFinite(cavernThreshold) ? cavernThreshold : 0.085f,
            0.0f,
            0.35f);
        GravitySign = (float.IsFinite(gravitySign) && gravitySign > 0.0f) ? 1.0f : -1.0f;
    }

    public bool Equals(PlanetoidConfig other) =>
        Seed == other.Seed &&
        SphereCenter.Equals(other.SphereCenter) &&
        Radius.Equals(other.Radius) &&
        HasSolidCore == other.HasSolidCore &&
        CoreRadius.Equals(other.CoreRadius) &&
        ReliefAmplitude.Equals(other.ReliefAmplitude) &&
        ReliefFrequency.Equals(other.ReliefFrequency) &&
        SoilLayerThickness.Equals(other.SoilLayerThickness) &&
        CavernThreshold.Equals(other.CavernThreshold) &&
        GravitySign.Equals(other.GravitySign);

    public override bool Equals(object? obj) => obj is PlanetoidConfig other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(Seed, SphereCenter, Radius, HasSolidCore, CoreRadius, ReliefAmplitude, GravitySign);
}

/// <summary>
/// Unmanaged summary receipt produced by <see cref="PlanetoidGenerator.Carve"/> or <see cref="PlanetoidGenerator.CarveChunk"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct PlanetoidCarveReceipt
{
    public readonly ulong Seed;
    public readonly Vector3 SphereCenter;
    public readonly ChunkCoord MinChunk;
    public readonly ChunkCoord MaxChunk;
    public readonly int ChunkCount;
    public readonly long SolidVoxelCount;
    public readonly long ExteriorAirVoxelCount;
    public readonly long CaveVoxelCount;
    public readonly long SurfaceBiomeVoxelCount;
    public readonly long CoreVoxelCount;

    public PlanetoidCarveReceipt(
        ulong seed,
        Vector3 sphereCenter,
        ChunkCoord minChunk,
        ChunkCoord maxChunk,
        int chunkCount,
        long solidVoxelCount,
        long exteriorAirVoxelCount,
        long caveVoxelCount,
        long surfaceBiomeVoxelCount,
        long coreVoxelCount)
    {
        Seed = seed;
        SphereCenter = sphereCenter;
        MinChunk = minChunk;
        MaxChunk = maxChunk;
        ChunkCount = chunkCount;
        SolidVoxelCount = solidVoxelCount;
        ExteriorAirVoxelCount = exteriorAirVoxelCount;
        CaveVoxelCount = caveVoxelCount;
        SurfaceBiomeVoxelCount = surfaceBiomeVoxelCount;
        CoreVoxelCount = coreVoxelCount;
    }
}

/// <summary>
/// Encapsulates a carved Spherical Portal Planetoid <see cref="VoxelWorld"/> with a smooth
/// <see cref="DualContourMesher"/> and reusable <see cref="ChunkMeshDataPool"/>.
/// </summary>
public sealed class PlanetoidWorld
{
    public PlanetoidConfig Config { get; }
    public PlanetoidCarveReceipt CarveReceipt { get; }
    public VoxelWorld World { get; }
    public DualContourMesher Mesher { get; }
    public ChunkMeshDataPool MeshPool { get; }

    public PlanetoidWorld(
        PlanetoidConfig config,
        PlanetoidCarveReceipt carveReceipt,
        VoxelWorld world,
        DualContourMesher mesher,
        ChunkMeshDataPool meshPool)
    {
        Config = config;
        CarveReceipt = carveReceipt;
        World = world;
        Mesher = mesher;
        MeshPool = meshPool;
    }
}

/// <summary>
/// Deterministic 3D Mini Spherical Portal Planet generator (<c>REQ-PRT-01</c>).
/// Carves a <c>50m..300m</c> radius destructible voxel sphere with latitude/relief surface biomes
/// (polar snow/ice, temperate humus/loam, equatorial sand), subsurface rock strata, procedural caves,
/// and optional indestructible <see cref="MaterialId.RockSlade"/> or destructible core.
/// Zero Godot references; 0-byte steady-state allocation in SDF/sampling helpers.
/// </summary>
public static class PlanetoidGenerator
{
    private const float VoxelCenterOffset = 0.5f;
    private const float CaveMarginFromSurface = 3.5f;
    private const float MaxEagerCarveRadius = 90.0f;

    /// <summary>
    /// Creates a fresh <see cref="VoxelWorld"/> and eagerly carves a compact planetoid (<c>EffectiveOuterRadius &lt;= 90m</c>).
    /// For larger planetoids (up to <c>300m</c>), use <see cref="CreateStreamingWorld"/> + <see cref="CarveChunk"/>.
    /// </summary>
    public static PlanetoidWorld CreateCarvedWorld(in PlanetoidConfig config)
    {
        var world = new VoxelWorld
        {
            Stratigraphy = null
        };

        PlanetoidCarveReceipt receipt = Carve(world, in config);
        var mesher = new DualContourMesher(stratigraphy: null);
        var meshPool = new ChunkMeshDataPool(maxCapacity: 256);
        return new PlanetoidWorld(config, receipt, world, mesher, meshPool);
    }

    /// <summary>
    /// Creates a lazy/streaming <see cref="PlanetoidWorld"/> supporting <c>50m..300m</c> radii
    /// without eagerly allocating the full planet volume. Stream chunks via <see cref="CarveChunk"/>.
    /// </summary>
    public static PlanetoidWorld CreateStreamingWorld(in PlanetoidConfig config)
    {
        var world = new VoxelWorld
        {
            StreamsChunks = true,
            Stratigraphy = null
        };

        var receipt = new PlanetoidCarveReceipt(
            config.Seed,
            config.SphereCenter,
            default,
            default,
            chunkCount: 0,
            solidVoxelCount: 0,
            exteriorAirVoxelCount: 0,
            caveVoxelCount: 0,
            surfaceBiomeVoxelCount: 0,
            coreVoxelCount: 0);

        var mesher = new DualContourMesher(stratigraphy: null);
        var meshPool = new ChunkMeshDataPool(maxCapacity: 256);
        return new PlanetoidWorld(config, receipt, world, mesher, meshPool);
    }

    /// <summary>
    /// Lazily carves a single <c>16x16x16</c> chunk at <paramref name="coord"/> into <paramref name="world"/>.
    /// </summary>
    public static PlanetoidCarveReceipt CarveChunk(
        VoxelWorld world,
        in PlanetoidConfig config,
        ChunkCoord coord)
    {
        ArgumentNullException.ThrowIfNull(world);

        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_relief"u8);
        ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_caverns"u8);
        ulong mineralSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_minerals"u8);
        ulong moistureSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_moisture"u8);

        CarveChunkWithSeeds(
            world,
            in config,
            coord,
            reliefSeed,
            cavernSeed,
            mineralSeed,
            moistureSeed,
            out long solidCount,
            out long exteriorAirCount,
            out long caveCount,
            out long surfaceBiomeCount,
            out long coreCount);

        return new PlanetoidCarveReceipt(
            config.Seed,
            config.SphereCenter,
            coord,
            coord,
            chunkCount: 1,
            solidCount,
            exteriorAirCount,
            caveCount,
            surfaceBiomeCount,
            coreCount);
    }

    internal static void OverlayPlanetoidIntoChunk(
        VoxelChunk chunk,
        in PlanetoidConfig config,
        Vector3 worldOffsetCorrection,
        int baseX,
        int baseY,
        int baseZ,
        out long solidCount,
        out long caveCount,
        out long surfaceBiomeCount)
    {
        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_relief"u8);
        ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_caverns"u8);
        ulong mineralSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_minerals"u8);
        ulong moistureSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_moisture"u8);

        int offX = (int)MathF.Round(worldOffsetCorrection.X);
        int offY = (int)MathF.Round(worldOffsetCorrection.Y);
        int offZ = (int)MathF.Round(worldOffsetCorrection.Z);

        solidCount = 0;
        caveCount = 0;
        surfaceBiomeCount = 0;

        for (int lz = 0; lz < VoxelChunk.SizeZ; lz++)
        {
            int wz = baseZ + lz + offZ;
            for (int ly = 0; ly < VoxelChunk.SizeY; ly++)
            {
                int wy = baseY + ly + offY;
                for (int lx = 0; lx < VoxelChunk.SizeX; lx++)
                {
                    int wx = baseX + lx + offX;
                    Voxel voxel = EvaluateVoxelWithSeeds(
                        in config,
                        reliefSeed,
                        cavernSeed,
                        mineralSeed,
                        moistureSeed,
                        wx, wy, wz,
                        out bool isExteriorAir,
                        out bool isCaveAir,
                        out bool isSurfaceBiome,
                        out _);

                    if (isExteriorAir)
                    {
                        continue;
                    }

                    if (voxel.IsSolid)
                    {
                        chunk.SetVoxel(lx, ly, lz, in voxel);
                        solidCount++;
                        if (isSurfaceBiome)
                        {
                            surfaceBiomeCount++;
                        }
                    }
                    else if (isCaveAir)
                    {
                        Voxel existing = chunk.GetVoxel(lx, ly, lz);
                        if (!existing.IsSolid)
                        {
                            chunk.SetVoxel(lx, ly, lz, Voxel.Air);
                        }
                        caveCount++;
                    }
                }
            }
        }

        chunk.IsDirty = true;
    }

    /// <summary>
    /// Eagerly carves a planetoid across all chunks covering <see cref="PlanetoidConfig.EffectiveOuterRadius"/> + 2.
    /// </summary>
    public static PlanetoidCarveReceipt Carve(VoxelWorld world, in PlanetoidConfig config)
    {
        ArgumentNullException.ThrowIfNull(world);

        float effectiveRadius = config.EffectiveOuterRadius;
        if (effectiveRadius > MaxEagerCarveRadius)
        {
            throw new InvalidOperationException(
                $"EffectiveOuterRadius ({effectiveRadius:F1}m) exceeds eager Carve() limit ({MaxEagerCarveRadius:F1}m). " +
                "Use CreateStreamingWorld() and CarveChunk() to stream up to 300m planetoids lazily.");
        }

        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_relief"u8);
        ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_caverns"u8);
        ulong mineralSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_minerals"u8);
        ulong moistureSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_moisture"u8);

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
        long exteriorAirCount = 0;
        long caveCount = 0;
        long surfaceBiomeCount = 0;
        long coreCount = 0;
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
                        out long cCave,
                        out long cSurf,
                        out long cCore);

                    solidCount += cSolid;
                    exteriorAirCount += cAir;
                    caveCount += cCave;
                    surfaceBiomeCount += cSurf;
                    coreCount += cCore;
                }
            }
        }

        world.MarkAllChunksDirty();

        return new PlanetoidCarveReceipt(
            config.Seed,
            config.SphereCenter,
            minChunk,
            maxChunk,
            chunkCount,
            solidCount,
            exteriorAirCount,
            caveCount,
            surfaceBiomeCount,
            coreCount);
    }

    private static void CarveChunkWithSeeds(
        VoxelWorld world,
        in PlanetoidConfig config,
        ChunkCoord coord,
        ulong reliefSeed,
        ulong cavernSeed,
        ulong mineralSeed,
        ulong moistureSeed,
        out long solidCount,
        out long exteriorAirCount,
        out long caveCount,
        out long surfaceBiomeCount,
        out long coreCount)
    {
        int baseX = coord.X * VoxelChunk.SizeX;
        int baseY = coord.Y * VoxelChunk.SizeY;
        int baseZ = coord.Z * VoxelChunk.SizeZ;
        VoxelChunk chunk = world.GetOrCreateChunk(coord);

        solidCount = 0;
        exteriorAirCount = 0;
        caveCount = 0;
        surfaceBiomeCount = 0;
        coreCount = 0;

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
                        out bool isExteriorAir,
                        out bool isCaveAir,
                        out bool isSurfaceBiome,
                        out bool isCore);

                    chunk.SetVoxel(lx, ly, lz, in voxel);

                    if (voxel.IsSolid)
                    {
                        solidCount++;
                        if (isSurfaceBiome) surfaceBiomeCount++;
                        if (isCore) coreCount++;
                    }
                    else if (isExteriorAir)
                    {
                        exteriorAirCount++;
                    }
                    else if (isCaveAir)
                    {
                        caveCount++;
                    }
                }
            }
        }

        chunk.IsDirty = true;
    }

    /// <summary>
    /// Evaluates the continuous Signed Distance Field (SDF) at <paramref name="worldPos"/> in meters.
    /// Convention matches <see cref="HollowSphereGenerator.EvaluateSdf"/>:
    /// <c>&lt; 0</c> inside solid planetoid rock/soil, <c>0</c> on the smooth surface, <c>&gt; 0</c> in exterior space or caves.
    /// Thus <c>normalize(grad(SDF))</c> points outward from solid into open air. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateSdf(Vector3 worldPos, in PlanetoidConfig config)
    {
        Vector3 offset = worldPos - config.SphereCenter;
        float distSq = offset.LengthSquared();
        float r = distSq > 1e-8f ? MathF.Sqrt(distSq) : 0.0f;
        Vector3 dir = r > 1e-4f ? offset / r : Vector3.UnitX;

        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_relief"u8);
        float localSurfaceR = EvaluateLocalSurfaceRadiusCore(in config, reliefSeed, dir);

        float sphereSdf = r - localSurfaceR; // < 0 inside solid planetoid, > 0 outside in air

        if (config.CavernThreshold > 0.0f)
        {
            float depthFromSurface = localSurfaceR - r;
            float minCaveR = config.HasSolidCore ? (config.CoreRadius + 1.5f) : 3.5f;
            float bandDist = MathF.Min(depthFromSurface - CaveMarginFromSurface, r - minCaveR);

            if (bandDist > -2.0f)
            {
                ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_caverns"u8);
                float wormA = DeterministicNoise3D.OctaveNoise3D(
                    cavernSeed,
                    worldPos.X * 0.085f,
                    worldPos.Y * 0.085f,
                    worldPos.Z * 0.085f,
                    octaves: 3);
                float pocketGate = DeterministicNoise3D.Noise3D(
                    cavernSeed ^ 0x517CC1B727220A95UL,
                    worldPos.X * 0.052f,
                    worldPos.Y * 0.052f,
                    worldPos.Z * 0.052f);

                float gateDist = (pocketGate - 0.12f) * 8.0f;
                float wormDist = (config.CavernThreshold - MathF.Abs(wormA)) * 12.0f;
                float cavernSdf = MathF.Min(bandDist, MathF.Min(gateDist, wormDist));
                sphereSdf = MathF.Max(sphereSdf, cavernSdf);
            }
        }

        return sphereSdf;
    }

    /// <summary>
    /// Computes the smooth unit surface normal <c>normalize(grad(EvaluateSdf))</c> pointing from solid
    /// toward open air (zero +Y bias). Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 EvaluateSdfNormal(Vector3 worldPos, in PlanetoidConfig config, float eps = 0.05f)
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
        return rSq > 1e-8f ? offset / MathF.Sqrt(rSq) : Vector3.UnitX;
    }

    /// <summary>
    /// Fast procedural solidity check at integer voxel coordinates matching <see cref="SamplePlanetoidVoxel"/>.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EvaluateVoxelIsSolid(in PlanetoidConfig config, int wx, int wy, int wz)
    {
        float px = wx + VoxelCenterOffset;
        float py = wy + VoxelCenterOffset;
        float pz = wz + VoxelCenterOffset;

        Vector3 offset = new(
            px - config.SphereCenter.X,
            py - config.SphereCenter.Y,
            pz - config.SphereCenter.Z);

        float distSq = offset.LengthSquared();
        float maxR = config.EffectiveOuterRadius;
        if (distSq > maxR * maxR)
        {
            return false;
        }

        float r = distSq > 1e-8f ? MathF.Sqrt(distSq) : 0.0f;
        Vector3 dir = r > 1e-4f ? offset / r : Vector3.UnitX;

        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_relief"u8);
        float localSurfaceR = EvaluateLocalSurfaceRadiusCore(in config, reliefSeed, dir);
        if (r > localSurfaceR)
        {
            return false;
        }

        if (config.HasSolidCore && r <= config.CoreRadius)
        {
            return true;
        }

        float depthFromSurface = localSurfaceR - r;
        float minCaveR = config.HasSolidCore ? (config.CoreRadius + 1.5f) : 3.5f;
        if (config.CavernThreshold > 0.0f &&
            depthFromSurface >= CaveMarginFromSurface &&
            r >= minCaveR)
        {
            ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_caverns"u8);
            float wormA = DeterministicNoise3D.OctaveNoise3D(
                cavernSeed,
                px * 0.085f,
                py * 0.085f,
                pz * 0.085f,
                octaves: 3);
            float pocketGate = DeterministicNoise3D.Noise3D(
                cavernSeed ^ 0x517CC1B727220A95UL,
                px * 0.052f,
                py * 0.052f,
                pz * 0.052f);

            if (pocketGate > 0.12f && MathF.Abs(wormA) < config.CavernThreshold)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Fast deterministic voxel solidity check at integer world coordinates matching <see cref="SamplePlanetoidVoxel"/>.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsSolidPlanetoidVoxel(in PlanetoidConfig config, int wx, int wy, int wz) =>
        EvaluateVoxelIsSolid(in config, wx, wy, wz);

    /// <summary>
    /// Fast bounding-sphere-culled analytical SDF solidity check at continuous <paramref name="worldPos"/>.
    /// Returns <see langword="true"/> when <paramref name="sdf"/> &lt;= 0 (inside solid planetoid terrain).
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EvaluatePlanetoidSolid(Vector3 worldPos, in PlanetoidConfig config, out float sdf)
    {
        Vector3 offset = worldPos - config.SphereCenter;
        float distSq = offset.LengthSquared();
        float maxR = config.EffectiveOuterRadius;
        if (!float.IsFinite(distSq) || distSq > maxR * maxR)
        {
            sdf = float.IsFinite(distSq) ? MathF.Sqrt(distSq) - maxR : maxR;
            return false;
        }

        sdf = EvaluateSdf(worldPos, in config);
        return sdf <= 0.0f;
    }

    /// <summary>
    /// Evaluates the local outer surface radius along <paramref name="radialDirection"/>.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateLocalSurfaceRadius(in PlanetoidConfig config, Vector3 radialDirection)
    {
        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_relief"u8);
        return EvaluateLocalSurfaceRadiusCore(in config, reliefSeed, radialDirection);
    }

    /// <summary>
    /// Evaluates the local outer surface radius along the radial direction from <see cref="PlanetoidConfig.SphereCenter"/>
    /// to <paramref name="worldPos"/>. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateLocalSurfaceRadiusAt(in PlanetoidConfig config, Vector3 worldPos)
    {
        Vector3 offset = worldPos - config.SphereCenter;
        float lenSq = offset.LengthSquared();
        Vector3 dir = lenSq > 1e-8f ? offset / MathF.Sqrt(lenSq) : Vector3.UnitX;
        return EvaluateLocalSurfaceRadius(in config, dir);
    }

    /// <summary>
    /// Pure deterministic voxel sampler at integer world coordinates. Allocates 0 bytes.
    /// </summary>
    public static Voxel SamplePlanetoidVoxel(
        in PlanetoidConfig config,
        int worldX,
        int worldY,
        int worldZ,
        out bool isExteriorAir,
        out bool isCaveAir)
    {
        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_relief"u8);
        ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_caverns"u8);
        ulong mineralSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_minerals"u8);
        ulong moistureSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_moisture"u8);

        return EvaluateVoxelWithSeeds(
            in config,
            reliefSeed,
            cavernSeed,
            mineralSeed,
            moistureSeed,
            worldX, worldY, worldZ,
            out isExteriorAir,
            out isCaveAir,
            out _,
            out _);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateLocalSurfaceRadiusCore(in PlanetoidConfig config, ulong reliefSeed, Vector3 radialDir)
    {
        if (config.ReliefAmplitude <= 0.0f)
        {
            return config.Radius;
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

        float minSafe = MathF.Max(12.0f, config.Radius - config.ReliefAmplitude);
        float maxSafe = config.Radius + config.ReliefAmplitude;
        return Math.Clamp(config.Radius + (n * config.ReliefAmplitude), minSafe, maxSafe);
    }

    private static Voxel EvaluateVoxelWithSeeds(
        in PlanetoidConfig config,
        ulong reliefSeed,
        ulong cavernSeed,
        ulong mineralSeed,
        ulong moistureSeed,
        int wx,
        int wy,
        int wz,
        out bool isExteriorAir,
        out bool isCaveAir,
        out bool isSurfaceBiome,
        out bool isCore)
    {
        float px = wx + VoxelCenterOffset;
        float py = wy + VoxelCenterOffset;
        float pz = wz + VoxelCenterOffset;

        Vector3 offset = new(
            px - config.SphereCenter.X,
            py - config.SphereCenter.Y,
            pz - config.SphereCenter.Z);

        float distSq = offset.LengthSquared();
        float maxR = config.EffectiveOuterRadius;
        if (distSq > maxR * maxR)
        {
            isExteriorAir = true;
            isCaveAir = false;
            isSurfaceBiome = false;
            isCore = false;
            return Voxel.Air;
        }

        float r = distSq > 1e-8f ? MathF.Sqrt(distSq) : 0.0f;
        Vector3 dir = r > 1e-4f ? offset / r : Vector3.UnitX;

        float localSurfaceR = EvaluateLocalSurfaceRadiusCore(in config, reliefSeed, dir);
        if (r > localSurfaceR)
        {
            isExteriorAir = true;
            isCaveAir = false;
            isSurfaceBiome = false;
            isCore = false;
            return Voxel.Air;
        }

        isExteriorAir = false;

        // Core region (optional indestructible RockSlade core vs destructible dense basalt/crystal core).
        float coreThreshold = config.HasSolidCore ? config.CoreRadius : 3.5f;
        if (r <= coreThreshold)
        {
            isCaveAir = false;
            isSurfaceBiome = false;
            isCore = true;
            if (config.HasSolidCore)
            {
                ushort coreTemp = (ushort)(Voxel.StandardRoomTemperatureK + 28);
                return Voxel.CreateSolid(MaterialId.RockSlade, coreTemp);
            }

            float coreVein = DeterministicNoise3D.Noise3D(mineralSeed ^ 0xA24BAED4963EE407UL, px * 0.25f, py * 0.25f, pz * 0.25f);
            MaterialId destructibleCoreMat = coreVein > 0.45f
                ? MaterialId.GemCrystal
                : (coreVein < -0.45f ? MaterialId.OreHematite : MaterialId.RockBasalt);
            byte bio = destructibleCoreMat == MaterialId.GemCrystal ? (byte)190 : (byte)0;
            return Voxel.CreateSolid(destructibleCoreMat, (ushort)(Voxel.StandardRoomTemperatureK + 22), bio);
        }

        isCore = false;
        float depthFromSurface = localSurfaceR - r;
        float minCaveR = config.HasSolidCore ? (config.CoreRadius + 1.5f) : 3.5f;

        if (config.CavernThreshold > 0.0f &&
            depthFromSurface >= CaveMarginFromSurface &&
            r >= minCaveR)
        {
            float wormA = DeterministicNoise3D.OctaveNoise3D(
                cavernSeed,
                px * 0.085f,
                py * 0.085f,
                pz * 0.085f,
                octaves: 3);
            float pocketGate = DeterministicNoise3D.Noise3D(
                cavernSeed ^ 0x517CC1B727220A95UL,
                px * 0.052f,
                py * 0.052f,
                pz * 0.052f);

            if (pocketGate > 0.12f && MathF.Abs(wormA) < config.CavernThreshold)
            {
                isCaveAir = true;
                isSurfaceBiome = false;
                return Voxel.Air;
            }
        }

        isCaveAir = false;

        // Surface biomes derived from latitude (|dir.Y|), relief elevation, and deterministic moisture noise.
        if (depthFromSurface < config.SoilLayerThickness)
        {
            isSurfaceBiome = true;
            float absLat = MathF.Abs(dir.Y);
            float reliefNormalized = config.ReliefAmplitude > 1e-4f
                ? (localSurfaceR - config.Radius) / config.ReliefAmplitude
                : 0.0f;

            float moistureNoise = DeterministicNoise3D.Noise3D(moistureSeed, dir.X * 3.5f, dir.Y * 3.5f, dir.Z * 3.5f);
            float moisture01 = Math.Clamp(0.50f + (moistureNoise * 0.42f), 0.05f, 0.95f);
            float cragNoise = DeterministicNoise3D.Noise3D(mineralSeed, px * 0.16f, py * 0.16f, pz * 0.16f);

            // Polar snow/ice caps & high alpine ridges (symmetric at +Y and -Y poles).
            if (absLat > 0.72f || (absLat > 0.56f && reliefNormalized > 0.32f))
            {
                MaterialId polarMat = depthFromSurface < 1.35f ? MaterialId.SolidSnow : MaterialId.SolidIce;
                ushort polarTemp = (ushort)(Voxel.StandardRoomTemperatureK - 22);
                return Voxel.CreateSolid(polarMat, polarTemp, 0, new VoxelSliderVector(0.80f, 0.0f, 0.05f));
            }

            // Exposed rocky mountain crags.
            if (cragNoise > 0.58f)
            {
                return Voxel.CreateSolid(
                    MaterialId.RockLimestone,
                    Voxel.StandardRoomTemperatureK,
                    0,
                    new VoxelSliderVector(moisture01 * 0.35f, 0.0f, 0.65f));
            }

            // Arid equatorial sand dunes & sandstone.
            if (absLat < 0.32f && moisture01 < 0.42f)
            {
                MaterialId desertMat = depthFromSurface < 1.8f ? MaterialId.SoilSand : MaterialId.RockSandstone;
                return Voxel.CreateSolid(
                    desertMat,
                    (ushort)(Voxel.StandardRoomTemperatureK + 8),
                    0,
                    new VoxelSliderVector(0.12f, 0.0f, 0.30f));
            }

            // Temperate/subtropical living grass-bearing loam & humus.
            MaterialId soilMat = cragNoise < -0.18f ? MaterialId.SoilHumus : MaterialId.SoilLoam;
            float flora01 = depthFromSurface < 1.25f ? Math.Clamp(moisture01 * 0.95f, 0.2f, 1.0f) : 0.0f;
            float gravel01 = Math.Clamp(0.15f + (cragNoise * 0.20f), 0.02f, 0.45f);
            return Voxel.CreateSolid(
                soilMat,
                Voxel.StandardRoomTemperatureK,
                0,
                new VoxelSliderVector(moisture01, flora01, gravel01));
        }

        isSurfaceBiome = false;

        // Subsurface mantle rock strata + mineral/crystal veins from surface toward core.
        float mantleSpan = MathF.Max(1.0f, localSurfaceR - config.SoilLayerThickness - coreThreshold);
        float depthProgress = Math.Clamp((depthFromSurface - config.SoilLayerThickness) / mantleSpan, 0.0f, 1.0f);

        float veinNoise = DeterministicNoise3D.Noise3D(mineralSeed ^ 0x9E3779B97F4A7C15UL, px * 0.18f, py * 0.18f, pz * 0.18f);
        if (veinNoise > 0.64f)
        {
            return Voxel.CreateSolid(MaterialId.GemCrystal, Voxel.StandardRoomTemperatureK, bioluminescence: 170);
        }
        if (veinNoise < -0.62f)
        {
            return Voxel.CreateSolid(MaterialId.OreHematite, Voxel.StandardRoomTemperatureK);
        }

        MaterialId rockMat = depthProgress < 0.34f
            ? MaterialId.RockLimestone
            : (depthProgress < 0.72f ? MaterialId.RockGranite : MaterialId.RockBasalt);
        ushort rockTemp = (ushort)(Voxel.StandardRoomTemperatureK + (int)(depthProgress * 18.0f));
        return Voxel.CreateSolid(rockMat, rockTemp);
    }
}
