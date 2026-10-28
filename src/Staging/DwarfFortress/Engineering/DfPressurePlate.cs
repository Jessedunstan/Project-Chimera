using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Engineering;

/// <summary>
/// Unmanaged pressure plate sensor linking mechanical triggers to bridges, doors, and floodgates.
/// Pure unmanaged struct, zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfPressurePlate
{
    public uint PlateId;
    public Vector3 Position;
    public DfPressurePlateTriggerType TriggerType;
    public float ThresholdValue;          // Minimum kg or fluid depth (0-7)
    public bool IsTriggered;
    public uint SignalDurationTicks;      // How many ticks signal remains active
    public uint RemainingSignalTicks;
    public uint LinkedTargetId;           // Linked Bridge / Trap / Floodgate ID

    public DfPressurePlate(
        uint plateId,
        Vector3 position,
        DfPressurePlateTriggerType triggerType,
        float thresholdValue,
        uint linkedTargetId,
        uint signalDurationTicks = 120)
    {
        PlateId = plateId;
        Position = position;
        TriggerType = triggerType;
        ThresholdValue = thresholdValue;
        LinkedTargetId = linkedTargetId;
        SignalDurationTicks = signalDurationTicks;
        RemainingSignalTicks = 0;
        IsTriggered = false;
    }
}
