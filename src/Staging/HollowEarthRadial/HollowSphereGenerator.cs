using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;

namespace Chimera.Staging.HollowEarthRadial;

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

    public static HollowSphereConfig Default => new(
        seed: HollowEarthSeedMirror.CanonicalTestSeed,
        sphereCenter: Vector3.Zero,
        innerRadius: 28.0f,
        outerRadius: 38.0f,
        reliefAmplitude: 2.75f,
        reliefFrequency: 2.6f,
        soilLayerThickness: 2.5f,
        bedrockLayerThickness: 2.5f,
        cavernThreshold: 0.085f);

    public HollowSphereConfig(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default,
        float innerRadius = 28.0f,
        float outerRadius = 38.0f,
        float reliefAmplitude = 2.75f,
        float reliefFrequency = 2.6f,
        float soilLayerThickness = 2.5f,
        float bedrockLayerThickness = 2.5f,
        float cavernThreshold = 0.085f)
    {
        if (innerRadius < 8.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(innerRadius), innerRadius, "InnerRadius must be >= 8.0f voxels.");
        }
        if (outerRadius < innerRadius + 4.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(outerRadius), outerRadius, "OuterRadius must be at least InnerRadius + 4.0f voxels.");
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
        CavernThreshold.Equals(other.CavernThreshold);

    public override bool Equals(object? obj) => obj is HollowSphereConfig other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Seed, SphereCenter, InnerRadius, OuterRadius, ReliefAmplitude);
}

/// <summary>
/// Unmanaged summary receipt produced by <see cref="HollowSphereGenerator.Carve"/>.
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

    public HollowSphereCarveReceipt(
        ulong seed,
        Vector3 sphereCenter,
        ChunkCoord minChunk,
        ChunkCoord maxChunk,
        int chunkCount,
        long solidVoxelCount,
        long airCavityVoxelCount,
        long mantleCavernVoxelCount,
        long soilSurfaceVoxelCount)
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

    /// <summary>
    /// Creates a fresh <see cref="VoxelWorld"/>, carves the hollow sphere defined by <paramref name="config"/>,
    /// marks all chunks dirty, and pairs it with a smooth <see cref="DualContourMesher"/> and <see cref="DragonSunLighting"/>.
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
    /// Carves the hollow sphere directly into <paramref name="world"/> across the chunk bounding box covering
    /// <see cref="HollowSphereConfig.SphereCenter"/> +/- (<see cref="HollowSphereConfig.OuterRadius"/> + 2).
    /// </summary>
    public static HollowSphereCarveReceipt Carve(VoxelWorld world, in HollowSphereConfig config)
    {
        ArgumentNullException.ThrowIfNull(world);

        ulong reliefSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_relief"u8);
        ulong cavernSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_caverns"u8);
        ulong mineralSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_minerals"u8);
        ulong moistureSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "hollow_moisture"u8);

        int padding = 2;
        int minWx = (int)MathF.Floor(config.SphereCenter.X - config.OuterRadius - padding);
        int maxWx = (int)MathF.Ceiling(config.SphereCenter.X + config.OuterRadius + padding);
        int minWy = (int)MathF.Floor(config.SphereCenter.Y - config.OuterRadius - padding);
        int maxWy = (int)MathF.Ceiling(config.SphereCenter.Y + config.OuterRadius + padding);
        int minWz = (int)MathF.Floor(config.SphereCenter.Z - config.OuterRadius - padding);
        int maxWz = (int)MathF.Ceiling(config.SphereCenter.Z + config.OuterRadius + padding);

        ChunkCoord minChunk = VoxelWorld.WorldToChunk(minWx, minWy, minWz, out _, out _, out _);
        ChunkCoord maxChunk = VoxelWorld.WorldToChunk(maxWx, maxWy, maxWz, out _, out _, out _);

        long solidCount = 0;
        long airCavityCount = 0;
        long mantleCavernCount = 0;
        long soilSurfaceCount = 0;
        int chunkCount = 0;

        for (int cz = minChunk.Z; cz <= maxChunk.Z; cz++)
        {
            int baseZ = cz * VoxelChunk.SizeZ;
            for (int cy = minChunk.Y; cy <= maxChunk.Y; cy++)
            {
                int baseY = cy * VoxelChunk.SizeY;
                for (int cx = minChunk.X; cx <= maxChunk.X; cx++)
                {
                    int baseX = cx * VoxelChunk.SizeX;
                    ChunkCoord coord = new(cx, cy, cz);
                    VoxelChunk chunk = world.GetOrCreateChunk(coord);
                    chunkCount++;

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
                                    out bool isSoilSurface);

                                chunk.SetVoxel(lx, ly, lz, in voxel);

                                if (voxel.IsSolid)
                                {
                                    solidCount++;
                                    if (isSoilSurface)
                                    {
                                        soilSurfaceCount++;
                                    }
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
            soilSurfaceCount);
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
            out _);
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

        float localR = config.InnerRadius + (n * config.ReliefAmplitude);
        float minSafe = MathF.Max(4.0f, config.InnerRadius - config.ReliefAmplitude);
        float maxSafe = config.OuterRadius - MathF.Max(3.5f, config.BedrockLayerThickness + 1.0f);
        return Math.Clamp(localR, minSafe, maxSafe);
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
        out bool isSoilSurface)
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
            isInnerCavity = false;
            isMantleCavern = false;
            isSoilSurface = false;
            return Voxel.Air;
        }

        float r = distSq > 1e-8f ? MathF.Sqrt(distSq) : 0.0f;
        Vector3 dir = r > 1e-4f ? offset / r : Vector3.UnitX;

        float localInnerRadius = EvaluateLocalInnerRadiusCore(in config, reliefSeed, dir);
        if (r < localInnerRadius)
        {
            isInnerCavity = true;
            isMantleCavern = false;
            isSoilSurface = false;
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

            if (crag > 0.58f)
            {
                isSoilSurface = false;
                var rockSliders = new VoxelSliderVector(moisture01 * 0.4f, 0.0f, 0.65f);
                return Voxel.CreateSolid(MaterialId.RockLimestone, Voxel.StandardRoomTemperatureK, 0, rockSliders);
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
