using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Flora;

/// <summary>
/// Unmanaged 56-byte blittable record representing an active subterranean fungal spore emitter node.
/// Models physical enzymatic luciferin-luciferase reactions and spore aerosol scattering.
/// Zero heap allocations, Pack = 4.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SporeEmitterNode : IEquatable<SporeEmitterNode>
{
    public ulong NodeId;                        // 8 bytes: Unique persistent 64-bit emitter identifier
    public Vector3 WorldPosition;               // 12 bytes: Spatial coordinates in continuous meters
    public DfSubterraneanFloraType FloraType;   // 1 byte: Authentic DF subterranean flora species
    public byte SporeReleasePhase;              // 1 byte: Cyclic spore release breathing phase [0..255]
    public ushort RelativeHumidityU16;          // 2 bytes: Ambient humidity [0..10000 = 0.00% to 100.00%]
    public float BaseLuminanceLux;              // 4 bytes: Peak unattenuated photometric luminance in Lux
    public float EffectiveLightRadiusMeters;    // 4 bytes: Maximum illumination propagation cutoff
    public float ActiveSporeCloudDensity;       // 4 bytes: Aerosol spore particle density (particles/m³)
    public float LightDecayLambda;              // 4 bytes: Beer-Lambert atmospheric extinction coefficient
    public Vector3 LightColorRgb;               // 12 bytes: Linear normalized RGB spectral chromaticity
    public byte IsActive;                       // 1 byte: 1 = actively emitting photons, 0 = dormant/quenched
    public byte GrowthStage;                    // 1 byte: 0 = sprout, 1 = young mycelium, 2 = mature, 3 = elder
    public ushort Reserved;                     // 2 bytes: Explicit memory alignment padding

    public readonly float RelativeHumidityRatio => Math.Clamp(RelativeHumidityU16 / 10000.0f, 0.0f, 1.0f);

    public bool Equals(SporeEmitterNode other) =>
        NodeId == other.NodeId &&
        WorldPosition.Equals(other.WorldPosition) &&
        FloraType == other.FloraType &&
        SporeReleasePhase == other.SporeReleasePhase &&
        RelativeHumidityU16 == other.RelativeHumidityU16 &&
        MathF.Abs(BaseLuminanceLux - other.BaseLuminanceLux) < 1e-4f &&
        IsActive == other.IsActive;

    public override bool Equals(object? obj) => obj is SporeEmitterNode other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(NodeId, WorldPosition, (byte)FloraType);
    public static bool operator ==(SporeEmitterNode left, SporeEmitterNode right) => left.Equals(right);
    public static bool operator !=(SporeEmitterNode left, SporeEmitterNode right) => !left.Equals(right);
}

/// <summary>
/// Unmanaged 32-byte blittable result of a continuous cavern lighting gradient query.
/// Accumulates additive spectral photon fluxes across all proximate subterranean spore emitters.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CavernLightGradientSample : IEquatable<CavernLightGradientSample>
{
    public Vector3 SamplePosition;              // 12 bytes: Query world position in meters
    public float TotalIlluminanceLux;           // 4 bytes: Total accumulated illuminance in Lux
    public Vector3 CompositeColorRgb;           // 12 bytes: Weighted normalized linear RGB composite color
    public float SporeCloudAerosolDensity;      // 4 bytes: Ambient aerosol spore scattering density

    public bool Equals(CavernLightGradientSample other) =>
        SamplePosition.Equals(other.SamplePosition) &&
        MathF.Abs(TotalIlluminanceLux - other.TotalIlluminanceLux) < 1e-4f &&
        CompositeColorRgb.Equals(other.CompositeColorRgb) &&
        MathF.Abs(SporeCloudAerosolDensity - other.SporeCloudAerosolDensity) < 1e-4f;

    public override bool Equals(object? obj) => obj is CavernLightGradientSample other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(SamplePosition, TotalIlluminanceLux, CompositeColorRgb);
    public static bool operator ==(CavernLightGradientSample left, CavernLightGradientSample right) => left.Equals(right);
    public static bool operator !=(CavernLightGradientSample left, CavernLightGradientSample right) => !left.Equals(right);
}

/// <summary>
/// Discrete 60Hz subterranean fungal spore bioluminescence and dynamic lighting gradient engine.
/// Evaluates enzymatic fungal luciferin-luciferase reactions, atmospheric humidity activation,
/// oscillatory spore breathing, and Beer-Lambert aerosol scattering with zero steady-state heap allocations.
/// </summary>
public static class SporeBioluminescenceEngine
{
    public const float HumidityQuenchingThreshold = 0.40f; // Below 40% RH, enzymatic oxidation ceases entirely
    public const float OptimalHumidityRatio = 0.90f;      // Peak luciferin synthesis occurs at 90% RH
    public const float QuadraticFalloffCoeff = 0.35f;      // Geometric divergence coefficient in cavern air

    /// <summary>
    /// Factory method for instantiating an authentic subterranean spore emitter node.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SporeEmitterNode CreateEmitter(
        ulong nodeId,
        Vector3 worldPosition,
        DfSubterraneanFloraType floraType,
        byte growthStage = 2,
        float humidityRatio = 0.85f)
    {
        var node = new SporeEmitterNode
        {
            NodeId = nodeId,
            WorldPosition = worldPosition,
            FloraType = floraType,
            SporeReleasePhase = (byte)((nodeId * 37) % 256),
            RelativeHumidityU16 = (ushort)Math.Clamp((int)(humidityRatio * 10000.0f), 0, 10000),
            GrowthStage = growthStage,
            IsActive = 1,
            Reserved = 0
        };

        ConfigureSpeciesParameters(ref node);
        return node;
    }

    /// <summary>
    /// Configures species-specific physical emission parameters, baseline lux, effective radius,
    /// extinction coefficient, and spectral chromaticity.
    /// </summary>
    public static void ConfigureSpeciesParameters(ref SporeEmitterNode node)
    {
        float stageMultiplier = node.GrowthStage switch
        {
            0 => 0.15f, // Sprout / spore bed
            1 => 0.60f, // Young hyphal mat
            2 => 1.00f, // Mature fruiting body
            _ => 1.25f  // Elder sporulating colony
        };

        switch (node.FloraType)
        {
            case DfSubterraneanFloraType.PlumpHelmet:
                // Authentic DF Plump Helmet: Deep bioluminescent teal-cyan (approx 505 nm)
                node.BaseLuminanceLux = 6.5f * stageMultiplier;
                node.EffectiveLightRadiusMeters = 4.2f * stageMultiplier;
                node.LightDecayLambda = 0.14f;
                node.ActiveSporeCloudDensity = 145.0f * stageMultiplier;
                node.LightColorRgb = new Vector3(0.12f, 0.58f, 0.72f);
                break;

            case DfSubterraneanFloraType.CaveWheat:
                // Dim warm amber-gold mycelial glow (approx 580 nm)
                node.BaseLuminanceLux = 2.4f * stageMultiplier;
                node.EffectiveLightRadiusMeters = 2.6f * stageMultiplier;
                node.LightDecayLambda = 0.22f;
                node.ActiveSporeCloudDensity = 65.0f * stageMultiplier;
                node.LightColorRgb = new Vector3(0.75f, 0.62f, 0.22f);
                break;

            case DfSubterraneanFloraType.TowerCap:
                // Giant Spore Tree: Vibrant pale spectral ghost-green (approx 525 nm)
                node.BaseLuminanceLux = 18.0f * stageMultiplier;
                node.EffectiveLightRadiusMeters = 10.5f * stageMultiplier;
                node.LightDecayLambda = 0.08f;
                node.ActiveSporeCloudDensity = 320.0f * stageMultiplier;
                node.LightColorRgb = new Vector3(0.22f, 0.88f, 0.45f);
                break;

            case DfSubterraneanFloraType.NetherCap:
                // Perpetually chilled cryogenic fungus: Cold radiant azure / ultraviolet frost (approx 460 nm)
                node.BaseLuminanceLux = 9.2f * stageMultiplier;
                node.EffectiveLightRadiusMeters = 5.8f * stageMultiplier;
                node.LightDecayLambda = 0.11f;
                node.ActiveSporeCloudDensity = 110.0f * stageMultiplier;
                node.LightColorRgb = new Vector3(0.20f, 0.42f, 0.95f);
                break;

            case DfSubterraneanFloraType.GoblinCap:
                // Toxic spore cap: Eerie luminescent violet-magenta (approx 420 nm)
                node.BaseLuminanceLux = 5.5f * stageMultiplier;
                node.EffectiveLightRadiusMeters = 3.6f * stageMultiplier;
                node.LightDecayLambda = 0.18f;
                node.ActiveSporeCloudDensity = 190.0f * stageMultiplier;
                node.LightColorRgb = new Vector3(0.68f, 0.18f, 0.82f);
                break;

            case DfSubterraneanFloraType.DimpleCup:
                // Indigo dye mushroom: Indigo-blue luminescence
                node.BaseLuminanceLux = 3.8f * stageMultiplier;
                node.EffectiveLightRadiusMeters = 3.0f * stageMultiplier;
                node.LightDecayLambda = 0.16f;
                node.ActiveSporeCloudDensity = 95.0f * stageMultiplier;
                node.LightColorRgb = new Vector3(0.28f, 0.25f, 0.85f);
                break;

            case DfSubterraneanFloraType.BioluminescentFungus:
                // Deep cavern shelf & shore fungus: Vivid emerald-cyan luciferin (approx 515 nm)
                node.BaseLuminanceLux = 11.5f * stageMultiplier;
                node.EffectiveLightRadiusMeters = 6.4f * stageMultiplier;
                node.LightDecayLambda = 0.10f;
                node.ActiveSporeCloudDensity = 175.0f * stageMultiplier;
                node.LightColorRgb = new Vector3(0.18f, 0.88f, 0.56f);
                break;

            case DfSubterraneanFloraType.SporeCap:
                // Giant cavern spore cap canopy: Luminous pale spectral green-cyan (approx 525 nm)
                node.BaseLuminanceLux = 14.0f * stageMultiplier;
                node.EffectiveLightRadiusMeters = 8.2f * stageMultiplier;
                node.LightDecayLambda = 0.09f;
                node.ActiveSporeCloudDensity = 240.0f * stageMultiplier;
                node.LightColorRgb = new Vector3(0.24f, 0.92f, 0.48f);
                break;

            default:
                // Generic cavern mycelium: Soft cyan glow
                node.BaseLuminanceLux = 1.8f * stageMultiplier;
                node.EffectiveLightRadiusMeters = 2.2f * stageMultiplier;
                node.LightDecayLambda = 0.25f;
                node.ActiveSporeCloudDensity = 40.0f * stageMultiplier;
                node.LightColorRgb = new Vector3(0.25f, 0.65f, 0.65f);
                break;
        }
    }

    public const float ExtremophileHumidityQuenchThreshold = 0.10f; // Deep-cavern extremophiles persist down to 10% RH

    /// <summary>
    /// Maps an authoritative voxel MaterialId to its subterranean flora emitter species.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryMapMaterialToFloraType(MaterialId material, out DfSubterraneanFloraType floraType)
    {
        switch (material)
        {
            case MaterialId.FloraPlumpHelmet:
                floraType = DfSubterraneanFloraType.PlumpHelmet;
                return true;
            case MaterialId.FloraCaveWheat:
                floraType = DfSubterraneanFloraType.CaveWheat;
                return true;
            case MaterialId.WoodTowerCap:
                floraType = DfSubterraneanFloraType.TowerCap;
                return true;
            case MaterialId.FloraSporeCap:
                floraType = DfSubterraneanFloraType.SporeCap;
                return true;
            case MaterialId.FloraBioluminescentFungus:
                floraType = DfSubterraneanFloraType.BioluminescentFungus;
                return true;
            default:
                floraType = DfSubterraneanFloraType.None;
                return false;
        }
    }

    /// <summary>
    /// Evaluates non-linear enzymatic activation based on atmospheric Relative Humidity and species adaptation.
    /// Domestic crops quench below 40% RH; deep-cavern extremophiles (BioluminescentFungus, SporeCap, NetherCap)
    /// retain luciferin oxidation down to 10% RH (resolving AdamantineAbyss 15% RH physics without fake constants).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateHumidityActivationFactor(float humidityRatio, DfSubterraneanFloraType floraType = DfSubterraneanFloraType.PlumpHelmet)
    {
        float threshold = (floraType == DfSubterraneanFloraType.BioluminescentFungus ||
                           floraType == DfSubterraneanFloraType.SporeCap ||
                           floraType == DfSubterraneanFloraType.NetherCap)
            ? ExtremophileHumidityQuenchThreshold
            : HumidityQuenchingThreshold;

        if (humidityRatio <= threshold)
        {
            return 0.0f;
        }

        float normalized = Math.Clamp((humidityRatio - threshold) / (OptimalHumidityRatio - threshold), 0.0f, 1.0f);
        // Enzymatic ramp curve: x^1.5
        return normalized * MathF.Sqrt(normalized);
    }

    /// <summary>
    /// Executes a single discrete 60Hz micro-tick simulation on an individual spore emitter node.
    /// Updates cyclic spore ejection breathing phase and modulates dynamic emission.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StepEmitterMicroTick(ref SporeEmitterNode emitter, ulong microTickIndex, float ambientHumidityRatio)
    {
        emitter.RelativeHumidityU16 = (ushort)Math.Clamp((int)(ambientHumidityRatio * 10000.0f), 0, 10000);

        // Cyclic spore release breathing: 1 full breath cycle every 256 ticks (~4.26 seconds at 60Hz)
        emitter.SporeReleasePhase = (byte)((emitter.SporeReleasePhase + 1) % 256);

        float humidityFactor = CalculateHumidityActivationFactor(ambientHumidityRatio, emitter.FloraType);
        emitter.IsActive = humidityFactor > 0.001f ? (byte)1 : (byte)0;
    }

    /// <summary>
    /// Scans real <see cref="VoxelWorld"/> voxels within <paramref name="radiusMeters"/> of <paramref name="centerMeters"/>
    /// for bioluminescent flora (FloraBioluminescentFungus, FloraSporeCap, FloraPlumpHelmet, FloraCaveWheat, WoodTowerCap)
    /// and populates <paramref name="outEmitters"/> with the closest active emitters. 0-byte steady-state GC allocation.
    /// </summary>
    public static int ScanActiveWorldEmitters(
        VoxelWorld world,
        in Vector3 centerMeters,
        float radiusMeters,
        Span<SporeEmitterNode> outEmitters,
        float ambientHumidityRatio,
        ulong microTickIndex = 0)
    {
        if (world == null || outEmitters.Length == 0 || radiusMeters <= 0.5f) return 0;

        int r = (int)MathF.Ceiling(radiusMeters);
        int cx = (int)MathF.Floor(centerMeters.X);
        int cy = (int)MathF.Floor(centerMeters.Y);
        int cz = (int)MathF.Floor(centerMeters.Z);

        int minY = Math.Max(int.MinValue + 1, cy - r);
        int maxY = cy + r;
        int minChunkX = (cx - r) >> 4;
        int maxChunkX = (cx + r) >> 4;
        int minChunkY = minY >> 4;
        int maxChunkY = maxY >> 4;
        int minChunkZ = (cz - r) >> 4;
        int maxChunkZ = (cz + r) >> 4;
        float rSq = radiusMeters * radiusMeters;

        int count = 0;
        int worstIdx = 0;
        float worstDistSq = -1.0f;

        for (int chunkY = minChunkY; chunkY <= maxChunkY; chunkY++)
        {
            int baseWorldY = chunkY << 4;
            for (int chunkZ = minChunkZ; chunkZ <= maxChunkZ; chunkZ++)
            {
                int baseWorldZ = chunkZ << 4;
                for (int chunkX = minChunkX; chunkX <= maxChunkX; chunkX++)
                {
                    if (!world.TryGetChunk(new ChunkCoord(chunkX, chunkY, chunkZ), out var chunk))
                        continue;

                    int baseWorldX = chunkX << 4;
                    for (int ly = 0; ly < VoxelChunk.SizeY; ly++)
                    {
                        int y = baseWorldY + ly;
                        if (y < minY || y > maxY) continue;
                        float dy = (y + 0.5f) - centerMeters.Y;
                        float dySq = dy * dy;
                        if (dySq > rSq) continue;

                        for (int lz = 0; lz < VoxelChunk.SizeZ; lz++)
                        {
                            int z = baseWorldZ + lz;
                            float dz = (z + 0.5f) - centerMeters.Z;
                            float dyzSq = dySq + dz * dz;
                            if (dyzSq > rSq) continue;

                            for (int lx = 0; lx < VoxelChunk.SizeX; lx++)
                            {
                                int x = baseWorldX + lx;
                                float dx = (x + 0.5f) - centerMeters.X;
                                float distSq = dx * dx + dyzSq;
                                if (distSq > rSq) continue;

                                Voxel v = chunk.GetVoxel(lx, ly, lz);
                                if (!v.IsSolid || !TryMapMaterialToFloraType(v.Material, out var floraType)) continue;

                                byte bio = v.Bioluminescence;
                                byte stage = bio >= 220 ? (byte)3 : (bio >= 120 ? (byte)2 : (byte)1);
                                ulong nodeId = ((ulong)(uint)(x + 524288) << 40) | ((ulong)(uint)(y + 256) << 20) | (uint)(z + 524288);

                                var node = CreateEmitter(nodeId, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), floraType, stage, ambientHumidityRatio);
                                if (bio > 0)
                                {
                                    node.BaseLuminanceLux *= 0.65f + 0.70f * (bio / 255.0f);
                                }
                                node.SporeReleasePhase = (byte)((nodeId * 37UL + microTickIndex) % 256UL);
                                float humAct = CalculateHumidityActivationFactor(ambientHumidityRatio, floraType);
                                node.IsActive = humAct > 0.001f ? (byte)1 : (byte)0;

                                if (count < outEmitters.Length)
                                {
                                    outEmitters[count] = node;
                                    if (distSq > worstDistSq)
                                    {
                                        worstDistSq = distSq;
                                        worstIdx = count;
                                    }
                                    count++;
                                }
                                else if (distSq < worstDistSq)
                                {
                                    outEmitters[worstIdx] = node;
                                    worstDistSq = -1.0f;
                                    for (int k = 0; k < count; k++)
                                    {
                                        float d = Vector3.DistanceSquared(outEmitters[k].WorldPosition, centerMeters);
                                        if (d > worstDistSq)
                                        {
                                            worstDistSq = d;
                                            worstIdx = k;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        return count;
    }

    /// <summary>
    /// Computes the effective attenuated illuminance (Lux) received at a target spatial query point
    /// from an individual emitter using the combined Beer-Lambert extinction and geometric inverse-square law.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateEffectiveIlluminanceAtPoint(in SporeEmitterNode emitter, in Vector3 queryPoint)
    {
        if (emitter.IsActive == 0)
        {
            return 0.0f;
        }

        float distance = Vector3.Distance(emitter.WorldPosition, queryPoint);
        if (distance >= emitter.EffectiveLightRadiusMeters)
        {
            return 0.0f;
        }

        float humidityFactor = CalculateHumidityActivationFactor(emitter.RelativeHumidityRatio, emitter.FloraType);
        if (humidityFactor <= 0.0f)
        {
            return 0.0f;
        }

        // Oscillatory cyclic breathing modulation: +/- 20% luminance oscillation
        float phaseAngle = (emitter.SporeReleasePhase / 256.0f) * MathF.PI * 2.0f;
        float oscillationFactor = 1.0f + 0.20f * MathF.Sin(phaseAngle);

        float sourceLux = emitter.BaseLuminanceLux * humidityFactor * oscillationFactor;

        // Combined attenuation: Beer-Lambert exponential absorption + geometric quadratic falloff
        float beerLambertAtten = MathF.Exp(-emitter.LightDecayLambda * distance);
        float geometricAtten = 1.0f / (1.0f + QuadraticFalloffCoeff * distance * distance);

        return sourceLux * beerLambertAtten * geometricAtten;
    }

    /// <summary>
    /// Evaluates continuous cavern lighting gradient and composite photon flux across a collection
    /// of spore emitters at any target spatial coordinate. 0-byte steady-state GC allocation.
    /// </summary>
    public static CavernLightGradientSample SampleCavernLightingGradient(
        ReadOnlySpan<SporeEmitterNode> emitters,
        in Vector3 queryPosition)
    {
        float totalLux = 0.0f;
        Vector3 weightedColorAccum = Vector3.Zero;
        float totalAerosolDensity = 0.0f;

        for (int i = 0; i < emitters.Length; i++)
        {
            ref readonly var emitter = ref emitters[i];
            if (emitter.IsActive == 0) continue;

            float lux = CalculateEffectiveIlluminanceAtPoint(in emitter, in queryPosition);
            if (lux <= 0.0001f) continue;

            totalLux += lux;
            weightedColorAccum += emitter.LightColorRgb * lux;

            // Spore aerosol scattering contribution decays with distance
            float dist = Vector3.Distance(emitter.WorldPosition, queryPosition);
            if (dist < emitter.EffectiveLightRadiusMeters)
            {
                float proxWeight = 1.0f - (dist / emitter.EffectiveLightRadiusMeters);
                totalAerosolDensity += emitter.ActiveSporeCloudDensity * proxWeight;
            }
        }

        Vector3 compositeColor = totalLux > 0.0001f
            ? weightedColorAccum / totalLux
            : Vector3.Zero;

        return new CavernLightGradientSample
        {
            SamplePosition = queryPosition,
            TotalIlluminanceLux = totalLux,
            CompositeColorRgb = compositeColor,
            SporeCloudAerosolDensity = totalAerosolDensity
        };
    }
}
