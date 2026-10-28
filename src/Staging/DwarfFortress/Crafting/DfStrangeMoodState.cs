using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Crafting;

/// <summary>
/// Unmanaged mutable state tracking an active Strange Mood of a dwarf artisan.
/// Zero GC allocations, evaluated deterministically at 60Hz.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfStrangeMoodState
{
    public uint CrafterEntityId;
    public DfStrangeMoodType MoodType;
    public DfCraftingDemandFlags DemandsRequired;
    public DfCraftingDemandFlags DemandsSatisfied;
    public ulong StartMicroTick;
    public uint TimeoutTicks;
    public ushort TargetWorkshopId;
    public bool IsWorkshopClaimed;
    public bool IsCompleted;
    public DfInsanityType InsanityResult;

    public DfStrangeMoodState(
        uint crafterEntityId,
        DfStrangeMoodType moodType,
        DfCraftingDemandFlags demandsRequired,
        ulong startMicroTick,
        uint timeoutTicks = 60000,
        ushort targetWorkshopId = 1)
    {
        CrafterEntityId = crafterEntityId;
        MoodType = moodType;
        DemandsRequired = demandsRequired;
        DemandsSatisfied = DfCraftingDemandFlags.None;
        StartMicroTick = startMicroTick;
        TimeoutTicks = timeoutTicks;
        TargetWorkshopId = targetWorkshopId;
        IsWorkshopClaimed = false;
        IsCompleted = false;
        InsanityResult = DfInsanityType.None;
    }

    public readonly bool AreAllDemandsMet => (DemandsSatisfied & DemandsRequired) == DemandsRequired;
}
