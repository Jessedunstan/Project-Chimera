using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Syndromes;

/// <summary>
/// Unmanaged mutable runtime state of an afflicted creature under syndrome infection.
/// Fully zero-allocation, tracking 60Hz tick progression and current symptom envelope.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfActiveSyndrome
{
    public uint AfflictedEntityId;
    public DfSyndromeDefinition Definition;
    public ulong InoculationMicroTick;
    public float CurrentSeverity;
    public DfSymptomFlags ActiveSymptoms;
    public bool IsActive;
    public bool IsResolved;

    public DfActiveSyndrome(uint afflictedEntityId, DfSyndromeDefinition definition, ulong inoculationMicroTick)
    {
        AfflictedEntityId = afflictedEntityId;
        Definition = definition;
        InoculationMicroTick = inoculationMicroTick;
        CurrentSeverity = 0.0f;
        ActiveSymptoms = DfSymptomFlags.None;
        IsActive = true;
        IsResolved = false;
    }
}
