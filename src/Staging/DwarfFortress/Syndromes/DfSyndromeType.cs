using System;

namespace Chimera.Staging.DwarfFortress.Syndromes;

/// <summary>
/// Transmission vectors for Dwarf Fortress syndrome inoculation.
/// Maps directly to SYN_CONTACT, SYN_INHALED, SYN_INGESTED, SYN_INJECTED.
/// </summary>
[Flags]
public enum DfTransmissionVector : byte
{
    None = 0,
    Contact = 1 << 0,
    Inhaled = 1 << 1,
    Ingested = 1 << 2,
    Injected = 1 << 3
}

/// <summary>
/// Discrete symptom effects that can be triggered by active syndromes.
/// Maps directly to CE_PARALYSIS, CE_FEVER, CE_BLEEDING, CE_BLISTERS, CE_NECROSIS, etc.
/// </summary>
[Flags]
public enum DfSymptomFlags : uint
{
    None = 0,
    Pain = 1 << 0,
    Swelling = 1 << 1,
    Blisters = 1 << 2,
    Bruising = 1 << 3,
    Numbness = 1 << 4,
    Paralysis = 1 << 5,
    Fever = 1 << 6,
    Bleeding = 1 << 7,
    Necrosis = 1 << 8,
    Drowsiness = 1 << 9,
    Unconsciousness = 1 << 10,
    Convulsion = 1 << 11,
    CoughBlood = 1 << 12,
    VomitBlood = 1 << 13,
    Nausea = 1 << 14,
    ImpairFunction = 1 << 15
}
