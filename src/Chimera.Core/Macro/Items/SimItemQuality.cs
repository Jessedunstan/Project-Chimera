using System;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Craftsmanship and quality grades for physical items in Dwarf Fortress and RimWorld.
/// Dictates trade value multiplier, structural integrity, and edge precision.
/// </summary>
public enum SimItemQuality : byte
{
    /// <summary>Roughly forged or whittled; crude finish (-25% value, +30% contact area imperfection).</summary>
    Crude = 0,

    /// <summary>Standard artisan workmanship; baseline performance (1.0x value).</summary>
    Standard = 1,

    /// <summary>Carefully polished and balanced (+25% value, +10% sharpness retention).</summary>
    Fine = 2,

    /// <summary>Masterwork forging by a legendary smith (+100% value, +25% sharpness retention, causes proud thoughts).</summary>
    Masterwork = 3,

    /// <summary>Legendary artifact crafted during a strange mood (10x value, indestructible, unique name).</summary>
    Artifact = 4
}
