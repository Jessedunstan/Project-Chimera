using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Authoritative unmanaged item ownership, wear, and lifecycle engine.
/// Enforces Law I (Model-View Invariance), Law IX (Embodied Grounding), and Law X (Mass Conservation).
/// 
/// Solves canonical RPG and Dwarf Fortress item problems:
/// 1. Ownership & Theft Claims: Tracks legal/cultural owner vs current holder.
/// 2. Causal Edge Dulling: Striking hard granite dulls the edge tip and expands contact area.
/// 3. Mass-Conserving Sharpening: Grinding the edge restores sharpness while slightly decreasing mass.
/// 4. Surface Contamination: Blood, venom, and silt remain physically adhered to the weapon.
/// </summary>
public static class SimItemOwnershipEngine
{
    private static ulong _instanceCounter = 1000;

    /// <summary>A loaded save holds items with their ids: after this call, new items get ids above <paramref name="id"/>.</summary>
    public static void ReserveInstanceIdsThrough(ulong id)
    {
        ulong seen;
        while ((seen = System.Threading.Interlocked.Read(ref _instanceCounter)) < id
            && System.Threading.Interlocked.CompareExchange(ref _instanceCounter, id, seen) != seen)
        {
        }
    }

    /// <summary>
    /// Spawns a brand-new unique item instance from a canonical SimItemArchetypeId.
    /// Derives baseline physical parameters directly from the authoritative simulation registry.
    /// </summary>
    public static SimItemInstanceRecord CreateInstance(
        SimItemArchetypeId archetype,
        ulong crafterEntityId = 0,
        ulong ownerEntityId = 0,
        SimItemQuality quality = SimItemQuality.Standard,
        ulong microTick = 0)
    {
        var def = SimItemArchetypeRegistry.GetDefinition(archetype);
        return CreateInstance(
            archetype: archetype,
            material: def.DefaultMaterial,
            crafterEntityId: crafterEntityId,
            ownerEntityId: ownerEntityId,
            quality: quality,
            baseMassKg: def.BaseMassKg,
            baseSharpness: def.BaseSharpnessRatio,
            baseContactAreaMm2: def.BaseContactAreaMm2,
            microTick: microTick
        );
    }

    /// <summary>
    /// Spawns a brand-new unique item instance with explicit physical overrides.
    /// </summary>
    public static SimItemInstanceRecord CreateInstance(
        SimItemArchetypeId archetype,
        MaterialId material,
        ulong crafterEntityId,
        ulong ownerEntityId,
        SimItemQuality quality,
        float baseMassKg,
        float baseSharpness,
        float baseContactAreaMm2,
        ulong microTick = 0)
    {
        ulong id = System.Threading.Interlocked.Increment(ref _instanceCounter);

        // Quality modifiers
        float qualitySharpness = quality switch
        {
            SimItemQuality.Crude => baseSharpness * 0.85f,
            SimItemQuality.Fine => baseSharpness * 1.10f,
            SimItemQuality.Masterwork => baseSharpness * 1.25f,
            SimItemQuality.Artifact => baseSharpness * 1.50f,
            _ => baseSharpness
        };

        float qualityContactArea = quality switch
        {
            SimItemQuality.Crude => baseContactAreaMm2 * 1.30f,
            SimItemQuality.Fine => baseContactAreaMm2 * 0.90f,
            SimItemQuality.Masterwork => baseContactAreaMm2 * 0.75f,
            SimItemQuality.Artifact => baseContactAreaMm2 * 0.50f,
            _ => baseContactAreaMm2
        };

        return new SimItemInstanceRecord(
            instanceId: id,
            archetype: archetype,
            material: material,
            ownerEntityId: ownerEntityId,
            holderEntityId: ownerEntityId,
            crafterEntityId: crafterEntityId,
            quality: quality,
            location: ownerEntityId != 0 ? ItemSpatialLocationKind.EquippedInHand : ItemSpatialLocationKind.InWorldVoxelGround,
            worldPosition: Vector3.Zero,
            massKg: baseMassKg,
            sharpnessRatio: qualitySharpness,
            contactAreaMm2: qualityContactArea,
            creationMicroTick: microTick
        );
    }

    /// <summary>
    /// Executes an authoritative pickup of an item by an entity.
    /// </summary>
    public static void PickUpItem(
        ref SimItemInstanceRecord item,
        ulong pickerEntityId,
        ItemSpatialLocationKind locationKind = ItemSpatialLocationKind.EquippedInHand,
        ulong containerInstanceId = 0,
        byte slotIndex = 0)
    {
        item.HolderEntityId = pickerEntityId;
        item.Location = locationKind;
        item.ContainerInstanceId = containerInstanceId;
        item.ContainerSlotIndex = slotIndex;
        item.LinearVelocityMs = Vector3.Zero;

        // If the item has no legal owner yet (e.g. wild/forged/unowned item), picker claims ownership
        if (item.OwnerEntityId == 0)
        {
            item.OwnerEntityId = pickerEntityId;
        }
    }

    /// <summary>
    /// Drops an item from an entity's hands or pockets onto the ground.
    /// </summary>
    public static void DropItem(ref SimItemInstanceRecord item, Vector3 dropPosition)
    {
        item.HolderEntityId = 0;
        item.Location = ItemSpatialLocationKind.InWorldVoxelGround;
        item.WorldPosition = dropPosition;
        item.ContainerInstanceId = 0;
        item.ContainerSlotIndex = 0;
        item.LinearVelocityMs = Vector3.Zero;
    }

    /// <summary>
    /// Formally reassigns the legal/cultural ownership of an item (e.g. barter, inheritance, or gift).
    /// </summary>
    public static void TransferOwnership(ref SimItemInstanceRecord item, ulong newOwnerEntityId)
    {
        item.OwnerEntityId = newOwnerEntityId;
    }

    /// <summary>
    /// Determines whether the item is currently stolen or borrowed against the owner's claim.
    /// </summary>
    public static bool IsStolen(in SimItemInstanceRecord item, ulong currentHolderId)
    {
        if (item.OwnerEntityId == 0) return false; // Unowned / communal
        if (currentHolderId == 0) return false;   // Lying on floor
        return item.OwnerEntityId != currentHolderId;
    }

    /// <summary>
    /// Applies authentic Dwarf Fortress kinetic tool dulling upon impacting a solid voxel.
    /// Dulls the edge tip and expands contact area Atip based on target hardness and strike momentum.
    /// </summary>
    public static void ApplyStrikeWear(ref SimItemInstanceRecord item, float strikeMomentum, float targetHardnessKpa)
    {
        // Artifacts do not suffer wear
        if (item.Quality == SimItemQuality.Artifact) return;

        // Hard rock (>4000 kPa) causes accelerated micro-chipping of cutting edges
        float hardnessFactor = MathF.Max(0.1f, targetHardnessKpa / 4800.0f);
        float abrasion = strikeMomentum * hardnessFactor * 0.0008f;

        item.WearAccumulated += abrasion;

        // Progressively expand contact area Atip (dulling edge)
        float maxArea = item.ContactAreaMm2 * 3.5f;
        item.ContactAreaMm2 = MathF.Min(maxArea, item.ContactAreaMm2 + abrasion * 0.15f);

        // Decay sharpness ratio
        item.SharpnessRatio = MathF.Max(0.04f, item.SharpnessRatio - abrasion * 0.02f);
    }

    /// <summary>
    /// Sharpening at a grindstone restores edge sharpness and concentrates contact area Atip,
    /// but consumes a microscopic fraction of blade mass (Law X: Mass Conservation).
    /// </summary>
    public static void SharpenItem(ref SimItemInstanceRecord item, float grindRatio = 0.003f)
    {
        // Artifacts cannot be ground down
        if (item.Quality == SimItemQuality.Artifact) return;

        // Restores razor edge and resets wear
        item.WearAccumulated = 0.0f;
        item.SharpnessRatio = MathF.Min(2.5f, item.SharpnessRatio * 1.35f);
        item.ContactAreaMm2 = MathF.Max(0.5f, item.ContactAreaMm2 * 0.70f);

        // Mass conservation: steel removed as grinding dust
        item.MassKg = MathF.Max(0.01f, item.MassKg * (1.0f - grindRatio));
    }

    /// <summary>
    /// Stains the weapon or tool with blood, venom, or silt.
    /// </summary>
    public static void Contaminate(ref SimItemInstanceRecord item, MaterialId contaminantMaterial)
    {
        item.Contaminant = contaminantMaterial;
    }

    /// <summary>
    /// Cleans the weapon blade in water, removing all contaminants.
    /// </summary>
    public static void CleanBlade(ref SimItemInstanceRecord item)
    {
        item.Contaminant = MaterialId.None;
    }
}
