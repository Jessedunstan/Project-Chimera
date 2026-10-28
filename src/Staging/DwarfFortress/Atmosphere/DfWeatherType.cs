namespace Chimera.Staging.DwarfFortress.Atmosphere;

/// <summary>
/// Precipitation types in Dwarf Fortress, including both natural atmospheric cycles
/// and warped evil biome weather hazards.
/// </summary>
public enum DfPrecipitationType : byte
{
    None = 0,
    Rain = 1,           // Standard liquid rainfall, fills cisterns, creates dynamic mud
    Snow = 2,           // Frozen solid precipitation below 10,000 Urist, accumulates snowdrifts
    FreezingRain = 3,   // Supercooled droplets that flash-freeze into ice sheets on impact
    BloodRain = 4,      // Evil precipitation: warm arterial blood rain causing terror and dread
    ThrillingSludge = 5,// Evil precipitation: viscous contact toxin inducing severe blistering and necrosis
    FoulFog = 6         // Evil airborne cloud: rolling mist that blinds, suffocates, or induces decay
}
