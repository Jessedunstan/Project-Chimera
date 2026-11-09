using System;

namespace Chimera.Staging.DwarfFortress.Materials;

/// <summary>
/// Static lookup table containing canonical Dwarf Fortress material tensors and constants.
/// Indexed by ushort MaterialCode for zero-allocation O(1) performance.
/// </summary>
public static class DfMaterialManifest
{
    public const ushort MatNone = 0;

    // Metals (1-20)
    public const ushort MatIron = 1;
    public const ushort MatSteel = 2;
    public const ushort MatPigIron = 3;
    public const ushort MatCopper = 4;
    public const ushort MatBronze = 5;
    public const ushort MatGold = 6;
    public const ushort MatSilver = 7;
    public const ushort MatPlatinum = 8;
    public const ushort MatLead = 9;
    public const ushort MatTin = 10;
    public const ushort MatZinc = 11;
    public const ushort MatBrass = 12;
    public const ushort MatElectrum = 13;
    public const ushort MatAdamantine = 14;

    // Rocks (21-50)
    public const ushort MatLimestone = 21;
    public const ushort MatDolomite = 22;
    public const ushort MatChalk = 23;
    public const ushort MatMarble = 24;
    public const ushort MatSandstone = 25;
    public const ushort MatQuartzite = 26;
    public const ushort MatSlate = 27;
    public const ushort MatGranite = 28;
    public const ushort MatGabbro = 29;
    public const ushort MatBasalt = 30;
    public const ushort MatObsidian = 31;

    // Ores & Fuels (51-80)
    public const ushort MatHematite = 51;
    public const ushort MatMagnetite = 52;
    public const ushort MatMalachite = 53;
    public const ushort MatCassiterite = 54;
    public const ushort MatNativeGold = 55;
    public const ushort MatNativePlatinum = 56;
    public const ushort MatKimberlite = 57;
    public const ushort MatBituminousCoal = 58;
    public const ushort MatLignite = 59;

    // Gems (81-100)
    public const ushort MatDiamond = 81;
    public const ushort MatRuby = 82;
    public const ushort MatSapphire = 83;

    // Fluids & Organics (101-120)
    public const ushort MatWater = 101;
    public const ushort MatIce = 102;
    public const ushort MatMagma = 103;
    public const ushort MatWoodOak = 110;
    public const ushort MatSoilDirt = 111;
    public const ushort MatClay = 112;

    private static readonly DfMaterialTensor[] Registry = new DfMaterialTensor[128];

    static DfMaterialManifest()
    {
        // -------------------------------------------------------------
        // METALS
        // -------------------------------------------------------------
        // Iron
        Register(new DfMaterialTensor(
            MatIron, category: 1, flags: 0x8,
            solidDensity: 7850f, specificHeat: 450f, meltingPointK: 1811f, boilingPointK: 3134f,
            ignitePointK: 0f, heatDamagePointK: 1700f, coldDamagePointK: 0f,
            impactYield: 540000f, impactFracture: 1080000f, impactStrainAtYield: 257f,
            compressiveYield: 540000f, compressiveFracture: 1080000f, compressiveStrainAtYield: 257f,
            tensileYield: 270000f, tensileFracture: 540000f, tensileStrainAtYield: 257f,
            torsionYield: 270000f, torsionFracture: 540000f, torsionStrainAtYield: 654f,
            shearYield: 270000f, shearFracture: 540000f, shearStrainAtYield: 654f,
            bendingYield: 270000f, bendingFracture: 540000f, bendingStrainAtYield: 257f,
            maxEdge: 10000f));

        // Steel
        Register(new DfMaterialTensor(
            MatSteel, category: 1, flags: 0x8 | 0x1,
            solidDensity: 7850f, specificHeat: 500f, meltingPointK: 1800f, boilingPointK: 3100f,
            ignitePointK: 0f, heatDamagePointK: 1750f, coldDamagePointK: 0f,
            impactYield: 1505000f, impactFracture: 2520000f, impactStrainAtYield: 717f,
            compressiveYield: 1505000f, compressiveFracture: 2520000f, compressiveStrainAtYield: 717f,
            tensileYield: 752500f, tensileFracture: 1260000f, tensileStrainAtYield: 717f,
            torsionYield: 752500f, torsionFracture: 1260000f, torsionStrainAtYield: 1823f,
            shearYield: 752500f, shearFracture: 1260000f, shearStrainAtYield: 1823f,
            bendingYield: 752500f, bendingFracture: 1260000f, bendingStrainAtYield: 717f,
            maxEdge: 10000f));

        // Pig Iron
        Register(new DfMaterialTensor(
            MatPigIron, category: 1, flags: 0x8,
            solidDensity: 7500f, specificHeat: 460f, meltingPointK: 1473f, boilingPointK: 2800f,
            ignitePointK: 0f, heatDamagePointK: 1400f, coldDamagePointK: 0f,
            impactYield: 350000f, impactFracture: 700000f, impactStrainAtYield: 300f,
            compressiveYield: 700000f, compressiveFracture: 1400000f, compressiveStrainAtYield: 300f,
            tensileYield: 140000f, tensileFracture: 280000f, tensileStrainAtYield: 300f,
            torsionYield: 140000f, torsionFracture: 280000f, torsionStrainAtYield: 700f,
            shearYield: 140000f, shearFracture: 280000f, shearStrainAtYield: 700f,
            bendingYield: 140000f, bendingFracture: 280000f, bendingStrainAtYield: 300f,
            maxEdge: 8000f));

        // Copper
        Register(new DfMaterialTensor(
            MatCopper, category: 1, flags: 0x8,
            solidDensity: 8930f, specificHeat: 385f, meltingPointK: 1358f, boilingPointK: 2835f,
            ignitePointK: 0f, heatDamagePointK: 1300f, coldDamagePointK: 0f,
            impactYield: 245000f, impactFracture: 770000f, impactStrainAtYield: 217f,
            compressiveYield: 245000f, compressiveFracture: 770000f, compressiveStrainAtYield: 217f,
            tensileYield: 70000f, tensileFracture: 220000f, tensileStrainAtYield: 217f,
            torsionYield: 70000f, torsionFracture: 220000f, torsionStrainAtYield: 551f,
            shearYield: 70000f, shearFracture: 220000f, shearStrainAtYield: 551f,
            bendingYield: 70000f, bendingFracture: 220000f, bendingStrainAtYield: 217f,
            maxEdge: 10000f));

        // Bronze
        Register(new DfMaterialTensor(
            MatBronze, category: 1, flags: 0x8,
            solidDensity: 8250f, specificHeat: 380f, meltingPointK: 1223f, boilingPointK: 2600f,
            ignitePointK: 0f, heatDamagePointK: 1200f, coldDamagePointK: 0f,
            impactYield: 602000f, impactFracture: 1008000f, impactStrainAtYield: 528f,
            compressiveYield: 602000f, compressiveFracture: 1008000f, compressiveStrainAtYield: 528f,
            tensileYield: 301000f, tensileFracture: 504000f, tensileStrainAtYield: 528f,
            torsionYield: 301000f, torsionFracture: 504000f, torsionStrainAtYield: 1342f,
            shearYield: 301000f, shearFracture: 504000f, shearStrainAtYield: 1342f,
            bendingYield: 301000f, bendingFracture: 504000f, bendingStrainAtYield: 528f,
            maxEdge: 10000f));

        // Gold
        Register(new DfMaterialTensor(
            MatGold, category: 1, flags: 0x8,
            solidDensity: 19320f, specificHeat: 129f, meltingPointK: 1337f, boilingPointK: 3129f,
            ignitePointK: 0f, heatDamagePointK: 1300f, coldDamagePointK: 0f,
            impactYield: 175000f, impactFracture: 350000f, impactStrainAtYield: 224f,
            compressiveYield: 175000f, compressiveFracture: 350000f, compressiveStrainAtYield: 224f,
            tensileYield: 50000f, tensileFracture: 100000f, tensileStrainAtYield: 224f,
            torsionYield: 50000f, torsionFracture: 100000f, torsionStrainAtYield: 570f,
            shearYield: 50000f, shearFracture: 100000f, shearStrainAtYield: 570f,
            bendingYield: 50000f, bendingFracture: 100000f, bendingStrainAtYield: 224f,
            maxEdge: 5000f));

        // Silver
        Register(new DfMaterialTensor(
            MatSilver, category: 1, flags: 0x8,
            solidDensity: 10490f, specificHeat: 235f, meltingPointK: 1235f, boilingPointK: 2435f,
            ignitePointK: 0f, heatDamagePointK: 1200f, coldDamagePointK: 0f,
            impactYield: 350000f, impactFracture: 700000f, impactStrainAtYield: 422f,
            compressiveYield: 350000f, compressiveFracture: 700000f, compressiveStrainAtYield: 422f,
            tensileYield: 100000f, tensileFracture: 200000f, tensileStrainAtYield: 422f,
            torsionYield: 100000f, torsionFracture: 200000f, torsionStrainAtYield: 1073f,
            shearYield: 100000f, shearFracture: 200000f, shearStrainAtYield: 1073f,
            bendingYield: 100000f, bendingFracture: 200000f, bendingStrainAtYield: 422f,
            maxEdge: 10000f));

        // Platinum
        Register(new DfMaterialTensor(
            MatPlatinum, category: 1, flags: 0x8 | 0x1,
            solidDensity: 21450f, specificHeat: 130f, meltingPointK: 2041f, boilingPointK: 4098f,
            ignitePointK: 0f, heatDamagePointK: 2000f, coldDamagePointK: 0f,
            impactYield: 350000f, impactFracture: 700000f, impactStrainAtYield: 208f,
            compressiveYield: 350000f, compressiveFracture: 700000f, compressiveStrainAtYield: 208f,
            tensileYield: 100000f, tensileFracture: 200000f, tensileStrainAtYield: 208f,
            torsionYield: 100000f, torsionFracture: 200000f, torsionStrainAtYield: 529f,
            shearYield: 100000f, shearFracture: 200000f, shearStrainAtYield: 529f,
            bendingYield: 100000f, bendingFracture: 200000f, bendingStrainAtYield: 208f,
            maxEdge: 10000f));

        // Adamantine
        Register(new DfMaterialTensor(
            MatAdamantine, category: 1, flags: 0x8 | 0x1,
            solidDensity: 200f, specificHeat: 7500f, meltingPointK: 14000f, boilingPointK: 28000f,
            ignitePointK: 0f, heatDamagePointK: 13500f, coldDamagePointK: 0f,
            impactYield: 5000000f, impactFracture: 9000000f, impactStrainAtYield: 1000f,
            compressiveYield: 5000000f, compressiveFracture: 9000000f, compressiveStrainAtYield: 1000f,
            tensileYield: 5000000f, tensileFracture: 9000000f, tensileStrainAtYield: 1000f,
            torsionYield: 5000000f, torsionFracture: 9000000f, torsionStrainAtYield: 2500f,
            shearYield: 5000000f, shearFracture: 9000000f, shearStrainAtYield: 2500f,
            bendingYield: 5000000f, bendingFracture: 9000000f, bendingStrainAtYield: 1000f,
            maxEdge: 100000f));

        // -------------------------------------------------------------
        // ROCKS & FLUX
        // -------------------------------------------------------------
        // Limestone (Flux)
        Register(new DfMaterialTensor(
            MatLimestone, category: 2, flags: 0x4,
            solidDensity: 2710f, specificHeat: 880f, meltingPointK: 1600f, boilingPointK: 2800f,
            ignitePointK: 0f, heatDamagePointK: 1550f, coldDamagePointK: 0f,
            impactYield: 80000f, impactFracture: 80000f, impactStrainAtYield: 133f,
            compressiveYield: 80000f, compressiveFracture: 80000f, compressiveStrainAtYield: 133f,
            tensileYield: 4000f, tensileFracture: 4000f, tensileStrainAtYield: 133f,
            torsionYield: 4000f, torsionFracture: 4000f, torsionStrainAtYield: 133f,
            shearYield: 4000f, shearFracture: 4000f, shearStrainAtYield: 133f,
            bendingYield: 4000f, bendingFracture: 4000f, bendingStrainAtYield: 133f,
            maxEdge: 10000f));

        // Dolomite (Flux)
        Register(new DfMaterialTensor(
            MatDolomite, category: 2, flags: 0x4,
            solidDensity: 2840f, specificHeat: 890f, meltingPointK: 1650f, boilingPointK: 2850f,
            ignitePointK: 0f, heatDamagePointK: 1600f, coldDamagePointK: 0f,
            impactYield: 90000f, impactFracture: 90000f, impactStrainAtYield: 130f,
            compressiveYield: 90000f, compressiveFracture: 90000f, compressiveStrainAtYield: 130f,
            tensileYield: 4500f, tensileFracture: 4500f, tensileStrainAtYield: 130f,
            torsionYield: 4500f, torsionFracture: 4500f, torsionStrainAtYield: 130f,
            shearYield: 4500f, shearFracture: 4500f, shearStrainAtYield: 130f,
            bendingYield: 4500f, bendingFracture: 4500f, bendingStrainAtYield: 130f,
            maxEdge: 10000f));

        // Chalk (Flux)
        Register(new DfMaterialTensor(
            MatChalk, category: 2, flags: 0x4,
            solidDensity: 2300f, specificHeat: 910f, meltingPointK: 1550f, boilingPointK: 2700f,
            ignitePointK: 0f, heatDamagePointK: 1500f, coldDamagePointK: 0f,
            impactYield: 40000f, impactFracture: 40000f, impactStrainAtYield: 160f,
            compressiveYield: 40000f, compressiveFracture: 40000f, compressiveStrainAtYield: 160f,
            tensileYield: 2000f, tensileFracture: 2000f, tensileStrainAtYield: 160f,
            torsionYield: 2000f, torsionFracture: 2000f, torsionStrainAtYield: 160f,
            shearYield: 2000f, shearFracture: 2000f, shearStrainAtYield: 160f,
            bendingYield: 2000f, bendingFracture: 2000f, bendingStrainAtYield: 160f,
            maxEdge: 6000f));

        // Marble (Flux)
        Register(new DfMaterialTensor(
            MatMarble, category: 3, flags: 0x4,
            solidDensity: 2700f, specificHeat: 880f, meltingPointK: 1570f, boilingPointK: 2800f,
            ignitePointK: 0f, heatDamagePointK: 1520f, coldDamagePointK: 0f,
            impactYield: 90000f, impactFracture: 90000f, impactStrainAtYield: 120f,
            compressiveYield: 90000f, compressiveFracture: 90000f, compressiveStrainAtYield: 120f,
            tensileYield: 5000f, tensileFracture: 5000f, tensileStrainAtYield: 120f,
            torsionYield: 5000f, torsionFracture: 5000f, torsionStrainAtYield: 120f,
            shearYield: 5000f, shearFracture: 5000f, shearStrainAtYield: 120f,
            bendingYield: 5000f, bendingFracture: 5000f, bendingStrainAtYield: 120f,
            maxEdge: 10000f));

        // Gabbro (Intrusive, MagmaSafe)
        Register(new DfMaterialTensor(
            MatGabbro, category: 4, flags: 0x1,
            solidDensity: 3000f, specificHeat: 820f, meltingPointK: 1520f, boilingPointK: 2700f,
            ignitePointK: 0f, heatDamagePointK: 1480f, coldDamagePointK: 0f,
            impactYield: 160000f, impactFracture: 160000f, impactStrainAtYield: 112f,
            compressiveYield: 160000f, compressiveFracture: 160000f, compressiveStrainAtYield: 112f,
            tensileYield: 6500f, tensileFracture: 6500f, tensileStrainAtYield: 112f,
            torsionYield: 6500f, torsionFracture: 6500f, torsionStrainAtYield: 112f,
            shearYield: 6500f, shearFracture: 6500f, shearStrainAtYield: 112f,
            bendingYield: 6500f, bendingFracture: 6500f, bendingStrainAtYield: 112f,
            maxEdge: 10000f));

        // Obsidian (Extrusive, Super Sharp)
        Register(new DfMaterialTensor(
            MatObsidian, category: 4, flags: 0x1,
            solidDensity: 2600f, specificHeat: 830f, meltingPointK: 1373f, boilingPointK: 2500f,
            ignitePointK: 0f, heatDamagePointK: 1350f, coldDamagePointK: 0f,
            impactYield: 110000f, impactFracture: 110000f, impactStrainAtYield: 100f,
            compressiveYield: 110000f, compressiveFracture: 110000f, compressiveStrainAtYield: 100f,
            tensileYield: 7000f, tensileFracture: 7000f, tensileStrainAtYield: 100f,
            torsionYield: 7000f, torsionFracture: 7000f, torsionStrainAtYield: 100f,
            shearYield: 7000f, shearFracture: 7000f, shearStrainAtYield: 100f,
            bendingYield: 7000f, bendingFracture: 7000f, bendingStrainAtYield: 100f,
            maxEdge: 100000f));

        // Sandstone
        Register(new DfMaterialTensor(
            MatSandstone, category: 2, flags: 0,
            solidDensity: 2200f, specificHeat: 920f, meltingPointK: 1450f, boilingPointK: 2500f,
            ignitePointK: 0f, heatDamagePointK: 1400f, coldDamagePointK: 0f,
            impactYield: 60000f, impactFracture: 60000f, impactStrainAtYield: 150f,
            compressiveYield: 60000f, compressiveFracture: 60000f, compressiveStrainAtYield: 150f,
            tensileYield: 3000f, tensileFracture: 3000f, tensileStrainAtYield: 150f,
            torsionYield: 3000f, torsionFracture: 3000f, torsionStrainAtYield: 150f,
            shearYield: 3000f, shearFracture: 3000f, shearStrainAtYield: 150f,
            bendingYield: 3000f, bendingFracture: 3000f, bendingStrainAtYield: 150f,
            maxEdge: 8000f));

        // Quartzite
        Register(new DfMaterialTensor(
            MatQuartzite, category: 3, flags: 0,
            solidDensity: 2650f, specificHeat: 750f, meltingPointK: 1950f, boilingPointK: 3000f,
            ignitePointK: 0f, heatDamagePointK: 1900f, coldDamagePointK: 0f,
            impactYield: 180000f, impactFracture: 180000f, impactStrainAtYield: 110f,
            compressiveYield: 180000f, compressiveFracture: 180000f, compressiveStrainAtYield: 110f,
            tensileYield: 12000f, tensileFracture: 12000f, tensileStrainAtYield: 110f,
            torsionYield: 12000f, torsionFracture: 12000f, torsionStrainAtYield: 110f,
            shearYield: 12000f, shearFracture: 12000f, shearStrainAtYield: 110f,
            bendingYield: 12000f, bendingFracture: 12000f, bendingStrainAtYield: 110f,
            maxEdge: 15000f));

        // Slate
        Register(new DfMaterialTensor(
            MatSlate, category: 3, flags: 0,
            solidDensity: 2750f, specificHeat: 820f, meltingPointK: 1500f, boilingPointK: 2700f,
            ignitePointK: 0f, heatDamagePointK: 1450f, coldDamagePointK: 0f,
            impactYield: 100000f, impactFracture: 100000f, impactStrainAtYield: 125f,
            compressiveYield: 100000f, compressiveFracture: 100000f, compressiveStrainAtYield: 125f,
            tensileYield: 6000f, tensileFracture: 6000f, tensileStrainAtYield: 125f,
            torsionYield: 6000f, torsionFracture: 6000f, torsionStrainAtYield: 125f,
            shearYield: 6000f, shearFracture: 6000f, shearStrainAtYield: 125f,
            bendingYield: 6000f, bendingFracture: 6000f, bendingStrainAtYield: 125f,
            maxEdge: 12000f));

        // Granite
        Register(new DfMaterialTensor(
            MatGranite, category: 4, flags: 0,
            solidDensity: 2680f, specificHeat: 790f, meltingPointK: 1488f, boilingPointK: 2600f,
            ignitePointK: 0f, heatDamagePointK: 1450f, coldDamagePointK: 0f,
            impactYield: 130000f, impactFracture: 130000f, impactStrainAtYield: 120f,
            compressiveYield: 130000f, compressiveFracture: 130000f, compressiveStrainAtYield: 120f,
            tensileYield: 4800f, tensileFracture: 4800f, tensileStrainAtYield: 120f,
            torsionYield: 4800f, torsionFracture: 4800f, torsionStrainAtYield: 120f,
            shearYield: 4800f, shearFracture: 4800f, shearStrainAtYield: 120f,
            bendingYield: 4800f, bendingFracture: 4800f, bendingStrainAtYield: 120f,
            maxEdge: 10000f));

        // Basalt
        Register(new DfMaterialTensor(
            MatBasalt, category: 4, flags: 0x1,
            solidDensity: 3000f, specificHeat: 840f, meltingPointK: 1473f, boilingPointK: 2600f,
            ignitePointK: 0f, heatDamagePointK: 1450f, coldDamagePointK: 0f,
            impactYield: 150000f, impactFracture: 150000f, impactStrainAtYield: 110f,
            compressiveYield: 150000f, compressiveFracture: 150000f, compressiveStrainAtYield: 110f,
            tensileYield: 6000f, tensileFracture: 6000f, tensileStrainAtYield: 110f,
            torsionYield: 6000f, torsionFracture: 6000f, torsionStrainAtYield: 110f,
            shearYield: 6000f, shearFracture: 6000f, shearStrainAtYield: 110f,
            bendingYield: 6000f, bendingFracture: 6000f, bendingStrainAtYield: 110f,
            maxEdge: 12000f));

        // -------------------------------------------------------------
        // GEMS
        // -------------------------------------------------------------
        // Diamond
        Register(new DfMaterialTensor(
            MatDiamond, category: 5, flags: 0x1,
            solidDensity: 3510f, specificHeat: 516f, meltingPointK: 4000f, boilingPointK: 5100f,
            ignitePointK: 0f, heatDamagePointK: 3800f, coldDamagePointK: 0f,
            impactYield: 5000000f, impactFracture: 5000000f, impactStrainAtYield: 500f,
            compressiveYield: 5000000f, compressiveFracture: 5000000f, compressiveStrainAtYield: 500f,
            tensileYield: 2800000f, tensileFracture: 2800000f, tensileStrainAtYield: 500f,
            torsionYield: 2800000f, torsionFracture: 2800000f, torsionStrainAtYield: 500f,
            shearYield: 2800000f, shearFracture: 2800000f, shearStrainAtYield: 500f,
            bendingYield: 2800000f, bendingFracture: 2800000f, bendingStrainAtYield: 500f,
            maxEdge: 100000f));

        // -------------------------------------------------------------
        // FLUIDS
        // -------------------------------------------------------------
        // Water
        Register(new DfMaterialTensor(
            MatWater, category: 6, flags: 0,
            solidDensity: 1000f, specificHeat: 4184f, meltingPointK: 273.15f, boilingPointK: 373.15f,
            ignitePointK: 0f, heatDamagePointK: 0f, coldDamagePointK: 0f,
            impactYield: 1f, impactFracture: 1f, impactStrainAtYield: 10000f,
            compressiveYield: 1f, compressiveFracture: 1f, compressiveStrainAtYield: 10000f,
            tensileYield: 1f, tensileFracture: 1f, tensileStrainAtYield: 10000f,
            torsionYield: 1f, torsionFracture: 1f, torsionStrainAtYield: 10000f,
            shearYield: 1f, shearFracture: 1f, shearStrainAtYield: 10000f,
            bendingYield: 1f, bendingFracture: 1f, bendingStrainAtYield: 10000f,
            maxEdge: 1f));

        // Ice
        Register(new DfMaterialTensor(
            MatIce, category: 6, flags: 0,
            solidDensity: 917f, specificHeat: 2050f, meltingPointK: 273.15f, boilingPointK: 373.15f,
            ignitePointK: 0f, heatDamagePointK: 273.15f, coldDamagePointK: 0f,
            impactYield: 3000f, impactFracture: 6000f, impactStrainAtYield: 1000f,
            compressiveYield: 3000f, compressiveFracture: 6000f, compressiveStrainAtYield: 1000f,
            tensileYield: 1000f, tensileFracture: 2000f, tensileStrainAtYield: 1000f,
            torsionYield: 1000f, torsionFracture: 2000f, torsionStrainAtYield: 1000f,
            shearYield: 1000f, shearFracture: 2000f, shearStrainAtYield: 1000f,
            bendingYield: 1000f, bendingFracture: 2000f, bendingStrainAtYield: 1000f,
            maxEdge: 5000f));

        // Magma
        Register(new DfMaterialTensor(
            MatMagma, category: 6, flags: 0x1,
            solidDensity: 2800f, specificHeat: 1200f, meltingPointK: 1373f, boilingPointK: 2500f,
            ignitePointK: 0f, heatDamagePointK: 0f, coldDamagePointK: 0f,
            impactYield: 10f, impactFracture: 10f, impactStrainAtYield: 10000f,
            compressiveYield: 10f, compressiveFracture: 10f, compressiveStrainAtYield: 10000f,
            tensileYield: 1f, tensileFracture: 1f, tensileStrainAtYield: 10000f,
            torsionYield: 1f, torsionFracture: 1f, torsionStrainAtYield: 10000f,
            shearYield: 1f, shearFracture: 1f, shearStrainAtYield: 10000f,
            bendingYield: 1f, bendingFracture: 1f, bendingStrainAtYield: 10000f,
            maxEdge: 1f));

        // -------------------------------------------------------------
        // ORES, FUELS & GEMS
        // -------------------------------------------------------------
        // Bituminous Coal (Flammable Fuel)
        Register(new DfMaterialTensor(
            MatBituminousCoal, category: 4, flags: 0x2,
            solidDensity: 1346f, specificHeat: 1260f, meltingPointK: 600f, boilingPointK: 900f,
            ignitePointK: 800f, heatDamagePointK: 700f, coldDamagePointK: 0f,
            impactYield: 20000f, impactFracture: 40000f, impactStrainAtYield: 800f,
            compressiveYield: 20000f, compressiveFracture: 40000f, compressiveStrainAtYield: 800f,
            tensileYield: 10000f, tensileFracture: 20000f, tensileStrainAtYield: 800f,
            torsionYield: 10000f, torsionFracture: 20000f, torsionStrainAtYield: 800f,
            shearYield: 10000f, shearFracture: 20000f, shearStrainAtYield: 800f,
            bendingYield: 10000f, bendingFracture: 20000f, bendingStrainAtYield: 800f,
            maxEdge: 1000f));

        // Lignite (Flammable Fuel)
        Register(new DfMaterialTensor(
            MatLignite, category: 4, flags: 0x2,
            solidDensity: 1200f, specificHeat: 1300f, meltingPointK: 550f, boilingPointK: 850f,
            ignitePointK: 750f, heatDamagePointK: 650f, coldDamagePointK: 0f,
            impactYield: 15000f, impactFracture: 30000f, impactStrainAtYield: 900f,
            compressiveYield: 15000f, compressiveFracture: 30000f, compressiveStrainAtYield: 900f,
            tensileYield: 8000f, tensileFracture: 16000f, tensileStrainAtYield: 900f,
            torsionYield: 8000f, torsionFracture: 16000f, torsionStrainAtYield: 900f,
            shearYield: 8000f, shearFracture: 16000f, shearStrainAtYield: 900f,
            bendingYield: 8000f, bendingFracture: 16000f, bendingStrainAtYield: 900f,
            maxEdge: 800f));

        // Hematite (Primary Iron Ore)
        Register(new DfMaterialTensor(
            MatHematite, category: 4, flags: 0,
            solidDensity: 5260f, specificHeat: 650f, meltingPointK: 1838f, boilingPointK: 3000f,
            ignitePointK: 0f, heatDamagePointK: 1500f, coldDamagePointK: 0f,
            impactYield: 150000f, impactFracture: 300000f, impactStrainAtYield: 400f,
            compressiveYield: 150000f, compressiveFracture: 300000f, compressiveStrainAtYield: 400f,
            tensileYield: 60000f, tensileFracture: 120000f, tensileStrainAtYield: 400f,
            torsionYield: 60000f, torsionFracture: 120000f, torsionStrainAtYield: 400f,
            shearYield: 60000f, shearFracture: 120000f, shearStrainAtYield: 400f,
            bendingYield: 60000f, bendingFracture: 120000f, bendingStrainAtYield: 400f,
            maxEdge: 5000f));

        // Magnetite (High-yield Iron Ore)
        Register(new DfMaterialTensor(
            MatMagnetite, category: 4, flags: 0,
            solidDensity: 5175f, specificHeat: 650f, meltingPointK: 1860f, boilingPointK: 3000f,
            ignitePointK: 0f, heatDamagePointK: 1500f, coldDamagePointK: 0f,
            impactYield: 160000f, impactFracture: 320000f, impactStrainAtYield: 380f,
            compressiveYield: 160000f, compressiveFracture: 320000f, compressiveStrainAtYield: 380f,
            tensileYield: 65000f, tensileFracture: 130000f, tensileStrainAtYield: 380f,
            torsionYield: 65000f, torsionFracture: 130000f, torsionStrainAtYield: 380f,
            shearYield: 65000f, shearFracture: 130000f, shearStrainAtYield: 380f,
            bendingYield: 65000f, bendingFracture: 130000f, bendingStrainAtYield: 380f,
            maxEdge: 5000f));

        // Malachite (Copper Ore)
        Register(new DfMaterialTensor(
            MatMalachite, category: 4, flags: 0,
            solidDensity: 4000f, specificHeat: 700f, meltingPointK: 1356f, boilingPointK: 2835f,
            ignitePointK: 0f, heatDamagePointK: 1000f, coldDamagePointK: 0f,
            impactYield: 100000f, impactFracture: 200000f, impactStrainAtYield: 500f,
            compressiveYield: 100000f, compressiveFracture: 200000f, compressiveStrainAtYield: 500f,
            tensileYield: 40000f, tensileFracture: 80000f, tensileStrainAtYield: 500f,
            torsionYield: 40000f, torsionFracture: 80000f, torsionStrainAtYield: 500f,
            shearYield: 40000f, shearFracture: 80000f, shearStrainAtYield: 500f,
            bendingYield: 40000f, bendingFracture: 80000f, bendingStrainAtYield: 500f,
            maxEdge: 4000f));

        // Cassiterite (Tin Ore)
        Register(new DfMaterialTensor(
            MatCassiterite, category: 4, flags: 0,
            solidDensity: 6990f, specificHeat: 350f, meltingPointK: 1900f, boilingPointK: 2870f,
            ignitePointK: 0f, heatDamagePointK: 1200f, coldDamagePointK: 0f,
            impactYield: 120000f, impactFracture: 240000f, impactStrainAtYield: 450f,
            compressiveYield: 120000f, compressiveFracture: 240000f, compressiveStrainAtYield: 450f,
            tensileYield: 50000f, tensileFracture: 100000f, tensileStrainAtYield: 450f,
            torsionYield: 50000f, torsionFracture: 100000f, torsionStrainAtYield: 450f,
            shearYield: 50000f, shearFracture: 100000f, shearStrainAtYield: 450f,
            bendingYield: 50000f, bendingFracture: 100000f, bendingStrainAtYield: 450f,
            maxEdge: 4000f));

        // Native Gold
        Register(new DfMaterialTensor(
            MatNativeGold, category: 1, flags: 0x8,
            solidDensity: 19320f, specificHeat: 129f, meltingPointK: 1337f, boilingPointK: 3129f,
            ignitePointK: 0f, heatDamagePointK: 1200f, coldDamagePointK: 0f,
            impactYield: 80000f, impactFracture: 160000f, impactStrainAtYield: 1000f,
            compressiveYield: 80000f, compressiveFracture: 160000f, compressiveStrainAtYield: 1000f,
            tensileYield: 40000f, tensileFracture: 80000f, tensileStrainAtYield: 1000f,
            torsionYield: 40000f, torsionFracture: 80000f, torsionStrainAtYield: 1000f,
            shearYield: 40000f, shearFracture: 80000f, shearStrainAtYield: 1000f,
            bendingYield: 40000f, bendingFracture: 80000f, bendingStrainAtYield: 1000f,
            maxEdge: 2000f));

        // Native Platinum
        Register(new DfMaterialTensor(
            MatNativePlatinum, category: 1, flags: 0x8,
            solidDensity: 21450f, specificHeat: 130f, meltingPointK: 2041f, boilingPointK: 4098f,
            ignitePointK: 0f, heatDamagePointK: 1800f, coldDamagePointK: 0f,
            impactYield: 140000f, impactFracture: 280000f, impactStrainAtYield: 600f,
            compressiveYield: 140000f, compressiveFracture: 280000f, compressiveStrainAtYield: 600f,
            tensileYield: 70000f, tensileFracture: 140000f, tensileStrainAtYield: 600f,
            torsionYield: 70000f, torsionFracture: 140000f, torsionStrainAtYield: 600f,
            shearYield: 70000f, shearFracture: 140000f, shearStrainAtYield: 600f,
            bendingYield: 70000f, bendingFracture: 140000f, bendingStrainAtYield: 600f,
            maxEdge: 4000f));

        // Kimberlite (Diamond Host Rock)
        Register(new DfMaterialTensor(
            MatKimberlite, category: 4, flags: 0,
            solidDensity: 2700f, specificHeat: 850f, meltingPointK: 1473f, boilingPointK: 2500f,
            ignitePointK: 0f, heatDamagePointK: 1300f, coldDamagePointK: 0f,
            impactYield: 80000f, impactFracture: 160000f, impactStrainAtYield: 400f,
            compressiveYield: 80000f, compressiveFracture: 160000f, compressiveStrainAtYield: 400f,
            tensileYield: 30000f, tensileFracture: 60000f, tensileStrainAtYield: 400f,
            torsionYield: 30000f, torsionFracture: 60000f, torsionStrainAtYield: 400f,
            shearYield: 30000f, shearFracture: 60000f, shearStrainAtYield: 400f,
            bendingYield: 30000f, bendingFracture: 60000f, bendingStrainAtYield: 400f,
            maxEdge: 3000f));

        // Diamond (Precious Gem)
        Register(new DfMaterialTensor(
            MatDiamond, category: 5, flags: 0,
            solidDensity: 3520f, specificHeat: 509f, meltingPointK: 4000f, boilingPointK: 5000f,
            ignitePointK: 1000f, heatDamagePointK: 3500f, coldDamagePointK: 0f,
            impactYield: 4000000f, impactFracture: 6000000f, impactStrainAtYield: 100f,
            compressiveYield: 4000000f, compressiveFracture: 6000000f, compressiveStrainAtYield: 100f,
            tensileYield: 1500000f, tensileFracture: 2500000f, tensileStrainAtYield: 100f,
            torsionYield: 1500000f, torsionFracture: 2500000f, torsionStrainAtYield: 100f,
            shearYield: 1500000f, shearFracture: 2500000f, shearStrainAtYield: 100f,
            bendingYield: 1500000f, bendingFracture: 2500000f, bendingStrainAtYield: 100f,
            maxEdge: 50000f));

        // Ruby (Precious Gem)
        Register(new DfMaterialTensor(
            MatRuby, category: 5, flags: 0,
            solidDensity: 4020f, specificHeat: 750f, meltingPointK: 2320f, boilingPointK: 3250f,
            ignitePointK: 0f, heatDamagePointK: 2000f, coldDamagePointK: 0f,
            impactYield: 2500000f, impactFracture: 4000000f, impactStrainAtYield: 150f,
            compressiveYield: 2500000f, compressiveFracture: 4000000f, compressiveStrainAtYield: 150f,
            tensileYield: 1000000f, tensileFracture: 1800000f, tensileStrainAtYield: 150f,
            torsionYield: 1000000f, torsionFracture: 1800000f, torsionStrainAtYield: 150f,
            shearYield: 1000000f, shearFracture: 1800000f, shearStrainAtYield: 150f,
            bendingYield: 1000000f, bendingFracture: 1800000f, bendingStrainAtYield: 150f,
            maxEdge: 35000f));

        // Sapphire (Precious Gem)
        Register(new DfMaterialTensor(
            MatSapphire, category: 5, flags: 0,
            solidDensity: 3980f, specificHeat: 750f, meltingPointK: 2320f, boilingPointK: 3250f,
            ignitePointK: 0f, heatDamagePointK: 2000f, coldDamagePointK: 0f,
            impactYield: 2500000f, impactFracture: 4000000f, impactStrainAtYield: 150f,
            compressiveYield: 2500000f, compressiveFracture: 4000000f, compressiveStrainAtYield: 150f,
            tensileYield: 1000000f, tensileFracture: 1800000f, tensileStrainAtYield: 150f,
            torsionYield: 1000000f, torsionFracture: 1800000f, torsionStrainAtYield: 150f,
            shearYield: 1000000f, shearFracture: 1800000f, shearStrainAtYield: 150f,
            bendingYield: 1000000f, bendingFracture: 1800000f, bendingStrainAtYield: 150f,
            maxEdge: 35000f));

        // Oak Wood
        Register(new DfMaterialTensor(
            MatWoodOak, category: 7, flags: 0x2,
            solidDensity: 700f, specificHeat: 1700f, meltingPointK: 573.15f, boilingPointK: 700f,
            ignitePointK: 573.15f, heatDamagePointK: 450f, coldDamagePointK: 0f,
            impactYield: 40000f, impactFracture: 70000f, impactStrainAtYield: 350f,
            compressiveYield: 40000f, compressiveFracture: 70000f, compressiveStrainAtYield: 350f,
            tensileYield: 90000f, tensileFracture: 120000f, tensileStrainAtYield: 350f,
            torsionYield: 10000f, torsionFracture: 20000f, torsionStrainAtYield: 800f,
            shearYield: 10000f, shearFracture: 20000f, shearStrainAtYield: 800f,
            bendingYield: 90000f, bendingFracture: 120000f, bendingStrainAtYield: 350f,
            maxEdge: 1000f));

        // Soil / Dirt (Uncompacted earth - low shear yield, highly prone to hydraulic blowout)
        Register(new DfMaterialTensor(
            MatSoilDirt, category: 2, flags: 0,
            solidDensity: 1500f, specificHeat: 800f, meltingPointK: 1400f, boilingPointK: 2400f,
            ignitePointK: 0f, heatDamagePointK: 1200f, coldDamagePointK: 0f,
            impactYield: 100f, impactFracture: 200f, impactStrainAtYield: 500f,
            compressiveYield: 300f, compressiveFracture: 500f, compressiveStrainAtYield: 500f,
            tensileYield: 20f, tensileFracture: 40f, tensileStrainAtYield: 500f,
            torsionYield: 20f, torsionFracture: 40f, torsionStrainAtYield: 500f,
            shearYield: 25f, shearFracture: 50f, shearStrainAtYield: 500f,
            bendingYield: 20f, bendingFracture: 40f, bendingStrainAtYield: 500f,
            maxEdge: 100f));

        // Clay (Cohesive sedimentary soil - moderate hydraulic shear resistance)
        Register(new DfMaterialTensor(
            MatClay, category: 2, flags: 0,
            solidDensity: 1700f, specificHeat: 900f, meltingPointK: 1500f, boilingPointK: 2500f,
            ignitePointK: 0f, heatDamagePointK: 1300f, coldDamagePointK: 0f,
            impactYield: 250f, impactFracture: 400f, impactStrainAtYield: 400f,
            compressiveYield: 600f, compressiveFracture: 1000f, compressiveStrainAtYield: 400f,
            tensileYield: 60f, tensileFracture: 100f, tensileStrainAtYield: 400f,
            torsionYield: 60f, torsionFracture: 100f, torsionStrainAtYield: 400f,
            shearYield: 80f, shearFracture: 150f, shearStrainAtYield: 400f,
            bendingYield: 60f, bendingFracture: 100f, bendingStrainAtYield: 400f,
            maxEdge: 200f));
    }

    public static DfMaterialTensor Get(ushort code)
    {
        return code < Registry.Length ? Registry[code] : Registry[0];
    }

    private static void Register(DfMaterialTensor tensor)
    {
        if (tensor.MaterialCode < Registry.Length)
        {
            Registry[tensor.MaterialCode] = tensor;
        }
    }
}
