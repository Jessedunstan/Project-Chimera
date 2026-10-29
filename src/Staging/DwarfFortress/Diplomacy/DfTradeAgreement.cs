using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Diplomacy;

public enum DfCaravanSeason : byte
{
    SpringElves = 0,
    SummerNomads = 1,
    AutumnDwarves = 2,
    WinterHumans = 3
}

/// <summary>
/// Unmanaged trade agreement record specifying commodity quotas and premium pricing multipliers.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfTradeAgreement
{
    public ushort TargetGoodCategory;
    public float ValueMultiplier; // e.g. 1.5x to 2.5x premium
    public uint QuotaTargetUnits;
    public uint DeliveredUnits;

    public bool IsFulfilled => DeliveredUnits >= QuotaTargetUnits;

    public DfTradeAgreement(ushort category, float multiplier, uint targetUnits)
    {
        TargetGoodCategory = category;
        ValueMultiplier = multiplier;
        QuotaTargetUnits = targetUnits;
        DeliveredUnits = 0;
    }
}

/// <summary>
/// Unmanaged merchant caravan record tracking wagon capacity, trade values, and diplomatic friction.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfCaravanRecord
{
    public uint CaravanId;
    public DfCaravanSeason Season;
    public float TotalWagonCapacityKg;
    public float CurrentCarriedWeightKg;
    public float AccumulatedTradeValue;
    public float DiplomaticFriction;
    public byte Flags; // 0x1 = IsActive, 0x2 = IsOffended, 0x4 = Departed

    public bool IsActive => (Flags & 0x1) != 0;
    public bool IsOffended => (Flags & 0x2) != 0;
    public bool HasDeparted => (Flags & 0x4) != 0;
    public float RemainingCapacityKg => System.MathF.Max(0.0f, TotalWagonCapacityKg - CurrentCarriedWeightKg);

    public DfCaravanRecord(uint caravanId, DfCaravanSeason season, float wagonCapacityKg)
    {
        CaravanId = caravanId;
        Season = season;
        TotalWagonCapacityKg = wagonCapacityKg;
        CurrentCarriedWeightKg = 0.0f;
        AccumulatedTradeValue = 0.0f;
        DiplomaticFriction = 0.0f;
        Flags = 0x1; // Active
    }
}
