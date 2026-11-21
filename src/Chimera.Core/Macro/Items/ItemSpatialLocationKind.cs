using System;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Physical spatial grounding state of an item in the world.
/// Eliminates "ghost items" by enforcing rigid model-view containment.
/// </summary>
public enum ItemSpatialLocationKind : byte
{
    /// <summary>Unspawned or pooled in engine cache.</summary>
    Unspawned = 0,

    /// <summary>Equipped actively in actor's hand socket (ready for kinetic strikes or block placement).</summary>
    EquippedInHand = 1,

    /// <summary>Stored inside apparel pocket, belt pouch, or expedition backpack.</summary>
    CarriedInContainer = 2,

    /// <summary>Lying physically on a solid voxel surface in the 3D world with resting collision.</summary>
    InWorldVoxelGround = 3,

    /// <summary>In active ballistic flight (fired from a crossbow, thrown by a titan, or propelled by explosion).</summary>
    BallisticInFlight = 4,

    /// <summary>Embedded deeply inside target anatomical tissue (e.g. an arrow or dagger stuck in a lung).</summary>
    EmbeddedInTissue = 5,

    /// <summary>Stored inside an in-world voxel chest, storage crate, or communal stockpile container.</summary>
    StoredInWorldContainer = 6
}
