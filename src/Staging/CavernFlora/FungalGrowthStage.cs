namespace Chimera.Staging.CavernFlora;

/// <summary>
/// 4-stage Dwarf Fortress subterranean fungal growth cycle for Plump Helmets (<c>FloraPlumpHelmet</c>).
/// </summary>
public enum FungalGrowthStage : byte
{
    /// <summary>Stage 0: Spores/Mycelium embedded in mud silt (0% - 25%). Low visibility, initial rooting.</summary>
    Spores = 0,

    /// <summary>Stage 1: Fungal Sprout / Pinhead button (25% - 50%). Emerging tender purple cap.</summary>
    Sprout = 1,

    /// <summary>Stage 2: Stalk & Immature Cap (50% - 90%). Fleshy pale stem with growing dome.</summary>
    Stalk = 2,

    /// <summary>Stage 3: Mature Fruiting Body (90% - 100%). Plump, harvestable DF staple mushroom.</summary>
    Mature = 3,

    /// <summary>Stage 4: Harvested bed stub, awaiting clearing or reseeding.</summary>
    Harvested = 4
}
