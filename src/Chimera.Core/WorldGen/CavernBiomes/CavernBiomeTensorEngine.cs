using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.WorldGen.CavernBiomes;

/// <summary>
/// Unmanaged 16-byte continuous 4D world field tensor sampled at any 3D coordinate (x, y, z).
/// Complies with Law I (Pure C#, blittable, 0-byte GC allocation) and Phase 10 Pillar II.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CavernFieldTensor
{
    public readonly float Density;      // Continuous 3D cavern void/solid density [-1, +1]
    public readonly float Temperature;  // Normalized geothermal temperature [0 = frigid, 1 = hyperthermic magma]
    public readonly float Humidity;     // Normalized capillary/aquifer moisture [0 = arid, 1 = saturated]
    public readonly float Volcanic;     // Normalized volcanic pressure & tectonic stress [0, 1]

    public CavernFieldTensor(float density, float temperature, float humidity, float volcanic)
    {
        Density = density;
        Temperature = temperature;
        Humidity = humidity;
        Volcanic = volcanic;
    }
}

/// <summary>
/// Normalized Gaussian kernel affinity weights across the 4 depth-stratified subterranean cavern biomes.
/// Partition of unity invariant: UpperSilt + AbyssalFungi + CrystallineGeode + HydrothermalMagma == 1.0f.
/// Zero hard-coded depth-cutoff branching (Law V).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CavernBiomeWeights
{
    public readonly float UpperSilt;
    public readonly float AbyssalFungi;
    public readonly float CrystallineGeode;
    public readonly float HydrothermalMagma;

    public CavernBiomeWeights(float upperSilt, float abyssalFungi, float crystallineGeode, float hydrothermalMagma)
    {
        UpperSilt = upperSilt;
        AbyssalFungi = abyssalFungi;
        CrystallineGeode = crystallineGeode;
        HydrothermalMagma = hydrothermalMagma;
    }

    public float Sum => UpperSilt + AbyssalFungi + CrystallineGeode + HydrothermalMagma;

    public int DominantIndex
    {
        get
        {
            float max = UpperSilt;
            int idx = 0;
            if (AbyssalFungi > max) { max = AbyssalFungi; idx = 1; }
            if (CrystallineGeode > max) { max = CrystallineGeode; idx = 2; }
            if (HydrothermalMagma > max) { idx = 3; }
            return idx;
        }
    }

    public string DominantBiomeName => DominantIndex switch
    {
        0 => "Upper Silt Caverns",
        1 => "Abyssal Fungi Forest",
        2 => "Crystalline Geodes",
        _ => "Hydrothermal Magma Sinks"
    };
}

/// <summary>
/// Continuous blended physical properties derived from <see cref="CavernBiomeWeights"/>.
/// Consumed by simulation engines and presentation shaders without discrete biome jumps.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CavernBiomeBlendSample
{
    public readonly CavernFieldTensor Tensor;
    public readonly CavernBiomeWeights Weights;
    public readonly float AmbientTemperatureK;
    public readonly float SporeDensity01;
    public readonly float AcousticReverbScale;
    public readonly float HydrothermalSteamFlux;
    public readonly MaterialId DominantSubstrate;

    public CavernBiomeBlendSample(
        in CavernFieldTensor tensor,
        in CavernBiomeWeights weights,
        float ambientTemperatureK,
        float sporeDensity01,
        float acousticReverbScale,
        float hydrothermalSteamFlux,
        MaterialId dominantSubstrate)
    {
        Tensor = tensor;
        Weights = weights;
        AmbientTemperatureK = ambientTemperatureK;
        SporeDensity01 = sporeDensity01;
        AcousticReverbScale = acousticReverbScale;
        HydrothermalSteamFlux = hydrothermalSteamFlux;
        DominantSubstrate = dominantSubstrate;
    }
}

/// <summary>
/// Unmanaged 32-byte descriptor defining a natural subterranean Karst Sinkhole / Vertical Chasm
/// connecting alpine surface valleys down into subterranean cavern networks.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct KarstChasmDescriptor
{
    public readonly float CenterX;
    public readonly float CenterZ;
    public readonly float SurfaceRimElevation;
    public readonly float CavernFloorElevation;
    public readonly float RadiusMeters;
    public readonly float Roughness;
    public readonly ulong Seed;
    public readonly byte Flags; // 0x01 = DirectSunlight, 0x02 = SubterraneanWaterfall, 0x04 = MinecartHoistAnchor

    public float VerticalSpanMeters => SurfaceRimElevation - CavernFloorElevation;
    public bool HasSunlightShaft => (Flags & 0x01) != 0;
    public bool HasWaterfall => (Flags & 0x02) != 0;
    public bool HasHoistAnchor => (Flags & 0x04) != 0;

    public KarstChasmDescriptor(
        float centerX,
        float centerZ,
        float surfaceRimElevation,
        float cavernFloorElevation,
        float radiusMeters = 8.0f,
        float roughness = 0.35f,
        ulong seed = 1337UL,
        bool sunlightShaft = true,
        bool waterfall = false,
        bool hoistAnchor = true)
    {
        CenterX = centerX;
        CenterZ = centerZ;
        SurfaceRimElevation = surfaceRimElevation;
        CavernFloorElevation = cavernFloorElevation;
        RadiusMeters = MathF.Max(3.0f, radiusMeters);
        Roughness = Math.Clamp(roughness, 0.05f, 0.85f);
        Seed = seed;

        byte f = 0;
        if (sunlightShaft) f |= 0x01;
        if (waterfall) f |= 0x02;
        if (hoistAnchor) f |= 0x04;
        Flags = f;
    }
}

/// <summary>
/// High-speed unmanaged 16-byte sample evaluating whether an (X, Y, Z) point is inside a Karst Chasm.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct KarstChasmSample
{
    public readonly float DistanceToWall;
    public readonly float ChasmRadiusAtY;
    public readonly float WallNormalAngle;
    public readonly byte MaterialFlag; // 0 = Void, 1 = Competent Rock Wall, 2 = Scree Ledge

    public bool IsVoid => DistanceToWall < 0.0f;
    public bool IsWallSurface => MathF.Abs(DistanceToWall) <= 0.65f;

    public KarstChasmSample(float distanceToWall, float chasmRadiusAtY, float wallNormalAngle, byte materialFlag)
    {
        DistanceToWall = distanceToWall;
        ChasmRadiusAtY = chasmRadiusAtY;
        WallNormalAngle = wallNormalAngle;
        MaterialFlag = materialFlag;
    }
}

/// <summary>
/// Continuous 3D Karst Chasm & Natural Vertical Fissure Erosion Engine.
/// Evaluates tortuous limestone dissolution shafts with rim funnels, cavern bell flares, and climbing ledges.
/// </summary>
public static class KarstChasmErosionEngine
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (float EffectiveRadius, float OffsetX, float OffsetZ) EvaluateChasmGeometryAtY(
        in KarstChasmDescriptor chasm,
        float y)
    {
        if (y < chasm.CavernFloorElevation - 3.0f || y > chasm.SurfaceRimElevation + 4.0f)
        {
            return (0.0f, 0.0f, 0.0f);
        }

        float normY = (y - chasm.CavernFloorElevation) / MathF.Max(1.0f, chasm.VerticalSpanMeters);

        float rimFlare = MathF.Pow(Math.Clamp((normY - 0.75f) / 0.25f, 0.0f, 1.0f), 2.0f) * 4.5f;
        float cavernFlare = MathF.Pow(Math.Clamp((0.25f - normY) / 0.25f, 0.0f, 1.0f), 2.0f) * 3.5f;

        float freq = 0.14f;
        float phase = (chasm.Seed & 0xFF) * 0.1f;
        float wobbleX = MathF.Sin(y * freq + phase) * (chasm.RadiusMeters * chasm.Roughness * 0.45f);
        float wobbleZ = MathF.Cos(y * freq * 1.3f + phase * 0.7f) * (chasm.RadiusMeters * chasm.Roughness * 0.45f);

        float shelfConstriction = 0.0f;
        float midDist = MathF.Abs(normY - 0.50f);
        if (midDist < 0.08f)
        {
            shelfConstriction = (1.0f - (midDist / 0.08f)) * 1.8f;
        }

        float effectiveRadius = MathF.Max(2.5f, chasm.RadiusMeters + rimFlare + cavernFlare - shelfConstriction);
        return (effectiveRadius, wobbleX, wobbleZ);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static KarstChasmSample SamplePoint(in KarstChasmDescriptor chasm, float worldX, float worldY, float worldZ)
    {
        var (effectiveRadius, offsetX, offsetZ) = EvaluateChasmGeometryAtY(in chasm, worldY);
        if (effectiveRadius <= 0.0f)
        {
            return new KarstChasmSample(10.0f, 0.0f, 0.0f, 0);
        }

        float dx = worldX - (chasm.CenterX + offsetX);
        float dz = worldZ - (chasm.CenterZ + offsetZ);
        float distFromCenter = MathF.Sqrt(dx * dx + dz * dz);
        float distanceToWall = distFromCenter - effectiveRadius;
        float wallAngle = MathF.Atan2(dz, dx);

        byte matFlag = 0;
        if (distanceToWall >= 0.0f)
        {
            float normY = (worldY - chasm.CavernFloorElevation) / MathF.Max(1.0f, chasm.VerticalSpanMeters);
            matFlag = MathF.Abs(normY - 0.50f) < 0.06f ? (byte)2 : (byte)1;
        }

        return new KarstChasmSample(distanceToWall, effectiveRadius, wallAngle, matFlag);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateChasmDensityPerturbation(in KarstChasmDescriptor chasm, float worldX, float worldY, float worldZ)
    {
        var sample = SamplePoint(in chasm, worldX, worldY, worldZ);
        if (sample.DistanceToWall >= 2.0f) return 0.0f;
        if (sample.DistanceToWall < 0.0f) return sample.DistanceToWall * 3.5f;
        float t = sample.DistanceToWall / 2.0f;
        return (1.0f - t) * -2.5f;
    }
}

/// <summary>
/// Phase 10 Pillar II: Continuous Multi-Biome Subterranean Cavern Tensor Engine.
/// Evaluates a deterministic 4D continuous geological field tensor and computes normalized
/// Gaussian kernel affinity weights across Upper Silt, Abyssal Fungi, Crystalline Geodes,
/// and Hydrothermal Magma Sinks with 0-byte steady-state GC allocation.
/// </summary>
public sealed class CavernBiomeTensorEngine
{
    private readonly ulong _seed;

    // Canonical biome centroids in normalized 4D tensor space (Depth01, Temp01, Humidity01, Volcanic01)
    // Depth01 maps elevation Y smoothly: 0.0 at surface (Y >= 40m) -> 1.0 at deep magma crust (Y <= -1000m)
    private static readonly Vector4 CentroidUpperSilt       = new(0.10f, 0.20f, 0.72f, 0.05f);
    private static readonly Vector4 CentroidAbyssalFungi    = new(0.32f, 0.32f, 0.90f, 0.15f);
    private static readonly Vector4 CentroidCrystalline     = new(0.62f, 0.45f, 0.20f, 0.38f);
    private static readonly Vector4 CentroidHydrothermal    = new(0.92f, 0.95f, 0.35f, 0.92f);

    private const float InvTwoSigmaSqUpperSilt    = 1.0f / (2.0f * 0.28f * 0.28f);
    private const float InvTwoSigmaSqAbyssalFungi = 1.0f / (2.0f * 0.28f * 0.28f);
    private const float InvTwoSigmaSqCrystalline  = 1.0f / (2.0f * 0.30f * 0.30f);
    private const float InvTwoSigmaSqHydrothermal = 1.0f / (2.0f * 0.32f * 0.32f);

    public ulong Seed => _seed;

    public CavernBiomeTensorEngine(ulong seed = 1337UL)
    {
        _seed = seed;
    }

    /// <summary>
    /// Samples the continuous 4D world field tensor at world coordinates (x, y, z) with 0 GC allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CavernFieldTensor SampleFieldTensor(float worldX, float worldY, float worldZ)
    {
        // Continuous geothermal depth curve [0 at Y>=40m .. 1 at Y<=-1000m]
        float depth01 = Math.Clamp((40.0f - worldY) / 1040.0f, 0.0f, 1.0f);

        // Multi-frequency continuous 3D noise (zero discrete branching)
        float nDensity = DeterministicNoise3D.OctaveNoise3D(_seed + 101UL, worldX * 0.018f, worldY * 0.024f, worldZ * 0.018f, 3);
        float nTemp = DeterministicNoise3D.OctaveNoise3D(_seed + 307UL, worldX * 0.006f, worldY * 0.008f, worldZ * 0.006f, 2);
        float nHumid = DeterministicNoise3D.OctaveNoise3D(_seed + 613UL, worldX * 0.008f, worldY * 0.010f, worldZ * 0.008f, 2);
        float nVolcanic = DeterministicNoise3D.OctaveNoise3D(_seed + 919UL, worldX * 0.005f, worldY * 0.007f, worldZ * 0.005f, 2);

        float temp01 = Math.Clamp(depth01 * 0.85f + (nTemp * 0.5f + 0.5f) * 0.25f, 0.0f, 1.0f);
        float humid01 = Math.Clamp((1.0f - depth01 * 0.55f) * 0.55f + (nHumid * 0.5f + 0.5f) * 0.55f, 0.0f, 1.0f);
        float volcanic01 = Math.Clamp(depth01 * depth01 * 0.90f + (nVolcanic * 0.5f + 0.5f) * 0.22f, 0.0f, 1.0f);

        return new CavernFieldTensor(nDensity, temp01, humid01, volcanic01);
    }

    /// <summary>
    /// Evaluates normalized Gaussian kernel affinity weights across all 4 subterranean biomes.
    /// Guaranteed partition of unity (sum == 1.0f) and smooth C-infinity continuity.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CavernBiomeWeights EvaluateGaussianWeights(float worldY, in CavernFieldTensor tensor)
    {
        float depth01 = Math.Clamp((40.0f - worldY) / 1040.0f, 0.0f, 1.0f);
        Vector4 state = new(depth01, tensor.Temperature, tensor.Humidity, tensor.Volcanic);

        float d0 = Vector4.DistanceSquared(state, CentroidUpperSilt);
        float d1 = Vector4.DistanceSquared(state, CentroidAbyssalFungi);
        float d2 = Vector4.DistanceSquared(state, CentroidCrystalline);
        float d3 = Vector4.DistanceSquared(state, CentroidHydrothermal);

        float w0 = MathF.Exp(-d0 * InvTwoSigmaSqUpperSilt);
        float w1 = MathF.Exp(-d1 * InvTwoSigmaSqAbyssalFungi);
        float w2 = MathF.Exp(-d2 * InvTwoSigmaSqCrystalline);
        float w3 = MathF.Exp(-d3 * InvTwoSigmaSqHydrothermal);

        float sum = w0 + w1 + w2 + w3;
        if (sum < 1e-8f)
        {
            return new CavernBiomeWeights(0.25f, 0.25f, 0.25f, 0.25f);
        }

        float invSum = 1.0f / sum;
        return new CavernBiomeWeights(w0 * invSum, w1 * invSum, w2 * invSum, w3 * invSum);
    }

    /// <summary>
    /// Samples full blended biome physical parameters (temperature, spore density, acoustic reverb,
    /// hydrothermal steam flux, and dominant substrate) at any 3D world position. Zero GC allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CavernBiomeBlendSample SampleBiomeBlend(float worldX, float worldY, float worldZ)
    {
        CavernFieldTensor tensor = SampleFieldTensor(worldX, worldY, worldZ);
        CavernBiomeWeights w = EvaluateGaussianWeights(worldY, in tensor);

        // Continuous physical property interpolation (Zero discrete biome jumps)
        float tempK =
            w.UpperSilt * 285.15f +        // 12 C cool upper silt
            w.AbyssalFungi * 287.15f +     // 14 C humid fungal cavern
            w.CrystallineGeode * 296.15f + // 23 C dry resonant crystal halls
            w.HydrothermalMagma * 1473.15f;// 1200 C hyperthermic magma vents

        float sporeDensity =
            w.UpperSilt * 0.20f +
            w.AbyssalFungi * 0.92f +
            w.CrystallineGeode * 0.04f +
            w.HydrothermalMagma * 0.0f;

        float acousticReverb =
            w.UpperSilt * 0.55f +          // Damped earthen silt
            w.AbyssalFungi * 0.72f +       // Fungal canopy absorption
            w.CrystallineGeode * 1.65f +   // High-Q resonant quartz echo
            w.HydrothermalMagma * 1.15f;   // Cavernous basalt chamber

        float steamFlux =
            w.HydrothermalMagma * (0.45f + 0.55f * tensor.Humidity) +
            w.AbyssalFungi * tensor.Volcanic * 0.15f;

        MaterialId dominantMat = w.DominantIndex switch
        {
            0 => MaterialId.RockLimestone,
            1 => MaterialId.SoilPeat,
            2 => MaterialId.RockGranite,
            _ => MaterialId.RockBasalt
        };

        return new CavernBiomeBlendSample(
            in tensor,
            in w,
            tempK,
            sporeDensity,
            acousticReverb,
            steamFlux,
            dominantMat);
    }

    /// <summary>
    /// Deterministically resolves a safe subterranean expedition anchor matching <paramref name="targetBiomeIndex"/>
    /// (0=UpperSilt, 1=AbyssalFungi, 2=CrystallineGeode, 3=HydrothermalMagma) with solid footing and 2-block
    /// open-air headroom (Law IV). Zero steady-state heap allocations.
    /// </summary>
    public CavernExpeditionAnchor FindSafeExpeditionAnchor(
        IVoxelVolume world,
        int originX,
        int originZ,
        int surfaceY,
        int targetBiomeIndex,
        int searchRadius = 24)
    {
        ArgumentNullException.ThrowIfNull(world);
        int biomeIdx = Math.Clamp(targetBiomeIndex, 0, 3);

        (int minOffset, int maxOffset) = biomeIdx switch
        {
            0 => (10, 28), // Upper Silt
            1 => (22, 52), // Abyssal Fungi
            2 => (40, 76), // Crystalline Geode
            _ => (58, 96)  // Hydrothermal Magma
        };

        int yHigh = surfaceY - minOffset;
        int yLow = surfaceY - maxOffset;

        bool foundNatural = false;
        float bestNaturalAffinity = -1f;
        int bestNatX = originX, bestNatY = (yHigh + yLow) / 2, bestNatZ = originZ;

        float bestSolidAffinity = -1f;
        int bestSolX = originX, bestSolY = (yHigh + yLow) / 2, bestSolZ = originZ;

        int stepXZ = 2;
        for (int dz = -searchRadius; dz <= searchRadius; dz += stepXZ)
        {
            for (int dx = -searchRadius; dx <= searchRadius; dx += stepXZ)
            {
                int wx = originX + dx;
                int wz = originZ + dz;

                for (int wy = yHigh; wy >= yLow; wy -= 2)
                {
                    var sample = SampleBiomeBlend(wx, wy, wz);
                    float affinity = GetAffinityByIndex(in sample.Weights, biomeIdx);

                    if (affinity > bestSolidAffinity)
                    {
                        bestSolidAffinity = affinity;
                        bestSolX = wx;
                        bestSolY = wy;
                        bestSolZ = wz;
                    }

                    // Check authentic natural open-air cavern pocket (solid non-fluid floor + 2-block air headroom)
                    Voxel floor = world.GetVoxel(wx, wy - 1, wz);
                    if (!floor.IsSolid || floor.IsFluid) continue;
                    Voxel feet = world.GetVoxel(wx, wy, wz);
                    Voxel head = world.GetVoxel(wx, wy + 1, wz);
                    if (feet.IsSolid || feet.IsFluid || head.IsSolid || head.IsFluid) continue;

                    if (affinity > bestNaturalAffinity)
                    {
                        bestNaturalAffinity = affinity;
                        bestNatX = wx;
                        bestNatY = wy;
                        bestNatZ = wz;
                        foundNatural = true;
                    }
                }
            }
        }

        if (foundNatural)
        {
            var finalSample = SampleBiomeBlend(bestNatX, bestNatY, bestNatZ);
            return new CavernExpeditionAnchor(bestNatX, bestNatY, bestNatZ, biomeIdx, bestNaturalAffinity, false, in finalSample);
        }

        var fallbackSample = SampleBiomeBlend(bestSolX, bestSolY, bestSolZ);
        return new CavernExpeditionAnchor(bestSolX, bestSolY, bestSolZ, biomeIdx, bestSolidAffinity, true, in fallbackSample);
    }

    /// <summary>
    /// Ensures a safe natural karst pocket (radius 3m, 3m vaulted headroom, solid biome substrate floor)
    /// exists at <paramref name="anchor"/> when the subterranean column was completely solid rock.
    /// </summary>
    public static void EnsureSafeExpeditionPocket(VoxelWorld world, in CavernExpeditionAnchor anchor)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!anchor.RequiresPocketCarve) return;

        int cx = anchor.X;
        int cy = anchor.Y;
        int cz = anchor.Z;
        MaterialId floorMat = anchor.BiomeSample.DominantSubstrate;

        for (int dz = -3; dz <= 3; dz++)
        {
            for (int dx = -3; dx <= 3; dx++)
            {
                int r2 = dx * dx + dz * dz;
                if (r2 > 9) continue;

                // Solid natural substrate footing
                world.SetVoxel(cx + dx, cy - 1, cz + dz, new Voxel(floorMat, 255));

                // Vaulted open-air headroom (height 3m in center, 2m at rim)
                int ceilingHeight = r2 <= 4 ? 3 : 2;
                for (int dy = 0; dy < ceilingHeight; dy++)
                {
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, Voxel.Air);
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetAffinityByIndex(in CavernBiomeWeights w, int biomeIndex) => biomeIndex switch
    {
        0 => w.UpperSilt,
        1 => w.AbyssalFungi,
        2 => w.CrystallineGeode,
        _ => w.HydrothermalMagma
    };
}

/// <summary>
/// Unmanaged expedition waypoint resolved by <see cref="CavernBiomeTensorEngine.FindSafeExpeditionAnchor"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CavernExpeditionAnchor
{
    public readonly int X;
    public readonly int Y;
    public readonly int Z;
    public readonly int TargetBiomeIndex;
    public readonly float BiomeAffinity;
    public readonly byte Flags;
    public readonly CavernBiomeBlendSample BiomeSample;

    public bool RequiresPocketCarve => (Flags & 0x01) != 0;

    public CavernExpeditionAnchor(
        int x,
        int y,
        int z,
        int targetBiomeIndex,
        float biomeAffinity,
        bool requiresPocketCarve,
        in CavernBiomeBlendSample biomeSample)
    {
        X = x;
        Y = y;
        Z = z;
        TargetBiomeIndex = targetBiomeIndex;
        BiomeAffinity = biomeAffinity;
        Flags = requiresPocketCarve ? (byte)0x01 : (byte)0x00;
        BiomeSample = biomeSample;
    }
}
