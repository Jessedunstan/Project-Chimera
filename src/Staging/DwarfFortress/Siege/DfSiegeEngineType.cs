namespace Chimera.Staging.DwarfFortress.Siege;

/// <summary>
/// Type classification of Dwarf Fortress heavy mechanical siege weapons.
/// </summary>
public enum DfSiegeEngineType : byte
{
    None = 0,
    Catapult = 1, // Lobbed high-trajectory boulder weapon, crushing impact
    Ballista = 2  // Flat-trajectory heavy spear thrower, piercing multi-target penetration
}
