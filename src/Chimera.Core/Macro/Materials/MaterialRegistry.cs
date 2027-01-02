using System;
using System.Collections.Generic;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Static high-performance registry containing Dwarf Fortress canonical material definitions.
/// Backed by a flat direct-lookup array indexed by (ushort)MaterialId for O(1) zero-allocation access.
/// </summary>
public static class MaterialRegistry
{
    private const int MaxMaterialCapacity = 512;
    private static readonly RawMaterialProperties[] Table = new RawMaterialProperties[MaxMaterialCapacity];
    private static readonly float[] CarbonPercentageTable = new float[MaxMaterialCapacity];
    private static readonly float[] SoilGravelFractionTable = new float[MaxMaterialCapacity];
    private static readonly Dictionary<string, MaterialId> NameLookup = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<RawMaterialProperties> AllRegisteredMaterials = new();

    static MaterialRegistry()
    {
        InitializeRegistry();
    }

    public static IReadOnlyList<RawMaterialProperties> AllMaterials => AllRegisteredMaterials;

    public static string GetMaterialName(MaterialId id)
    {
        foreach (var kv in NameLookup)
        {
            if (kv.Value == id && !kv.Key.Equals(id.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return kv.Key;
            }
        }
        return id.ToString();
    }

    public static RawMaterialProperties GetProperties(MaterialId id)
    {
        ushort idx = (ushort)id;
        return idx < MaxMaterialCapacity ? Table[idx] : Table[0];
    }

    public static MaterialCategory GetCategory(MaterialId id) => GetProperties(id).Category;

    public static float GetCarbonPercentage(MaterialId id)
    {
        ushort idx = (ushort)id;
        return idx < MaxMaterialCapacity ? CarbonPercentageTable[idx] : 0.05f;
    }

    public static float GetSoilGravelFraction(MaterialId id)
    {
        ushort idx = (ushort)id;
        return idx < MaxMaterialCapacity ? SoilGravelFractionTable[idx] : 0.05f;
    }

    /// <summary>
    /// Returns true if <paramref name="id"/> is any authoritative timber/wood material registered in the game
    /// (WoodOak, WoodPine, WoodRedwood, WoodTowerCap). Zero allocations.
    /// </summary>
    public static bool IsWood(MaterialId id) =>
        id is MaterialId.WoodOak or MaterialId.WoodPine or MaterialId.WoodRedwood or MaterialId.WoodTowerCap;

    /// <summary>Tree leaves: broad leaves or needle leaves (not vines and not cave fungus).</summary>
    public static bool IsLeaf(MaterialId id) => id is MaterialId.FloraLeaves or MaterialId.FloraNeedleLeaves;

    /// <summary>
    /// Returns true if <paramref name="id"/> is any botanical flora, foliage, vine, or fungal growth material. Zero allocations.
    /// </summary>
    public static bool IsFlora(MaterialId id) => id is
        MaterialId.FloraLeaves or
        MaterialId.FloraNeedleLeaves or
        MaterialId.FloraVine or
        MaterialId.FloraPlumpHelmet or
        MaterialId.FloraSporeCap or
        MaterialId.FloraBioluminescentFungus or
        MaterialId.FloraCaveWheat;

    /// <summary>
    /// Returns true if <paramref name="id"/> is a registered solid structural material (wood, rock, metal, ore, gem, bone, ice, soil). Zero allocations.
    /// </summary>
    public static bool IsStructuralSolid(MaterialId id)
    {
        if (!TryGetProperties(id, out RawMaterialProperties props))
        {
            return false;
        }

        return props.Category is not (MaterialCategory.Unknown or MaterialCategory.Liquid or MaterialCategory.Gas);
    }

    /// <summary>
    /// Verifies that <paramref name="id"/> is registered with strictly positive density and tensile/shear/compressive/impact yield tensors. Zero allocations.
    /// </summary>
    public static bool HasValidMechanicalTensors(MaterialId id)
    {
        if (!TryGetProperties(id, out RawMaterialProperties props))
        {
            return false;
        }

        return props.SolidDensity > 0.0f &&
               props.TensileYield > 0.0f &&
               props.ShearYield > 0.0f &&
               props.CompressiveYield > 0.0f &&
               props.ImpactYield > 0.0f;
    }

    public static bool TryGetProperties(MaterialId id, out RawMaterialProperties properties)
    {
        ushort idx = (ushort)id;
        if (idx < MaxMaterialCapacity && Table[idx].Id != MaterialId.None)
        {
            properties = Table[idx];
            return true;
        }

        properties = default;
        return false;
    }

    public static bool TryGetIdByName(string name, out MaterialId id)
    {
        return NameLookup.TryGetValue(name, out id);
    }

    private static void Register(RawMaterialProperties props, string name)
    {
        ushort idx = (ushort)props.Id;
        if (idx < MaxMaterialCapacity)
        {
            Table[idx] = props;
            NameLookup[name] = props.Id;
            NameLookup[props.Id.ToString()] = props.Id;
            AllRegisteredMaterials.Add(props);
        }
    }

    private static void InitializeRegistry()
    {
        Array.Fill(CarbonPercentageTable, 0.05f);
        Array.Fill(SoilGravelFractionTable, 0.05f);
        CarbonPercentageTable[(ushort)MaterialId.MetalSteel] = 0.85f;
        CarbonPercentageTable[(ushort)MaterialId.MetalPigIron] = 4.2f;
        SoilGravelFractionTable[(ushort)MaterialId.SoilSand] = 0.35f;
        SoilGravelFractionTable[(ushort)MaterialId.SoilWhiteSand] = 0.08f;

        // ----------------------------------------------------
        // SOILS & SEDIMENTS
        // ----------------------------------------------------
        Register(new RawMaterialProperties(
            MaterialId.SoilLoam, MaterialCategory.Soil,
            solidDensity: 1600f, specificHeat: 1100f, meltingPointK: 1400f, boilingPointK: 2500f,
            impactYield: 500f, impactFracture: 800f, impactStrainAtYield: 5000f,
            compressiveYield: 500f, compressiveFracture: 800f, compressiveStrainAtYield: 5000f,
            tensileYield: 50f, tensileFracture: 100f, tensileStrainAtYield: 5000f,
            shearYield: 100f, shearFracture: 200f, shearStrainAtYield: 5000f,
            maxEdge: 100f), "Loam");

        Register(new RawMaterialProperties(
            MaterialId.SoilSand, MaterialCategory.Soil,
            solidDensity: 1600f, specificHeat: 830f, meltingPointK: 1980f, boilingPointK: 2500f,
            impactYield: 300f, impactFracture: 500f, impactStrainAtYield: 7000f,
            compressiveYield: 300f, compressiveFracture: 500f, compressiveStrainAtYield: 7000f,
            tensileYield: 10f, tensileFracture: 30f, tensileStrainAtYield: 7000f,
            shearYield: 50f, shearFracture: 100f, shearStrainAtYield: 7000f,
            maxEdge: 100f), "Sand");

        Register(new RawMaterialProperties(
            MaterialId.SoilClay, MaterialCategory.Soil,
            solidDensity: 1800f, specificHeat: 920f, meltingPointK: 1600f, boilingPointK: 2500f,
            impactYield: 800f, impactFracture: 1200f, impactStrainAtYield: 4000f,
            compressiveYield: 800f, compressiveFracture: 1200f, compressiveStrainAtYield: 4000f,
            tensileYield: 80f, tensileFracture: 150f, tensileStrainAtYield: 4000f,
            shearYield: 150f, shearFracture: 300f, shearStrainAtYield: 4000f,
            maxEdge: 100f), "Clay");

        Register(new RawMaterialProperties(
            MaterialId.SoilSilt, MaterialCategory.Soil,
            solidDensity: 1500f, specificHeat: 1050f, meltingPointK: 1450f, boilingPointK: 2500f,
            impactYield: 400f, impactFracture: 600f, impactStrainAtYield: 6000f,
            compressiveYield: 400f, compressiveFracture: 600f, compressiveStrainAtYield: 6000f,
            tensileYield: 30f, tensileFracture: 60f, tensileStrainAtYield: 6000f,
            shearYield: 80f, shearFracture: 150f, shearStrainAtYield: 6000f,
            maxEdge: 100f), "Silt");

        Register(new RawMaterialProperties(
            MaterialId.SoilPeat, MaterialCategory.Soil,
            solidDensity: 1200f, specificHeat: 1800f, meltingPointK: 550f, boilingPointK: 800f,
            impactYield: 250f, impactFracture: 400f, impactStrainAtYield: 8000f,
            compressiveYield: 250f, compressiveFracture: 400f, compressiveStrainAtYield: 8000f,
            tensileYield: 20f, tensileFracture: 50f, tensileStrainAtYield: 8000f,
            shearYield: 40f, shearFracture: 80f, shearStrainAtYield: 8000f,
            maxEdge: 50f), "Peat");

        Register(new RawMaterialProperties(
            MaterialId.SoilHumus, MaterialCategory.Soil,
            solidDensity: 1300f, specificHeat: 1650f, meltingPointK: 600f, boilingPointK: 900f,
            impactYield: 320f, impactFracture: 520f, impactStrainAtYield: 7200f,
            compressiveYield: 320f, compressiveFracture: 520f, compressiveStrainAtYield: 7200f,
            tensileYield: 30f, tensileFracture: 70f, tensileStrainAtYield: 7200f,
            shearYield: 60f, shearFracture: 120f, shearStrainAtYield: 7200f,
            maxEdge: 60f), "Humus");

        Register(new RawMaterialProperties(
            MaterialId.SoilWhiteSand, MaterialCategory.Soil,
            solidDensity: 1550f, specificHeat: 830f, meltingPointK: 1980f, boilingPointK: 2500f,
            impactYield: 260f, impactFracture: 440f, impactStrainAtYield: 7400f,
            compressiveYield: 260f, compressiveFracture: 440f, compressiveStrainAtYield: 7400f,
            tensileYield: 8f, tensileFracture: 24f, tensileStrainAtYield: 7400f,
            shearYield: 42f, shearFracture: 85f, shearStrainAtYield: 7400f,
            maxEdge: 100f,
            breakShape: SingleVoxelBreakShape.SandClump), "White Sand");

        // ----------------------------------------------------
        // SEDIMENTARY ROCKS
        // ----------------------------------------------------
        Register(new RawMaterialProperties(
            MaterialId.RockLimestone, MaterialCategory.SedimentaryRock,
            solidDensity: 2710f, specificHeat: 880f, meltingPointK: 1600f, boilingPointK: 2800f,
            impactYield: 80000f, impactFracture: 80000f, impactStrainAtYield: 133f,
            compressiveYield: 80000f, compressiveFracture: 80000f, compressiveStrainAtYield: 133f,
            tensileYield: 4000f, tensileFracture: 4000f, tensileStrainAtYield: 133f,
            shearYield: 4000f, shearFracture: 4000f, shearStrainAtYield: 133f,
            maxEdge: 10000f), "Limestone");

        Register(new RawMaterialProperties(
            MaterialId.RockSandstone, MaterialCategory.SedimentaryRock,
            solidDensity: 2200f, specificHeat: 920f, meltingPointK: 1450f, boilingPointK: 2500f,
            impactYield: 60000f, impactFracture: 60000f, impactStrainAtYield: 150f,
            compressiveYield: 60000f, compressiveFracture: 60000f, compressiveStrainAtYield: 150f,
            tensileYield: 3000f, tensileFracture: 3000f, tensileStrainAtYield: 150f,
            shearYield: 3000f, shearFracture: 3000f, shearStrainAtYield: 150f,
            maxEdge: 8000f), "Sandstone");

        Register(new RawMaterialProperties(
            MaterialId.RockShale, MaterialCategory.SedimentaryRock,
            solidDensity: 2600f, specificHeat: 900f, meltingPointK: 1400f, boilingPointK: 2500f,
            impactYield: 50000f, impactFracture: 50000f, impactStrainAtYield: 140f,
            compressiveYield: 50000f, compressiveFracture: 50000f, compressiveStrainAtYield: 140f,
            tensileYield: 2500f, tensileFracture: 2500f, tensileStrainAtYield: 140f,
            shearYield: 2500f, shearFracture: 2500f, shearStrainAtYield: 140f,
            maxEdge: 8000f), "Shale");

        Register(new RawMaterialProperties(
            MaterialId.RockChalk, MaterialCategory.SedimentaryRock,
            solidDensity: 2300f, specificHeat: 910f, meltingPointK: 1550f, boilingPointK: 2700f,
            impactYield: 40000f, impactFracture: 40000f, impactStrainAtYield: 160f,
            compressiveYield: 40000f, compressiveFracture: 40000f, compressiveStrainAtYield: 160f,
            tensileYield: 2000f, tensileFracture: 2000f, tensileStrainAtYield: 160f,
            shearYield: 2000f, shearFracture: 2000f, shearStrainAtYield: 160f,
            maxEdge: 6000f), "Chalk");

        Register(new RawMaterialProperties(
            MaterialId.RockDolomite, MaterialCategory.SedimentaryRock,
            solidDensity: 2840f, specificHeat: 890f, meltingPointK: 1650f, boilingPointK: 2850f,
            impactYield: 90000f, impactFracture: 90000f, impactStrainAtYield: 130f,
            compressiveYield: 90000f, compressiveFracture: 90000f, compressiveStrainAtYield: 130f,
            tensileYield: 4500f, tensileFracture: 4500f, tensileStrainAtYield: 130f,
            shearYield: 4500f, shearFracture: 4500f, shearStrainAtYield: 130f,
            maxEdge: 10000f), "Dolomite");

        Register(new RawMaterialProperties(
            MaterialId.RockChert, MaterialCategory.SedimentaryRock,
            solidDensity: 2650f, specificHeat: 740f, meltingPointK: 1923f, boilingPointK: 2950f,
            impactYield: 140000f, impactFracture: 140000f, impactStrainAtYield: 115f,
            compressiveYield: 140000f, compressiveFracture: 140000f, compressiveStrainAtYield: 115f,
            tensileYield: 7000f, tensileFracture: 7000f, tensileStrainAtYield: 115f,
            shearYield: 7000f, shearFracture: 7000f, shearStrainAtYield: 115f,
            maxEdge: 14000f), "Chert");

        Register(new RawMaterialProperties(
            MaterialId.RockMudstone, MaterialCategory.SedimentaryRock,
            solidDensity: 2450f, specificHeat: 880f, meltingPointK: 1420f, boilingPointK: 2550f,
            impactYield: 45000f, impactFracture: 45000f, impactStrainAtYield: 150f,
            compressiveYield: 45000f, compressiveFracture: 45000f, compressiveStrainAtYield: 150f,
            tensileYield: 2200f, tensileFracture: 2200f, tensileStrainAtYield: 150f,
            shearYield: 2200f, shearFracture: 2200f, shearStrainAtYield: 150f,
            maxEdge: 7000f), "Mudstone");

        Register(new RawMaterialProperties(
            MaterialId.RockBituminousCoal, MaterialCategory.SedimentaryRock,
            solidDensity: 1340f, specificHeat: 1260f, meltingPointK: 650f, boilingPointK: 900f,
            impactYield: 30000f, impactFracture: 30000f, impactStrainAtYield: 200f,
            compressiveYield: 30000f, compressiveFracture: 30000f, compressiveStrainAtYield: 200f,
            tensileYield: 1500f, tensileFracture: 1500f, tensileStrainAtYield: 200f,
            shearYield: 1500f, shearFracture: 1500f, shearStrainAtYield: 200f,
            maxEdge: 5000f), "Bituminous Coal");

        Register(new RawMaterialProperties(
            MaterialId.RockLignite, MaterialCategory.SedimentaryRock,
            solidDensity: 1200f, specificHeat: 1350f, meltingPointK: 600f, boilingPointK: 850f,
            impactYield: 20000f, impactFracture: 20000f, impactStrainAtYield: 220f,
            compressiveYield: 20000f, compressiveFracture: 20000f, compressiveStrainAtYield: 220f,
            tensileYield: 1000f, tensileFracture: 1000f, tensileStrainAtYield: 220f,
            shearYield: 1000f, shearFracture: 1000f, shearStrainAtYield: 220f,
            maxEdge: 4000f), "Lignite");

        Register(new RawMaterialProperties(
            MaterialId.RockRockSalt, MaterialCategory.SedimentaryRock,
            solidDensity: 2165f, specificHeat: 854f, meltingPointK: 1074f, boilingPointK: 1738f,
            impactYield: 32000f, impactFracture: 32000f, impactStrainAtYield: 180f,
            compressiveYield: 32000f, compressiveFracture: 32000f, compressiveStrainAtYield: 180f,
            tensileYield: 1600f, tensileFracture: 1600f, tensileStrainAtYield: 180f,
            shearYield: 1600f, shearFracture: 1600f, shearStrainAtYield: 180f,
            maxEdge: 5000f), "Rock Salt");

        // ----------------------------------------------------
        // METAMORPHIC ROCKS
        // ----------------------------------------------------
        Register(new RawMaterialProperties(
            MaterialId.RockMarble, MaterialCategory.MetamorphicRock,
            solidDensity: 2700f, specificHeat: 880f, meltingPointK: 1570f, boilingPointK: 2800f,
            impactYield: 90000f, impactFracture: 90000f, impactStrainAtYield: 120f,
            compressiveYield: 90000f, compressiveFracture: 90000f, compressiveStrainAtYield: 120f,
            tensileYield: 5000f, tensileFracture: 5000f, tensileStrainAtYield: 120f,
            shearYield: 5000f, shearFracture: 5000f, shearStrainAtYield: 120f,
            maxEdge: 10000f), "Marble");

        Register(new RawMaterialProperties(
            MaterialId.RockQuartzite, MaterialCategory.MetamorphicRock,
            solidDensity: 2650f, specificHeat: 750f, meltingPointK: 1950f, boilingPointK: 3000f,
            impactYield: 180000f, impactFracture: 180000f, impactStrainAtYield: 110f,
            compressiveYield: 180000f, compressiveFracture: 180000f, compressiveStrainAtYield: 110f,
            tensileYield: 12000f, tensileFracture: 12000f, tensileStrainAtYield: 110f,
            shearYield: 12000f, shearFracture: 12000f, shearStrainAtYield: 110f,
            maxEdge: 15000f), "Quartzite");

        Register(new RawMaterialProperties(
            MaterialId.RockSlate, MaterialCategory.MetamorphicRock,
            solidDensity: 2750f, specificHeat: 820f, meltingPointK: 1500f, boilingPointK: 2700f,
            impactYield: 100000f, impactFracture: 100000f, impactStrainAtYield: 125f,
            compressiveYield: 100000f, compressiveFracture: 100000f, compressiveStrainAtYield: 125f,
            tensileYield: 6000f, tensileFracture: 6000f, tensileStrainAtYield: 125f,
            shearYield: 6000f, shearFracture: 6000f, shearStrainAtYield: 125f,
            maxEdge: 12000f), "Slate");

        Register(new RawMaterialProperties(
            MaterialId.RockPhyllite, MaterialCategory.MetamorphicRock,
            solidDensity: 2730f, specificHeat: 815f, meltingPointK: 1510f, boilingPointK: 2700f,
            impactYield: 105000f, impactFracture: 105000f, impactStrainAtYield: 122f,
            compressiveYield: 105000f, compressiveFracture: 105000f, compressiveStrainAtYield: 122f,
            tensileYield: 6200f, tensileFracture: 6200f, tensileStrainAtYield: 122f,
            shearYield: 6200f, shearFracture: 6200f, shearStrainAtYield: 122f,
            maxEdge: 11000f), "Phyllite");

        Register(new RawMaterialProperties(
            MaterialId.RockGneiss, MaterialCategory.MetamorphicRock,
            solidDensity: 2800f, specificHeat: 800f, meltingPointK: 1550f, boilingPointK: 2750f,
            impactYield: 140000f, impactFracture: 140000f, impactStrainAtYield: 115f,
            compressiveYield: 140000f, compressiveFracture: 140000f, compressiveStrainAtYield: 115f,
            tensileYield: 8000f, tensileFracture: 8000f, tensileStrainAtYield: 115f,
            shearYield: 8000f, shearFracture: 8000f, shearStrainAtYield: 115f,
            maxEdge: 11000f), "Gneiss");

        Register(new RawMaterialProperties(
            MaterialId.RockSchist, MaterialCategory.MetamorphicRock,
            solidDensity: 2750f, specificHeat: 810f, meltingPointK: 1520f, boilingPointK: 2700f,
            impactYield: 110000f, impactFracture: 110000f, impactStrainAtYield: 120f,
            compressiveYield: 110000f, compressiveFracture: 110000f, compressiveStrainAtYield: 120f,
            tensileYield: 6500f, tensileFracture: 6500f, tensileStrainAtYield: 120f,
            shearYield: 6500f, shearFracture: 6500f, shearStrainAtYield: 120f,
            maxEdge: 10000f), "Schist");

        // ----------------------------------------------------
        // IGNEOUS EXTRUSIVE ROCKS
        // ----------------------------------------------------
        Register(new RawMaterialProperties(
            MaterialId.RockBasalt, MaterialCategory.IgneousExtrusiveRock,
            solidDensity: 3000f, specificHeat: 840f, meltingPointK: 1473f, boilingPointK: 2600f,
            impactYield: 150000f, impactFracture: 150000f, impactStrainAtYield: 110f,
            compressiveYield: 150000f, compressiveFracture: 150000f, compressiveStrainAtYield: 110f,
            tensileYield: 6000f, tensileFracture: 6000f, tensileStrainAtYield: 110f,
            shearYield: 6000f, shearFracture: 6000f, shearStrainAtYield: 110f,
            maxEdge: 12000f), "Basalt");

        Register(new RawMaterialProperties(
            MaterialId.RockObsidian, MaterialCategory.IgneousExtrusiveRock,
            solidDensity: 2600f, specificHeat: 830f, meltingPointK: 1373f, boilingPointK: 2500f,
            impactYield: 110000f, impactFracture: 110000f, impactStrainAtYield: 100f,
            compressiveYield: 110000f, compressiveFracture: 110000f, compressiveStrainAtYield: 100f,
            tensileYield: 7000f, tensileFracture: 7000f, tensileStrainAtYield: 100f,
            shearYield: 7000f, shearFracture: 7000f, shearStrainAtYield: 100f,
            maxEdge: 100000f), "Obsidian");

        Register(new RawMaterialProperties(
            MaterialId.RockAndesite, MaterialCategory.IgneousExtrusiveRock,
            solidDensity: 2700f, specificHeat: 820f, meltingPointK: 1450f, boilingPointK: 2550f,
            impactYield: 130000f, impactFracture: 130000f, impactStrainAtYield: 115f,
            compressiveYield: 130000f, compressiveFracture: 130000f, compressiveStrainAtYield: 115f,
            tensileYield: 5500f, tensileFracture: 5500f, tensileStrainAtYield: 115f,
            shearYield: 5500f, shearFracture: 5500f, shearStrainAtYield: 115f,
            maxEdge: 10000f), "Andesite");

        Register(new RawMaterialProperties(
            MaterialId.RockDacite, MaterialCategory.IgneousExtrusiveRock,
            solidDensity: 2650f, specificHeat: 810f, meltingPointK: 1420f, boilingPointK: 2500f,
            impactYield: 120000f, impactFracture: 120000f, impactStrainAtYield: 118f,
            compressiveYield: 120000f, compressiveFracture: 120000f, compressiveStrainAtYield: 118f,
            tensileYield: 5000f, tensileFracture: 5000f, tensileStrainAtYield: 118f,
            shearYield: 5000f, shearFracture: 5000f, shearStrainAtYield: 118f,
            maxEdge: 10000f), "Dacite");

        Register(new RawMaterialProperties(
            MaterialId.RockRhyolite, MaterialCategory.IgneousExtrusiveRock,
            solidDensity: 2500f, specificHeat: 800f, meltingPointK: 1400f, boilingPointK: 2450f,
            impactYield: 115000f, impactFracture: 115000f, impactStrainAtYield: 120f,
            compressiveYield: 115000f, compressiveFracture: 115000f, compressiveStrainAtYield: 120f,
            tensileYield: 4800f, tensileFracture: 4800f, tensileStrainAtYield: 120f,
            shearYield: 4800f, shearFracture: 4800f, shearStrainAtYield: 120f,
            maxEdge: 10000f), "Rhyolite");

        // ----------------------------------------------------
        // IGNEOUS INTRUSIVE ROCKS
        // ----------------------------------------------------
        Register(new RawMaterialProperties(
            MaterialId.RockGranite, MaterialCategory.IgneousIntrusiveRock,
            solidDensity: 2680f, specificHeat: 790f, meltingPointK: 1488f, boilingPointK: 2600f,
            impactYield: 130000f, impactFracture: 130000f, impactStrainAtYield: 120f,
            compressiveYield: 130000f, compressiveFracture: 130000f, compressiveStrainAtYield: 120f,
            tensileYield: 4800f, tensileFracture: 4800f, tensileStrainAtYield: 120f,
            shearYield: 4800f, shearFracture: 4800f, shearStrainAtYield: 120f,
            maxEdge: 10000f), "Granite");

        Register(new RawMaterialProperties(
            MaterialId.RockDiorite, MaterialCategory.IgneousIntrusiveRock,
            solidDensity: 2850f, specificHeat: 810f, meltingPointK: 1500f, boilingPointK: 2650f,
            impactYield: 140000f, impactFracture: 140000f, impactStrainAtYield: 118f,
            compressiveYield: 140000f, compressiveFracture: 140000f, compressiveStrainAtYield: 118f,
            tensileYield: 5200f, tensileFracture: 5200f, tensileStrainAtYield: 118f,
            shearYield: 5200f, shearFracture: 5200f, shearStrainAtYield: 118f,
            maxEdge: 10000f), "Diorite");

        Register(new RawMaterialProperties(
            MaterialId.RockGabbro, MaterialCategory.IgneousIntrusiveRock,
            solidDensity: 3000f, specificHeat: 820f, meltingPointK: 1520f, boilingPointK: 2700f,
            impactYield: 160000f, impactFracture: 160000f, impactStrainAtYield: 112f,
            compressiveYield: 160000f, compressiveFracture: 160000f, compressiveStrainAtYield: 112f,
            tensileYield: 6500f, tensileFracture: 6500f, tensileStrainAtYield: 112f,
            shearYield: 6500f, shearFracture: 6500f, shearStrainAtYield: 112f,
            maxEdge: 10000f), "Gabbro");

        Register(new RawMaterialProperties(
            MaterialId.RockSlade, MaterialCategory.IgneousIntrusiveRock,
            solidDensity: 50000f, specificHeat: 9999f, meltingPointK: 50000f, boilingPointK: 90000f,
            impactYield: 99999999f, impactFracture: 99999999f, impactStrainAtYield: 1f,
            compressiveYield: 99999999f, compressiveFracture: 99999999f, compressiveStrainAtYield: 1f,
            tensileYield: 99999999f, tensileFracture: 99999999f, tensileStrainAtYield: 1f,
            shearYield: 99999999f, shearFracture: 99999999f, shearStrainAtYield: 1f,
            maxEdge: 99999999f), "Slade");

        // ----------------------------------------------------
        // METALS
        // ----------------------------------------------------
        Register(new RawMaterialProperties(
            MaterialId.MetalIron, MaterialCategory.Metal,
            solidDensity: 7850f, specificHeat: 450f, meltingPointK: 1811f, boilingPointK: 3134f,
            impactYield: 540000f, impactFracture: 1080000f, impactStrainAtYield: 257f,
            compressiveYield: 540000f, compressiveFracture: 1080000f, compressiveStrainAtYield: 257f,
            tensileYield: 270000f, tensileFracture: 540000f, tensileStrainAtYield: 257f,
            shearYield: 270000f, shearFracture: 540000f, shearStrainAtYield: 654f,
            maxEdge: 10000f), "Iron");

        Register(new RawMaterialProperties(
            MaterialId.MetalSteel, MaterialCategory.Metal,
            solidDensity: 7850f, specificHeat: 500f, meltingPointK: 1800f, boilingPointK: 3100f,
            impactYield: 1505000f, impactFracture: 2520000f, impactStrainAtYield: 717f,
            compressiveYield: 1505000f, compressiveFracture: 2520000f, compressiveStrainAtYield: 717f,
            tensileYield: 752500f, tensileFracture: 1260000f, tensileStrainAtYield: 717f,
            shearYield: 752500f, shearFracture: 1260000f, shearStrainAtYield: 1823f,
            maxEdge: 10000f), "Steel");

        Register(new RawMaterialProperties(
            MaterialId.MetalPigIron, MaterialCategory.Metal,
            solidDensity: 7500f, specificHeat: 460f, meltingPointK: 1473f, boilingPointK: 2800f,
            impactYield: 350000f, impactFracture: 700000f, impactStrainAtYield: 300f,
            compressiveYield: 700000f, compressiveFracture: 1400000f, compressiveStrainAtYield: 300f,
            tensileYield: 140000f, tensileFracture: 280000f, tensileStrainAtYield: 300f,
            shearYield: 140000f, shearFracture: 280000f, shearStrainAtYield: 700f,
            maxEdge: 8000f), "Pig Iron");

        Register(new RawMaterialProperties(
            MaterialId.MetalCopper, MaterialCategory.Metal,
            solidDensity: 8930f, specificHeat: 385f, meltingPointK: 1358f, boilingPointK: 2835f,
            impactYield: 245000f, impactFracture: 770000f, impactStrainAtYield: 217f,
            compressiveYield: 245000f, compressiveFracture: 770000f, compressiveStrainAtYield: 217f,
            tensileYield: 70000f, tensileFracture: 220000f, tensileStrainAtYield: 217f,
            shearYield: 70000f, shearFracture: 220000f, shearStrainAtYield: 551f,
            maxEdge: 10000f), "Copper");

        Register(new RawMaterialProperties(
            MaterialId.MetalBronze, MaterialCategory.Metal,
            solidDensity: 8250f, specificHeat: 380f, meltingPointK: 1223f, boilingPointK: 2600f,
            impactYield: 602000f, impactFracture: 1008000f, impactStrainAtYield: 528f,
            compressiveYield: 602000f, compressiveFracture: 1008000f, compressiveStrainAtYield: 528f,
            tensileYield: 301000f, tensileFracture: 504000f, tensileStrainAtYield: 528f,
            shearYield: 301000f, shearFracture: 504000f, shearStrainAtYield: 1342f,
            maxEdge: 10000f), "Bronze");

        Register(new RawMaterialProperties(
            MaterialId.MetalBismuthBronze, MaterialCategory.Metal,
            solidDensity: 8400f, specificHeat: 340f, meltingPointK: 1180f, boilingPointK: 2450f,
            impactYield: 602000f, impactFracture: 1008000f, impactStrainAtYield: 528f,
            compressiveYield: 602000f, compressiveFracture: 1008000f, compressiveStrainAtYield: 528f,
            tensileYield: 301000f, tensileFracture: 504000f, tensileStrainAtYield: 528f,
            shearYield: 301000f, shearFracture: 504000f, shearStrainAtYield: 1342f,
            maxEdge: 10000f), "Bismuth Bronze");

        Register(new RawMaterialProperties(
            MaterialId.MetalBrass, MaterialCategory.Metal,
            solidDensity: 8550f, specificHeat: 377f, meltingPointK: 1180f, boilingPointK: 2300f,
            impactYield: 290000f, impactFracture: 720000f, impactStrainAtYield: 264f,
            compressiveYield: 290000f, compressiveFracture: 720000f, compressiveStrainAtYield: 264f,
            tensileYield: 145000f, tensileFracture: 360000f, tensileStrainAtYield: 264f,
            shearYield: 145000f, shearFracture: 360000f, shearStrainAtYield: 672f,
            maxEdge: 10000f), "Brass");

        Register(new RawMaterialProperties(
            MaterialId.MetalGold, MaterialCategory.Metal,
            solidDensity: 19320f, specificHeat: 129f, meltingPointK: 1337f, boilingPointK: 3129f,
            impactYield: 175000f, impactFracture: 350000f, impactStrainAtYield: 224f,
            compressiveYield: 175000f, compressiveFracture: 350000f, compressiveStrainAtYield: 224f,
            tensileYield: 50000f, tensileFracture: 100000f, tensileStrainAtYield: 224f,
            shearYield: 50000f, shearFracture: 100000f, shearStrainAtYield: 570f,
            maxEdge: 5000f), "Gold");

        Register(new RawMaterialProperties(
            MaterialId.MetalSilver, MaterialCategory.Metal,
            solidDensity: 10490f, specificHeat: 235f, meltingPointK: 1235f, boilingPointK: 2435f,
            impactYield: 350000f, impactFracture: 700000f, impactStrainAtYield: 422f,
            compressiveYield: 350000f, compressiveFracture: 700000f, compressiveStrainAtYield: 422f,
            tensileYield: 100000f, tensileFracture: 200000f, tensileStrainAtYield: 422f,
            shearYield: 100000f, shearFracture: 200000f, shearStrainAtYield: 1073f,
            maxEdge: 10000f), "Silver");

        Register(new RawMaterialProperties(
            MaterialId.MetalPlatinum, MaterialCategory.Metal,
            solidDensity: 21450f, specificHeat: 130f, meltingPointK: 2041f, boilingPointK: 4098f,
            impactYield: 350000f, impactFracture: 700000f, impactStrainAtYield: 208f,
            compressiveYield: 350000f, compressiveFracture: 700000f, compressiveStrainAtYield: 208f,
            tensileYield: 100000f, tensileFracture: 200000f, tensileStrainAtYield: 208f,
            shearYield: 100000f, shearFracture: 200000f, shearStrainAtYield: 529f,
            maxEdge: 10000f), "Platinum");

        Register(new RawMaterialProperties(
            MaterialId.MetalLead, MaterialCategory.Metal,
            solidDensity: 11340f, specificHeat: 130f, meltingPointK: 600f, boilingPointK: 2022f,
            impactYield: 50000f, impactFracture: 100000f, impactStrainAtYield: 312f,
            compressiveYield: 50000f, compressiveFracture: 100000f, compressiveStrainAtYield: 312f,
            tensileYield: 10000f, tensileFracture: 20000f, tensileStrainAtYield: 312f,
            shearYield: 10000f, shearFracture: 20000f, shearStrainAtYield: 795f,
            maxEdge: 1000f), "Lead");

        Register(new RawMaterialProperties(
            MaterialId.MetalTin, MaterialCategory.Metal,
            solidDensity: 7310f, specificHeat: 228f, meltingPointK: 505f, boilingPointK: 2875f,
            impactYield: 75000f, impactFracture: 150000f, impactStrainAtYield: 150f,
            compressiveYield: 75000f, compressiveFracture: 150000f, compressiveStrainAtYield: 150f,
            tensileYield: 15000f, tensileFracture: 30000f, tensileStrainAtYield: 150f,
            shearYield: 15000f, shearFracture: 30000f, shearStrainAtYield: 382f,
            maxEdge: 2000f), "Tin");

        Register(new RawMaterialProperties(
            MaterialId.MetalZinc, MaterialCategory.Metal,
            solidDensity: 7135f, specificHeat: 388f, meltingPointK: 693f, boilingPointK: 1180f,
            impactYield: 175000f, impactFracture: 350000f, impactStrainAtYield: 250f,
            compressiveYield: 175000f, compressiveFracture: 350000f, compressiveStrainAtYield: 250f,
            tensileYield: 50000f, tensileFracture: 100000f, tensileStrainAtYield: 250f,
            shearYield: 50000f, shearFracture: 100000f, shearStrainAtYield: 630f,
            maxEdge: 4000f), "Zinc");

        Register(new RawMaterialProperties(
            MaterialId.MetalNickel, MaterialCategory.Metal,
            solidDensity: 8800f, specificHeat: 444f, meltingPointK: 1728f, boilingPointK: 3186f,
            impactYield: 175000f, impactFracture: 560000f, impactStrainAtYield: 170f,
            compressiveYield: 175000f, compressiveFracture: 560000f, compressiveStrainAtYield: 170f,
            tensileYield: 50000f, tensileFracture: 160000f, tensileStrainAtYield: 170f,
            shearYield: 50000f, shearFracture: 160000f, shearStrainAtYield: 432f,
            maxEdge: 10000f), "Nickel");

        Register(new RawMaterialProperties(
            MaterialId.MetalElectrum, MaterialCategory.Metal,
            solidDensity: 15000f, specificHeat: 180f, meltingPointK: 1280f, boilingPointK: 2780f,
            impactYield: 245000f, impactFracture: 490000f, impactStrainAtYield: 300f,
            compressiveYield: 245000f, compressiveFracture: 490000f, compressiveStrainAtYield: 300f,
            tensileYield: 70000f, tensileFracture: 140000f, tensileStrainAtYield: 300f,
            shearYield: 70000f, shearFracture: 140000f, shearStrainAtYield: 760f,
            maxEdge: 8000f), "Electrum");

        Register(new RawMaterialProperties(
            MaterialId.MetalAdamantine, MaterialCategory.Metal,
            solidDensity: 200f, specificHeat: 7500f, meltingPointK: 14000f, boilingPointK: 28000f,
            impactYield: 5000000f, impactFracture: 9000000f, impactStrainAtYield: 1000f,
            compressiveYield: 5000000f, compressiveFracture: 9000000f, compressiveStrainAtYield: 1000f,
            tensileYield: 5000000f, tensileFracture: 9000000f, tensileStrainAtYield: 1000f,
            shearYield: 5000000f, shearFracture: 9000000f, shearStrainAtYield: 2500f,
            maxEdge: 100000f), "Adamantine");

        // ----------------------------------------------------
        // ORES
        // ----------------------------------------------------
        Register(new RawMaterialProperties(
            MaterialId.OreHematite, MaterialCategory.Ore,
            solidDensity: 5260f, specificHeat: 650f, meltingPointK: 1838f, boilingPointK: 3000f,
            impactYield: 120000f, impactFracture: 120000f, impactStrainAtYield: 120f,
            compressiveYield: 120000f, compressiveFracture: 120000f, compressiveStrainAtYield: 120f,
            tensileYield: 5000f, tensileFracture: 5000f, tensileStrainAtYield: 120f,
            shearYield: 5000f, shearFracture: 5000f, shearStrainAtYield: 120f,
            maxEdge: 10000f), "Hematite");

        Register(new RawMaterialProperties(
            MaterialId.OreMagnetite, MaterialCategory.Ore,
            solidDensity: 5180f, specificHeat: 650f, meltingPointK: 1870f, boilingPointK: 3000f,
            impactYield: 130000f, impactFracture: 130000f, impactStrainAtYield: 120f,
            compressiveYield: 130000f, compressiveFracture: 130000f, compressiveStrainAtYield: 120f,
            tensileYield: 5500f, tensileFracture: 5500f, tensileStrainAtYield: 120f,
            shearYield: 5500f, shearFracture: 5500f, shearStrainAtYield: 120f,
            maxEdge: 10000f), "Magnetite");

        Register(new RawMaterialProperties(
            MaterialId.OreLimonite, MaterialCategory.Ore,
            solidDensity: 3800f, specificHeat: 700f, meltingPointK: 1700f, boilingPointK: 2800f,
            impactYield: 70000f, impactFracture: 70000f, impactStrainAtYield: 140f,
            compressiveYield: 70000f, compressiveFracture: 70000f, compressiveStrainAtYield: 140f,
            tensileYield: 3500f, tensileFracture: 3500f, tensileStrainAtYield: 140f,
            shearYield: 3500f, shearFracture: 3500f, shearStrainAtYield: 140f,
            maxEdge: 8000f), "Limonite");

        Register(new RawMaterialProperties(
            MaterialId.OreMalachite, MaterialCategory.Ore,
            solidDensity: 4000f, specificHeat: 720f, meltingPointK: 1300f, boilingPointK: 2600f,
            impactYield: 80000f, impactFracture: 80000f, impactStrainAtYield: 130f,
            compressiveYield: 80000f, compressiveFracture: 80000f, compressiveStrainAtYield: 130f,
            tensileYield: 4000f, tensileFracture: 4000f, tensileStrainAtYield: 130f,
            shearYield: 4000f, shearFracture: 4000f, shearStrainAtYield: 130f,
            maxEdge: 9000f), "Malachite");

        Register(new RawMaterialProperties(
            MaterialId.OreKimberlite, MaterialCategory.Ore,
            solidDensity: 2900f, specificHeat: 800f, meltingPointK: 1550f, boilingPointK: 2700f,
            impactYield: 140000f, impactFracture: 140000f, impactStrainAtYield: 115f,
            compressiveYield: 140000f, compressiveFracture: 140000f, compressiveStrainAtYield: 115f,
            tensileYield: 6000f, tensileFracture: 6000f, tensileStrainAtYield: 115f,
            shearYield: 6000f, shearFracture: 6000f, shearStrainAtYield: 115f,
            maxEdge: 10000f), "Kimberlite");

        Register(new RawMaterialProperties(
            MaterialId.OreTetrahedrite, MaterialCategory.Ore,
            solidDensity: 4900f, specificHeat: 450f, meltingPointK: 1300f, boilingPointK: 2500f,
            impactYield: 85000f, impactFracture: 85000f, impactStrainAtYield: 130f,
            compressiveYield: 85000f, compressiveFracture: 85000f, compressiveStrainAtYield: 130f,
            tensileYield: 4200f, tensileFracture: 4200f, tensileStrainAtYield: 130f,
            shearYield: 4200f, shearFracture: 4200f, shearStrainAtYield: 130f,
            maxEdge: 8500f), "Tetrahedrite");

        Register(new RawMaterialProperties(
            MaterialId.OreNativeGold, MaterialCategory.Ore,
            solidDensity: 19300f, specificHeat: 129f, meltingPointK: 1337f, boilingPointK: 3129f,
            impactYield: 200000f, impactFracture: 500000f, impactStrainAtYield: 200f,
            compressiveYield: 200000f, compressiveFracture: 500000f, compressiveStrainAtYield: 200f,
            tensileYield: 100000f, tensileFracture: 220000f, tensileStrainAtYield: 200f,
            shearYield: 100000f, shearFracture: 220000f, shearStrainAtYield: 500f,
            maxEdge: 5000f), "Native Gold");

        Register(new RawMaterialProperties(
            MaterialId.OreNativeSilver, MaterialCategory.Ore,
            solidDensity: 10490f, specificHeat: 235f, meltingPointK: 1235f, boilingPointK: 2435f,
            impactYield: 170000f, impactFracture: 450000f, impactStrainAtYield: 210f,
            compressiveYield: 170000f, compressiveFracture: 450000f, compressiveStrainAtYield: 210f,
            tensileYield: 85000f, tensileFracture: 190000f, tensileStrainAtYield: 210f,
            shearYield: 85000f, shearFracture: 190000f, shearStrainAtYield: 520f,
            maxEdge: 6000f), "Native Silver");

        Register(new RawMaterialProperties(
            MaterialId.OreNativePlatinum, MaterialCategory.Ore,
            solidDensity: 21450f, specificHeat: 133f, meltingPointK: 2041f, boilingPointK: 4098f,
            impactYield: 240000f, impactFracture: 600000f, impactStrainAtYield: 180f,
            compressiveYield: 240000f, compressiveFracture: 600000f, compressiveStrainAtYield: 180f,
            tensileYield: 120000f, tensileFracture: 280000f, tensileStrainAtYield: 180f,
            shearYield: 120000f, shearFracture: 280000f, shearStrainAtYield: 450f,
            maxEdge: 8000f), "Native Platinum");

        Register(new RawMaterialProperties(
            MaterialId.OreCassiterite, MaterialCategory.Ore,
            solidDensity: 6980f, specificHeat: 350f, meltingPointK: 1900f, boilingPointK: 2800f,
            impactYield: 120000f, impactFracture: 120000f, impactStrainAtYield: 125f,
            compressiveYield: 120000f, compressiveFracture: 120000f, compressiveStrainAtYield: 125f,
            tensileYield: 5500f, tensileFracture: 5500f, tensileStrainAtYield: 125f,
            shearYield: 5500f, shearFracture: 5500f, shearStrainAtYield: 125f,
            maxEdge: 9000f), "Cassiterite");

        Register(new RawMaterialProperties(
            MaterialId.OreGalena, MaterialCategory.Ore,
            solidDensity: 7500f, specificHeat: 210f, meltingPointK: 1387f, boilingPointK: 2000f,
            impactYield: 80000f, impactFracture: 80000f, impactStrainAtYield: 140f,
            compressiveYield: 80000f, compressiveFracture: 80000f, compressiveStrainAtYield: 140f,
            tensileYield: 3800f, tensileFracture: 3800f, tensileStrainAtYield: 140f,
            shearYield: 3800f, shearFracture: 3800f, shearStrainAtYield: 140f,
            maxEdge: 7000f), "Galena");

        Register(new RawMaterialProperties(
            MaterialId.OreBauxite, MaterialCategory.Ore,
            solidDensity: 2400f, specificHeat: 900f, meltingPointK: 2300f, boilingPointK: 3200f,
            impactYield: 90000f, impactFracture: 90000f, impactStrainAtYield: 135f,
            compressiveYield: 90000f, compressiveFracture: 90000f, compressiveStrainAtYield: 135f,
            tensileYield: 4500f, tensileFracture: 4500f, tensileStrainAtYield: 135f,
            shearYield: 4500f, shearFracture: 4500f, shearStrainAtYield: 135f,
            maxEdge: 6000f), "Bauxite");

        Register(new RawMaterialProperties(
            MaterialId.OreSphalerite, MaterialCategory.Ore,
            solidDensity: 4050f, specificHeat: 510f, meltingPointK: 1450f, boilingPointK: 2200f,
            impactYield: 100000f, impactFracture: 100000f, impactStrainAtYield: 130f,
            compressiveYield: 100000f, compressiveFracture: 100000f, compressiveStrainAtYield: 130f,
            tensileYield: 5000f, tensileFracture: 5000f, tensileStrainAtYield: 130f,
            shearYield: 5000f, shearFracture: 5000f, shearStrainAtYield: 130f,
            maxEdge: 8000f), "Sphalerite");

        Register(new RawMaterialProperties(
            MaterialId.OreCinnabar, MaterialCategory.Ore,
            solidDensity: 8100f, specificHeat: 190f, meltingPointK: 853f, boilingPointK: 1100f,
            impactYield: 60000f, impactFracture: 60000f, impactStrainAtYield: 150f,
            compressiveYield: 60000f, compressiveFracture: 60000f, compressiveStrainAtYield: 150f,
            tensileYield: 3000f, tensileFracture: 3000f, tensileStrainAtYield: 150f,
            shearYield: 3000f, shearFracture: 3000f, shearStrainAtYield: 150f,
            maxEdge: 5000f), "Cinnabar");

        Register(new RawMaterialProperties(
            MaterialId.OreSkyStone, MaterialCategory.Ore,
            solidDensity: 2150f, specificHeat: 740f, meltingPointK: 1850f, boilingPointK: 3100f,
            impactYield: 180000f, impactFracture: 260000f, impactStrainAtYield: 120f,
            compressiveYield: 220000f, compressiveFracture: 310000f, compressiveStrainAtYield: 120f,
            tensileYield: 14000f, tensileFracture: 22000f, tensileStrainAtYield: 120f,
            shearYield: 16000f, shearFracture: 24000f, shearStrainAtYield: 120f,
            maxEdge: 7000f), "Magnetic Sky-Stone Ore");

        Register(new RawMaterialProperties(
            MaterialId.MineralSlag, MaterialCategory.Ore,
            solidDensity: 2500f, specificHeat: 850f, meltingPointK: 1550f, boilingPointK: 2400f,
            impactYield: 50000f, impactFracture: 50000f, impactStrainAtYield: 160f,
            compressiveYield: 50000f, compressiveFracture: 50000f, compressiveStrainAtYield: 160f,
            tensileYield: 2500f, tensileFracture: 2500f, tensileStrainAtYield: 160f,
            shearYield: 2500f, shearFracture: 2500f, shearStrainAtYield: 160f,
            maxEdge: 3000f), "Calcium Silicate Slag");

        // ----------------------------------------------------
        // GEMS
        // ----------------------------------------------------
        Register(new RawMaterialProperties(
            MaterialId.GemDiamond, MaterialCategory.Gem,
            solidDensity: 3510f, specificHeat: 516f, meltingPointK: 4000f, boilingPointK: 5100f,
            impactYield: 5000000f, impactFracture: 5000000f, impactStrainAtYield: 500f,
            compressiveYield: 5000000f, compressiveFracture: 5000000f, compressiveStrainAtYield: 500f,
            tensileYield: 2800000f, tensileFracture: 2800000f, tensileStrainAtYield: 500f,
            shearYield: 2800000f, shearFracture: 2800000f, shearStrainAtYield: 500f,
            maxEdge: 100000f), "Diamond");

        Register(new RawMaterialProperties(
            MaterialId.GemRuby, MaterialCategory.Gem,
            solidDensity: 4000f, specificHeat: 750f, meltingPointK: 2300f, boilingPointK: 3500f,
            impactYield: 4500000f, impactFracture: 4500000f, impactStrainAtYield: 450f,
            compressiveYield: 4500000f, compressiveFracture: 4500000f, compressiveStrainAtYield: 450f,
            tensileYield: 2200000f, tensileFracture: 2200000f, tensileStrainAtYield: 450f,
            shearYield: 2200000f, shearFracture: 2200000f, shearStrainAtYield: 450f,
            maxEdge: 80000f), "Ruby");

        Register(new RawMaterialProperties(
            MaterialId.GemSapphire, MaterialCategory.Gem,
            solidDensity: 4000f, specificHeat: 750f, meltingPointK: 2300f, boilingPointK: 3500f,
            impactYield: 4500000f, impactFracture: 4500000f, impactStrainAtYield: 450f,
            compressiveYield: 4500000f, compressiveFracture: 4500000f, compressiveStrainAtYield: 450f,
            tensileYield: 2200000f, tensileFracture: 2200000f, tensileStrainAtYield: 450f,
            shearYield: 2200000f, shearFracture: 2200000f, shearStrainAtYield: 450f,
            maxEdge: 80000f), "Sapphire");

        Register(new RawMaterialProperties(
            MaterialId.GemEmerald, MaterialCategory.Gem,
            solidDensity: 2760f, specificHeat: 800f, meltingPointK: 1700f, boilingPointK: 2800f,
            impactYield: 3800000f, impactFracture: 3800000f, impactStrainAtYield: 400f,
            compressiveYield: 3800000f, compressiveFracture: 3800000f, compressiveStrainAtYield: 400f,
            tensileYield: 1800000f, tensileFracture: 1800000f, tensileStrainAtYield: 400f,
            shearYield: 1800000f, shearFracture: 1800000f, shearStrainAtYield: 400f,
            maxEdge: 70000f), "Emerald");

        Register(new RawMaterialProperties(
            MaterialId.GemAmethyst, MaterialCategory.Gem,
            solidDensity: 2650f, specificHeat: 700f, meltingPointK: 1900f, boilingPointK: 3000f,
            impactYield: 3200000f, impactFracture: 3200000f, impactStrainAtYield: 350f,
            compressiveYield: 3200000f, compressiveFracture: 3200000f, compressiveStrainAtYield: 350f,
            tensileYield: 1500000f, tensileFracture: 1500000f, tensileStrainAtYield: 350f,
            shearYield: 1500000f, shearFracture: 1500000f, shearStrainAtYield: 350f,
            maxEdge: 60000f), "Amethyst");

        Register(new RawMaterialProperties(
            MaterialId.GemCrystal, MaterialCategory.Gem,
            solidDensity: 2650f, specificHeat: 700f, meltingPointK: 2100f, boilingPointK: 3200f,
            impactYield: 1200000f, impactFracture: 1200000f, impactStrainAtYield: 300f,
            compressiveYield: 1200000f, compressiveFracture: 1200000f, compressiveStrainAtYield: 300f,
            tensileYield: 600000f, tensileFracture: 600000f, tensileStrainAtYield: 300f,
            shearYield: 600000f, shearFracture: 600000f, shearStrainAtYield: 300f,
            maxEdge: 40000f), "Luminescent Crystal");

        Register(new RawMaterialProperties(
            MaterialId.GemOpal, MaterialCategory.Gem,
            solidDensity: 2100f, specificHeat: 750f, meltingPointK: 1850f, boilingPointK: 2800f,
            impactYield: 2800000f, impactFracture: 2800000f, impactStrainAtYield: 320f,
            compressiveYield: 2800000f, compressiveFracture: 2800000f, compressiveStrainAtYield: 320f,
            tensileYield: 1200000f, tensileFracture: 1200000f, tensileStrainAtYield: 320f,
            shearYield: 1200000f, shearFracture: 1200000f, shearStrainAtYield: 320f,
            maxEdge: 50000f), "Opal");

        Register(new RawMaterialProperties(
            MaterialId.GemLapisLazuli, MaterialCategory.Gem,
            solidDensity: 2800f, specificHeat: 760f, meltingPointK: 1600f, boilingPointK: 2600f,
            impactYield: 3000000f, impactFracture: 3000000f, impactStrainAtYield: 340f,
            compressiveYield: 3000000f, compressiveFracture: 3000000f, compressiveStrainAtYield: 340f,
            tensileYield: 1400000f, tensileFracture: 1400000f, tensileStrainAtYield: 340f,
            shearYield: 1400000f, shearFracture: 1400000f, shearStrainAtYield: 340f,
            maxEdge: 55000f), "Lapis Lazuli");

        Register(new RawMaterialProperties(
            MaterialId.ShatteredSpireStone, MaterialCategory.MetamorphicRock,
            solidDensity: 2150f, specificHeat: 840f, meltingPointK: 2100f, boilingPointK: 3400f,
            impactYield: 240000f, impactFracture: 260000f, impactStrainAtYield: 160f,
            compressiveYield: 240000f, compressiveFracture: 260000f, compressiveStrainAtYield: 160f,
            tensileYield: 28000f, tensileFracture: 32000f, tensileStrainAtYield: 140f,
            shearYield: 24000f, shearFracture: 28000f, shearStrainAtYield: 140f,
            maxEdge: 22000f), "Malachor V");

        // ----------------------------------------------------
        // FLUIDS & ORGANICS
        // ----------------------------------------------------
        Register(new RawMaterialProperties(
            MaterialId.LiquidWater, MaterialCategory.Liquid,
            solidDensity: 1000f, specificHeat: 4184f, meltingPointK: 273.15f, boilingPointK: 373.15f,
            impactYield: 1f, impactFracture: 1f, impactStrainAtYield: 10000f,
            compressiveYield: 1f, compressiveFracture: 1f, compressiveStrainAtYield: 10000f,
            tensileYield: 1f, tensileFracture: 1f, tensileStrainAtYield: 10000f,
            shearYield: 1f, shearFracture: 1f, shearStrainAtYield: 10000f,
            maxEdge: 1f), "Water");

        Register(new RawMaterialProperties(
            MaterialId.SolidIce, MaterialCategory.Liquid,
            solidDensity: 917f, specificHeat: 2050f, meltingPointK: 273.15f, boilingPointK: 373.15f,
            impactYield: 3000f, impactFracture: 3000f, impactStrainAtYield: 300f,
            compressiveYield: 3000f, compressiveFracture: 3000f, compressiveStrainAtYield: 300f,
            tensileYield: 1500f, tensileFracture: 1500f, tensileStrainAtYield: 300f,
            shearYield: 1500f, shearFracture: 1500f, shearStrainAtYield: 300f,
            maxEdge: 5000f), "Ice");

        Register(new RawMaterialProperties(
            MaterialId.SolidSnow, MaterialCategory.Organic,
            solidDensity: 450f, specificHeat: 2100f, meltingPointK: 273.15f, boilingPointK: 373.15f,
            impactYield: 800f, impactFracture: 1200f, impactStrainAtYield: 1500f,
            compressiveYield: 800f, compressiveFracture: 1200f, compressiveStrainAtYield: 1500f,
            tensileYield: 400f, tensileFracture: 600f, tensileStrainAtYield: 2000f,
            shearYield: 300f, shearFracture: 500f, shearStrainAtYield: 2000f,
            maxEdge: 100f), "Snow");

        Register(new RawMaterialProperties(
            MaterialId.WoodOak, MaterialCategory.Organic,
            solidDensity: 700f, specificHeat: 1700f, meltingPointK: 573.15f, boilingPointK: 700f,
            impactYield: 40000f, impactFracture: 70000f, impactStrainAtYield: 350f,
            compressiveYield: 40000f, compressiveFracture: 70000f, compressiveStrainAtYield: 350f,
            tensileYield: 90000f, tensileFracture: 120000f, tensileStrainAtYield: 350f,
            shearYield: 10000f, shearFracture: 20000f, shearStrainAtYield: 800f,
            maxEdge: 1000f), "Oak Wood");

        Register(new RawMaterialProperties(
            MaterialId.WoodPine, MaterialCategory.Organic,
            solidDensity: 510f, specificHeat: 1750f, meltingPointK: 550f, boilingPointK: 680f,
            impactYield: 32000f, impactFracture: 56000f, impactStrainAtYield: 380f,
            compressiveYield: 32000f, compressiveFracture: 56000f, compressiveStrainAtYield: 380f,
            tensileYield: 72000f, tensileFracture: 98000f, tensileStrainAtYield: 380f,
            shearYield: 8000f, shearFracture: 16000f, shearStrainAtYield: 850f,
            maxEdge: 900f), "Pine Wood");

        Register(new RawMaterialProperties(
            MaterialId.WoodRedwood, MaterialCategory.Organic,
            solidDensity: 550f, specificHeat: 1800f, meltingPointK: 580f, boilingPointK: 710f,
            impactYield: 48000f, impactFracture: 82000f, impactStrainAtYield: 380f,
            compressiveYield: 48000f, compressiveFracture: 82000f, compressiveStrainAtYield: 380f,
            tensileYield: 95000f, tensileFracture: 130000f, tensileStrainAtYield: 380f,
            shearYield: 12000f, shearFracture: 24000f, shearStrainAtYield: 850f,
            maxEdge: 1200f), "Redwood Wood");

        Register(new RawMaterialProperties(
            MaterialId.FloraLeaves, MaterialCategory.Organic,
            solidDensity: 120f, specificHeat: 3200f, meltingPointK: 350f, boilingPointK: 400f,
            impactYield: 200f, impactFracture: 400f, impactStrainAtYield: 5000f,
            compressiveYield: 200f, compressiveFracture: 400f, compressiveStrainAtYield: 5000f,
            tensileYield: 150f, tensileFracture: 300f, tensileStrainAtYield: 6000f,
            shearYield: 100f, shearFracture: 200f, shearStrainAtYield: 6000f,
            maxEdge: 0f), "Canopy Leaves");

        // Needle crowns hold more foliage mass per crown volume than broad crowns (2.5x the Canopy Leaves density); the
        // same density as the spore cap that spruce crowns used before, so spruce felling keeps its mass and fall.
        Register(new RawMaterialProperties(
            MaterialId.FloraNeedleLeaves, MaterialCategory.Organic,
            solidDensity: 300f, specificHeat: 3200f, meltingPointK: 350f, boilingPointK: 400f,
            impactYield: 200f, impactFracture: 400f, impactStrainAtYield: 5000f,
            compressiveYield: 200f, compressiveFracture: 400f, compressiveStrainAtYield: 5000f,
            tensileYield: 150f, tensileFracture: 300f, tensileStrainAtYield: 6000f,
            shearYield: 100f, shearFracture: 200f, shearStrainAtYield: 6000f,
            maxEdge: 0f), "Needle Leaves");

        Register(new RawMaterialProperties(
            MaterialId.FloraVine, MaterialCategory.Organic,
            solidDensity: 220f, specificHeat: 3400f, meltingPointK: 360f, boilingPointK: 410f,
            impactYield: 1200f, impactFracture: 2500f, impactStrainAtYield: 3500f,
            compressiveYield: 1200f, compressiveFracture: 2500f, compressiveStrainAtYield: 3500f,
            tensileYield: 5000f, tensileFracture: 9000f, tensileStrainAtYield: 4000f,
            shearYield: 1500f, shearFracture: 3000f, shearStrainAtYield: 3500f,
            maxEdge: 0f), "Hanging Vines");

        Register(new RawMaterialProperties(
            MaterialId.FloraPlumpHelmet, MaterialCategory.Organic,
            solidDensity: 350f, specificHeat: 3800f, meltingPointK: 330f, boilingPointK: 373f,
            impactYield: 500f, impactFracture: 1200f, impactStrainAtYield: 2500f,
            compressiveYield: 500f, compressiveFracture: 1200f, compressiveStrainAtYield: 2500f,
            tensileYield: 300f, tensileFracture: 800f, tensileStrainAtYield: 3000f,
            shearYield: 250f, shearFracture: 600f, shearStrainAtYield: 3000f,
            maxEdge: 0f), "Plump Helmet");

        Register(new RawMaterialProperties(
            MaterialId.FloraCaveWheat, MaterialCategory.Organic,
            solidDensity: 300f, specificHeat: 2100f, meltingPointK: 350f, boilingPointK: 400f,
            impactYield: 400f, impactFracture: 1000f, impactStrainAtYield: 2000f,
            compressiveYield: 400f, compressiveFracture: 1000f, compressiveStrainAtYield: 2000f,
            tensileYield: 250f, tensileFracture: 700f, tensileStrainAtYield: 2500f,
            shearYield: 200f, shearFracture: 500f, shearStrainAtYield: 2500f,
            maxEdge: 0f), "Cave Wheat");

        Register(new RawMaterialProperties(
            MaterialId.WoodTowerCap, MaterialCategory.Organic,
            solidDensity: 420f, specificHeat: 2500f, meltingPointK: 450f, boilingPointK: 600f,
            impactYield: 35000f, impactFracture: 60000f, impactStrainAtYield: 400f,
            compressiveYield: 35000f, compressiveFracture: 60000f, compressiveStrainAtYield: 400f,
            tensileYield: 80000f, tensileFracture: 110000f, tensileStrainAtYield: 400f,
            shearYield: 9000f, shearFracture: 18000f, shearStrainAtYield: 850f,
            maxEdge: 1000f), "Tower Cap Wood");

        Register(new RawMaterialProperties(
            MaterialId.FloraSporeCap, MaterialCategory.Organic,
            solidDensity: 300f, specificHeat: 3500f, meltingPointK: 350f, boilingPointK: 400f,
            impactYield: 1500f, impactFracture: 3000f, impactStrainAtYield: 2000f,
            compressiveYield: 1500f, compressiveFracture: 3000f, compressiveStrainAtYield: 2000f,
            tensileYield: 1000f, tensileFracture: 2000f, tensileStrainAtYield: 2500f,
            shearYield: 800f, shearFracture: 1600f, shearStrainAtYield: 2500f,
            maxEdge: 0f), "Spore Cap");

        Register(new RawMaterialProperties(
            MaterialId.FloraBioluminescentFungus, MaterialCategory.Organic,
            solidDensity: 280f, specificHeat: 3700f, meltingPointK: 340f, boilingPointK: 390f,
            impactYield: 800f, impactFracture: 1800f, impactStrainAtYield: 2200f,
            compressiveYield: 800f, compressiveFracture: 1800f, compressiveStrainAtYield: 2200f,
            tensileYield: 500f, tensileFracture: 1200f, tensileStrainAtYield: 2800f,
            shearYield: 400f, shearFracture: 900f, shearStrainAtYield: 2800f,
            maxEdge: 0f), "Bioluminescent Fungus");

        Register(new RawMaterialProperties(
            MaterialId.Bone, MaterialCategory.Organic,
            solidDensity: 1900f, specificHeat: 1300f, meltingPointK: 500f, boilingPointK: 750f,
            impactYield: 140000f, impactFracture: 140000f, impactStrainAtYield: 1000f,
            compressiveYield: 140000f, compressiveFracture: 140000f, compressiveStrainAtYield: 1000f,
            tensileYield: 115000f, tensileFracture: 130000f, tensileStrainAtYield: 1000f,
            shearYield: 50000f, shearFracture: 75000f, shearStrainAtYield: 1200f,
            maxEdge: 2000f), "Bone");

        // ----------------------------------------------------
        // MAGMA / MOLTEN SILICATES
        // ----------------------------------------------------
        Register(new RawMaterialProperties(
            MaterialId.LiquidMagma, MaterialCategory.Liquid,
            solidDensity: 2700f, specificHeat: 1200f, meltingPointK: 1100f, boilingPointK: 2800f,
            impactYield: 10f, impactFracture: 10f, impactStrainAtYield: 10000f,
            compressiveYield: 10f, compressiveFracture: 10f, compressiveStrainAtYield: 10000f,
            tensileYield: 1f, tensileFracture: 1f, tensileStrainAtYield: 10000f,
            shearYield: 1f, shearFracture: 1f, shearStrainAtYield: 10000f,
            maxEdge: 0f), "Magma");
    }
}
