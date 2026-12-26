using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Ecology;

public enum HabitatCreatureKind : byte
{
    Dwarf = 0,
    Bird = 1,
    Lizard = 2,
    Megafauna = 3,
    GiantCrab = 4
}

public enum WorldFeatureKind : byte
{
    None = 0,
    Tree = 1,
    Bed = 2,
    DiningTable = 3,
    Hearth = 4,
    WaterBasin = 5,
    HospitalBed = 6,
    Workshop = 7,
    MineralOutcrop = 8
}

public enum HabitatAffordance : byte
{
    None = 0,
    HarvestTimberForHouse = 1,
    CanopyHideAndForage = 2,
    TrampleAndTopple = 3,
    SleepAndRecover = 4,
    EatAtTable = 5,
    WarmthAndMorale = 6,
    DrinkAndClean = 7,
    MedicalHeal = 8,
    CraftGoods = 9,
    MineOre = 10
}

/// <summary>
/// Pure C# 0-allocation ecological affordance classifier.
/// Ensures every world feature (trees, beds, hearths, tables, water, outcrops) is recognized
/// and used differently according to each creature's anatomy, mass, and ecological role.
/// </summary>
public static class HabitatAffordanceEngine
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static HabitatAffordance EvaluateAffordance(
        HabitatCreatureKind creature,
        WorldFeatureKind feature,
        float creatureMassKg,
        float featureBreakThresholdKg = 450.0f)
    {
        return feature switch
        {
            WorldFeatureKind.Tree => creature switch
            {
                HabitatCreatureKind.Dwarf => HabitatAffordance.HarvestTimberForHouse,
                HabitatCreatureKind.Bird or HabitatCreatureKind.Lizard => HabitatAffordance.CanopyHideAndForage,
                HabitatCreatureKind.GiantCrab or HabitatCreatureKind.Megafauna =>
                    creatureMassKg >= featureBreakThresholdKg
                        ? HabitatAffordance.TrampleAndTopple
                        : HabitatAffordance.None,
                _ => HabitatAffordance.None
            },
            WorldFeatureKind.Bed => creature == HabitatCreatureKind.Dwarf ? HabitatAffordance.SleepAndRecover : HabitatAffordance.None,
            WorldFeatureKind.DiningTable => creature == HabitatCreatureKind.Dwarf ? HabitatAffordance.EatAtTable : HabitatAffordance.None,
            WorldFeatureKind.Hearth => creature == HabitatCreatureKind.Dwarf ? HabitatAffordance.WarmthAndMorale : HabitatAffordance.None,
            WorldFeatureKind.WaterBasin => HabitatAffordance.DrinkAndClean,
            WorldFeatureKind.HospitalBed => creature == HabitatCreatureKind.Dwarf ? HabitatAffordance.MedicalHeal : HabitatAffordance.None,
            WorldFeatureKind.Workshop => creature == HabitatCreatureKind.Dwarf ? HabitatAffordance.CraftGoods : HabitatAffordance.None,
            WorldFeatureKind.MineralOutcrop => creature == HabitatCreatureKind.Dwarf ? HabitatAffordance.MineOre : HabitatAffordance.None,
            _ => HabitatAffordance.None
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsTreeWoodMaterial(MaterialId mat) =>
        mat == MaterialId.WoodOak ||
        mat == MaterialId.WoodPine ||
        mat == MaterialId.WoodRedwood ||
        mat == MaterialId.WoodTowerCap;
}
