using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Metallurgy;

public enum DfAlloyType : byte
{
    RawCopperSmelt = 0,
    RawIronSmelt = 1,
    Bronze = 2,
    BismuthBronze = 3,
    Brass = 4,
    Electrum = 5,
    PigIron = 6,
    Steel = 7,
    RoseGold = 8,
    SterlingSilver = 9
}

/// <summary>
/// Unmanaged crucible state tracking thermal energy, reagent stoichiometry, and reaction progress.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfSmeltingCrucible
{
    public uint CrucibleId;
    public DfAlloyType TargetAlloy;
    public float CurrentTemperatureUrist;
    public float RequiredTemperatureUrist;
    public float ReactionProgress; // 0.0 to 1.0
    public float ReactionRatePerSecond; // Base reaction rate
    public float FluxPurity; // 0.0 to 1.0 (calcite/limestone/marble)
    public byte OutputBarYield;
    public byte Flags; // 0x1 = IsActive, 0x2 = RequiresFlux, 0x4 = IsCompleted, 0x8 = InsufficientHeat

    public bool IsActive => (Flags & 0x1) != 0;
    public bool RequiresFlux => (Flags & 0x2) != 0;
    public bool IsCompleted => (Flags & 0x4) != 0;
    public bool InsufficientHeat => (Flags & 0x8) != 0;

    public DfSmeltingCrucible(
        uint crucibleId,
        DfAlloyType targetAlloy,
        float currentTempUrist,
        float requiredTempUrist,
        float reactionRatePerSecond,
        float fluxPurity,
        byte outputBarYield,
        bool requiresFlux)
    {
        CrucibleId = crucibleId;
        TargetAlloy = targetAlloy;
        CurrentTemperatureUrist = currentTempUrist;
        RequiredTemperatureUrist = requiredTempUrist;
        ReactionProgress = 0.0f;
        ReactionRatePerSecond = reactionRatePerSecond;
        FluxPurity = Math.Clamp(fluxPurity, 0.0f, 1.0f);
        OutputBarYield = outputBarYield;

        byte f = 0x1; // Active
        if (requiresFlux) f |= 0x2;
        if (currentTempUrist < requiredTempUrist) f |= 0x8;
        Flags = f;
    }
}
