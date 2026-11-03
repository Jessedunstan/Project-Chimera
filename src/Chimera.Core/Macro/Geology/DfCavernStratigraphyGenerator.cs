using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Geology;

public enum DfStratumLayerType : byte
{
    Air = 0,
    Soil = 1,
    Sedimentary = 2,
    Metamorphic = 3,
    IgneousExtrusive = 4,
    IgneousIntrusive = 5,
    Cavern1 = 6,
    Cavern2 = 7,
    Cavern3 = 8,
    MagmaSea = 9,
    PlutonicSMR = 10 // Semi-Molten Rock
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfStratumSample
{
    public DfStratumLayerType Layer { get; }
    public ushort HostMaterialCode { get; }
    public ushort VeinMaterialCode { get; }
    public float OreGrade { get; }
    public byte Flags { get; } // Bit 0 = IsVein, Bit 1 = IsCavernVoid, Bit 2 = IsMagma, Bit 3 = IsAdamantineSpire, Bit 4 = IsWater
    public DfCavernBiomeType CavernBiome { get; }

    public bool IsVein => (Flags & 0x01) != 0;
    public bool IsCavernVoid => (Flags & 0x02) != 0;
    public bool IsMagma => (Flags & 0x04) != 0;
    public bool IsAdamantineSpire => (Flags & 0x08) != 0;
    public bool IsWater => (Flags & 0x10) != 0 || HostMaterialCode == DfMaterialManifest.MatWater || VeinMaterialCode == DfMaterialManifest.MatWater;

    public ushort EffectiveMaterialCode => IsVein ? VeinMaterialCode : HostMaterialCode;

    public DfStratumSample(
        DfStratumLayerType layer,
        ushort hostMaterial,
        ushort veinMaterial,
        float oreGrade,
        bool isVein,
        bool isCavernVoid,
        bool isMagma,
        bool isAdamantineSpire,
        DfCavernBiomeType cavernBiome = DfCavernBiomeType.None,
        bool isWater = false)
    {
        Layer = layer;
        HostMaterialCode = hostMaterial;
        VeinMaterialCode = veinMaterial;
        OreGrade = oreGrade;
        CavernBiome = cavernBiome;

        byte flags = 0;
        if (isVein) flags |= 0x01;
        if (isCavernVoid) flags |= 0x02;
        if (isMagma) flags |= 0x04;
        if (isAdamantineSpire) flags |= 0x08;
        if (isWater || hostMaterial == DfMaterialManifest.MatWater || veinMaterial == DfMaterialManifest.MatWater) flags |= 0x10;
        Flags = flags;
    }
}

/// <summary>
/// Deterministic 3D Geological Stratigraphy and 3-Tier Cavern Generator adhering to Dwarf Fortress worldgen rules.
/// Models Soil (0-5m) -> Sedimentary -> Metamorphic -> Igneous -> Caverns 1, 2, 3 -> Magma Sea -> SMR -> Adamantine Spires.
/// Zero heap allocations during sampling.
/// </summary>
public sealed class DfCavernStratigraphyGenerator
{
    private readonly ulong _worldSeed;
    private readonly float _cavernScale;

    public float CavernScale => _cavernScale;

    public DfCavernStratigraphyGenerator(ulong worldSeed, float cavernScale = 1.0f)
    {
        _worldSeed = worldSeed;
        _cavernScale = Math.Clamp(cavernScale, 0.2f, 3.0f);
    }

    /// <summary>
    /// Computes the surface terrain elevation in voxel units (meters) at (worldX, worldZ).
    /// </summary>
    public int GetSurfaceElevation(int worldX, int worldZ)
    {
        float continental = DeterministicNoise(worldX * 0.002f, worldZ * 0.002f, _worldSeed + 101UL);
        float hills = DeterministicNoise(worldX * 0.01f, worldZ * 0.01f, _worldSeed + 202UL);

        float elevation = 120.0f + (continental * 50.0f) + (hills * 30.0f);
        return Math.Clamp((int)elevation, 40, 240);
    }

    /// <summary>
    /// Samples a single 3D voxel coordinate with zero allocations.
    /// </summary>
    public DfStratumSample SampleVoxel(int x, int y, int z)
    {
        int surfaceY = GetSurfaceElevation(x, z);

        // 1. Above Surface -> Air
        if (y > surfaceY)
        {
            return new DfStratumSample(
                DfStratumLayerType.Air,
                DfMaterialManifest.MatNone,
                DfMaterialManifest.MatNone,
                oreGrade: 0f,
                isVein: false,
                isCavernVoid: true,
                isMagma: false,
                isAdamantineSpire: false);
        }

        // 2. Deep Semi-Molten Rock (SMR Bedrock: y <= 3)
        if (y <= 3)
        {
            return new DfStratumSample(
                DfStratumLayerType.PlutonicSMR,
                DfMaterialManifest.MatGabbro,
                DfMaterialManifest.MatNone,
                oreGrade: 0f,
                isVein: false,
                isCavernVoid: false,
                isMagma: false,
                isAdamantineSpire: false);
        }

        // 3. Raw Adamantine Spires: Vertical hollow columns piercing from underworld (y <= 30)
        float spireX = (Math.Abs(x) % 128) - 64;
        float spireZ = (Math.Abs(z) % 128) - 64;
        float distSq = (spireX * spireX) + (spireZ * spireZ);

        if (distSq < 36.0f && y <= 35) // Outer radius 6 meters
        {
            if (distSq < 9.0f) // Hollow center radius 3 meters (breach)
            {
                return new DfStratumSample(
                    DfStratumLayerType.Cavern3,
                    DfMaterialManifest.MatNone,
                    DfMaterialManifest.MatNone,
                    oreGrade: 0f,
                    isVein: false,
                    isCavernVoid: true,
                    isMagma: false,
                    isAdamantineSpire: true);
            }

            return new DfStratumSample(
                DfStratumLayerType.Cavern3,
                DfMaterialManifest.MatAdamantine,
                DfMaterialManifest.MatAdamantine,
                oreGrade: 1.0f,
                isVein: true,
                isCavernVoid: false,
                isMagma: false,
                isAdamantineSpire: true);
        }

        // 4. Magma Sea: Elevation 4 to 15
        if (y <= 15)
        {
            float magmaVoid = DeterministicNoise(x * 0.04f, z * 0.04f, _worldSeed + 666UL);
            bool isMagmaPool = magmaVoid > -0.2f;

            if (isMagmaPool)
            {
                return new DfStratumSample(
                    DfStratumLayerType.MagmaSea,
                    DfMaterialManifest.MatMagma,
                    DfMaterialManifest.MatNone,
                    oreGrade: 0f,
                    isVein: false,
                    isCavernVoid: false,
                    isMagma: true,
                    isAdamantineSpire: false);
            }

            return new DfStratumSample(
                DfStratumLayerType.MagmaSea,
                DfMaterialManifest.MatBasalt,
                DfMaterialManifest.MatNone,
                oreGrade: 0f,
                isVein: false,
                isCavernVoid: false,
                isMagma: false,
                isAdamantineSpire: false);
        }

        // 5. The 3 Cavern Layers (Cavern 1, Cavern 2, Cavern 3)
        // Cavern 3: y 16 to 40
        // Cavern 2: y 45 to 70
        // Cavern 1: y 75 to 95
        if (IsCavernZone(y, out DfStratumLayerType cavernLayer))
        {
            float caveNoise = DeterministicNoise3D(x * (0.035f / _cavernScale), y * 0.05f, z * (0.035f / _cavernScale), _worldSeed + 888UL);
            if (caveNoise > 0.15f) // Open hollow cavern space
            {
                DfCavernBiomeType biome = cavernLayer switch
                {
                    DfStratumLayerType.Cavern1 => DfCavernBiomeType.SporeForest,
                    DfStratumLayerType.Cavern2 => DfCavernBiomeType.SunkenSea,
                    DfStratumLayerType.Cavern3 => DfCavernBiomeType.AdamantineAbyss,
                    _ => DfCavernBiomeType.None
                };

                // In Cavern 2 (Sunken Sea), the lower elevation (y <= 56) fills with subterranean fluid basins (water)
                ushort effectiveMat = (cavernLayer == DfStratumLayerType.Cavern2 && y <= 56)
                    ? DfMaterialManifest.MatWater
                    : DfMaterialManifest.MatNone;
                bool isVoid = effectiveMat == DfMaterialManifest.MatNone;

                return new DfStratumSample(
                    cavernLayer,
                    effectiveMat,
                    DfMaterialManifest.MatNone,
                    oreGrade: 0f,
                    isVein: false,
                    isCavernVoid: isVoid,
                    isMagma: false,
                    isAdamantineSpire: false,
                    cavernBiome: biome);
            }
        }

        // 6. Surface Soil (Top 0 to 4 meters)
        int depthBelowSurface = surfaceY - y;
        if (depthBelowSurface <= 4)
        {
            return new DfStratumSample(
                DfStratumLayerType.Soil,
                DfMaterialManifest.MatSandstone, // Soil / loam
                DfMaterialManifest.MatNone,
                oreGrade: 0f,
                isVein: false,
                isCavernVoid: false,
                isMagma: false,
                isAdamantineSpire: false);
        }

        // 7. Geological Strata: Sedimentary -> Metamorphic -> Igneous
        if (depthBelowSurface <= 35)
        {
            // Sedimentary: Limestone / Dolomite / Chalk with Coal & Hematite
            ushort rock = PickSedimentaryRock(x, y, z);
            bool hasVein = CheckSedimentaryVein(x, y, z, out ushort veinMat, out float grade);
            return new DfStratumSample(
                DfStratumLayerType.Sedimentary,
                rock,
                veinMat,
                grade,
                isVein: hasVein,
                isCavernVoid: false,
                isMagma: false,
                isAdamantineSpire: false);
        }

        if (depthBelowSurface <= 75)
        {
            // Metamorphic: Marble / Quartzite / Slate with Gold / Silver
            ushort rock = PickMetamorphicRock(x, y, z);
            bool hasVein = CheckMetamorphicVein(x, y, z, out ushort veinMat, out float grade);
            return new DfStratumSample(
                DfStratumLayerType.Metamorphic,
                rock,
                veinMat,
                grade,
                isVein: hasVein,
                isCavernVoid: false,
                isMagma: false,
                isAdamantineSpire: false);
        }

        // Deep Igneous Intrusive: Granite / Gabbro with Magnetite & Platinum
        ushort intrusiveRock = PickIntrusiveRock(x, y, z);
        bool hasIntrusiveVein = CheckIntrusiveVein(intrusiveRock, x, y, z, out ushort iVeinMat, out float iGrade);
        return new DfStratumSample(
            DfStratumLayerType.IgneousIntrusive,
            intrusiveRock,
            iVeinMat,
            iGrade,
            isVein: hasIntrusiveVein,
            isCavernVoid: false,
            isMagma: false,
            isAdamantineSpire: false);
    }

    private bool IsCavernZone(int y, out DfStratumLayerType cavernType)
    {
        if (y >= 16 && y <= 40)
        {
            cavernType = DfStratumLayerType.Cavern3;
            return true;
        }
        if (y >= 45 && y <= 70)
        {
            cavernType = DfStratumLayerType.Cavern2;
            return true;
        }
        if (y >= 75 && y <= 95)
        {
            cavernType = DfStratumLayerType.Cavern1;
            return true;
        }

        cavernType = DfStratumLayerType.Air;
        return false;
    }

    /// <summary>
    /// Returns the canonical Dwarf Fortress cavern biome associated with the elevation z-level.
    /// </summary>
    public DfCavernBiomeType GetCavernBiomeAtElevation(int y)
    {
        if (y >= 75 && y <= 95) return DfCavernBiomeType.SporeForest;
        if (y >= 45 && y <= 70) return DfCavernBiomeType.SunkenSea;
        if (y >= 16 && y <= 40) return DfCavernBiomeType.AdamantineAbyss;
        return DfCavernBiomeType.None;
    }

    private ushort PickSedimentaryRock(int x, int y, int z)
    {
        float n = DeterministicNoise(x * 0.02f, z * 0.02f, _worldSeed + 301UL);
        if (n > 0.3f) return DfMaterialManifest.MatLimestone;
        if (n > 0.0f) return DfMaterialManifest.MatDolomite;
        if (n > -0.3f) return DfMaterialManifest.MatSandstone;
        return DfMaterialManifest.MatChalk;
    }

    private ushort PickMetamorphicRock(int x, int y, int z)
    {
        float n = DeterministicNoise(x * 0.02f, z * 0.02f, _worldSeed + 302UL);
        if (n > 0.3f) return DfMaterialManifest.MatMarble;
        if (n > 0.0f) return DfMaterialManifest.MatQuartzite;
        return DfMaterialManifest.MatSlate;
    }

    private ushort PickIntrusiveRock(int x, int y, int z)
    {
        float n = DeterministicNoise(x * 0.02f, z * 0.02f, _worldSeed + 303UL);
        return n > 0.0f ? DfMaterialManifest.MatGabbro : DfMaterialManifest.MatGranite;
    }

    private bool CheckSedimentaryVein(int x, int y, int z, out ushort veinMat, out float grade)
    {
        veinMat = DfMaterialManifest.MatNone;
        grade = 0f;

        float v = MathF.Abs(DeterministicNoise3D(x * 0.05f, y * 0.05f, z * 0.05f, _worldSeed + 401UL));
        if (v < 0.04f)
        {
            float roll = DeterministicNoise(x * 0.03f, z * 0.03f, _worldSeed + 501UL);
            if (roll > 0.1f)
            {
                veinMat = DfMaterialManifest.MatHematite;
                grade = 0.80f;
                return true;
            }
            veinMat = DfMaterialManifest.MatBituminousCoal;
            grade = 0.90f;
            return true;
        }
        return false;
    }

    private bool CheckMetamorphicVein(int x, int y, int z, out ushort veinMat, out float grade)
    {
        veinMat = DfMaterialManifest.MatNone;
        grade = 0f;

        float v = MathF.Abs(DeterministicNoise3D(x * 0.05f, y * 0.05f, z * 0.05f, _worldSeed + 402UL));
        if (v < 0.035f)
        {
            float roll = DeterministicNoise(x * 0.03f, z * 0.03f, _worldSeed + 502UL);
            if (roll > 0.3f)
            {
                veinMat = DfMaterialManifest.MatNativeGold;
                grade = 0.95f;
                return true;
            }
            if (roll > 0.0f)
            {
                veinMat = DfMaterialManifest.MatSilver;
                grade = 0.85f;
                return true;
            }
            veinMat = DfMaterialManifest.MatRuby;
            grade = 0.70f;
            return true;
        }
        return false;
    }

    private bool CheckIntrusiveVein(ushort host, int x, int y, int z, out ushort veinMat, out float grade)
    {
        veinMat = DfMaterialManifest.MatNone;
        grade = 0f;

        float v = MathF.Abs(DeterministicNoise3D(x * 0.05f, y * 0.05f, z * 0.05f, _worldSeed + 403UL));
        if (host == DfMaterialManifest.MatGabbro && v < 0.035f)
        {
            float roll = DeterministicNoise(x * 0.03f, z * 0.03f, _worldSeed + 503UL);
            if (roll > 0.2f)
            {
                veinMat = DfMaterialManifest.MatNativePlatinum;
                grade = 0.85f;
                return true;
            }
            veinMat = DfMaterialManifest.MatMagnetite;
            grade = 0.80f;
            return true;
        }

        if (host == DfMaterialManifest.MatGranite && v < 0.035f)
        {
            veinMat = DfMaterialManifest.MatMalachite;
            grade = 0.75f;
            return true;
        }

        return false;
    }

    private static float DeterministicNoise(float x, float z, ulong seed)
    {
        int xi = (int)MathF.Floor(x);
        int zi = (int)MathF.Floor(z);
        float xf = x - xi;
        float zf = z - zi;

        float v00 = Hash2D(xi, zi, seed);
        float v10 = Hash2D(xi + 1, zi, seed);
        float v01 = Hash2D(xi, zi + 1, seed);
        float v11 = Hash2D(xi + 1, zi + 1, seed);

        float fx = SmoothStep(xf);
        float fz = SmoothStep(zf);

        float i1 = Lerp(v00, v10, fx);
        float i2 = Lerp(v01, v11, fx);
        return Lerp(i1, i2, fz);
    }

    private static float DeterministicNoise3D(float x, float y, float z, ulong seed)
    {
        int xi = (int)MathF.Floor(x);
        int yi = (int)MathF.Floor(y);
        int zi = (int)MathF.Floor(z);

        float xf = x - xi;
        float yf = y - yi;
        float zf = z - zi;

        float fx = SmoothStep(xf);
        float fy = SmoothStep(yf);
        float fz = SmoothStep(zf);

        float c000 = Hash3D(xi, yi, zi, seed);
        float c100 = Hash3D(xi + 1, yi, zi, seed);
        float c010 = Hash3D(xi, yi + 1, zi, seed);
        float c110 = Hash3D(xi + 1, yi + 1, zi, seed);
        float c001 = Hash3D(xi, yi, zi + 1, seed);
        float c101 = Hash3D(xi + 1, yi, zi + 1, seed);
        float c011 = Hash3D(xi, yi + 1, zi + 1, seed);
        float c111 = Hash3D(xi + 1, yi + 1, zi + 1, seed);

        float x00 = Lerp(c000, c100, fx);
        float x10 = Lerp(c010, c110, fx);
        float x01 = Lerp(c001, c101, fx);
        float x11 = Lerp(c011, c111, fx);

        float y0 = Lerp(x00, x10, fy);
        float y1 = Lerp(x01, x11, fy);

        return Lerp(y0, y1, fz);
    }

    private static float Hash2D(int x, int z, ulong seed)
    {
        ulong h = seed ^ ((ulong)x * 73856093UL) ^ ((ulong)z * 83492791UL);
        h ^= h >> 13;
        h *= 0x5bd1e9955bd1e995UL;
        h ^= h >> 15;
        return ((float)(h & 0xFFFF) / 32768.0f) - 1.0f; // [-1..1]
    }

    private static float Hash3D(int x, int y, int z, ulong seed)
    {
        ulong h = seed ^ ((ulong)x * 73856093UL) ^ ((ulong)y * 19349663UL) ^ ((ulong)z * 83492791UL);
        h ^= h >> 13;
        h *= 0x5bd1e9955bd1e995UL;
        h ^= h >> 15;
        return ((float)(h & 0xFFFF) / 32768.0f) - 1.0f; // [-1..1]
    }

    private static float SmoothStep(float t) => t * t * (3.0f - 2.0f * t);
    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}

