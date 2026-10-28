namespace Chimera.Staging.DwarfFortress.Engineering;

/// <summary>
/// Operational design of a Dwarf Fortress mechanical bridge.
/// </summary>
public enum DfBridgeType : byte
{
    Retracting = 0, // Vanishes/retracts into floor, dropping creatures into chasm
    Raising = 1     // Swings upward into a fortified vertical wall; slams down as an Atom Smasher
}

/// <summary>
/// Dynamic state machine of a bridge during opening/closing cycles.
/// </summary>
public enum DfBridgeState : byte
{
    Lowered = 0,   // Fully closed, acts as traversable solid floor
    Raising = 1,   // Transitioning upward
    Raised = 2,    // Fully open: vertical barrier wall (Raising) or empty gap (Retracting)
    Lowering = 3   // Transitioning downward (delivers atom-smasher kinetic crush on touchdown)
}

/// <summary>
/// Trigger conditions for Dwarf Fortress pressure plates.
/// </summary>
public enum DfPressurePlateTriggerType : byte
{
    CreatureWeight = 0, // Activated when cumulative entity mass >= threshold
    FluidDepth = 1      // Activated when water or magma depth >= threshold (e.g. 4..7)
}
