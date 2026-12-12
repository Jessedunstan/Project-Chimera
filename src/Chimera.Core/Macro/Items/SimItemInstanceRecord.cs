using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Unmanaged concrete instance record for a physical item in Project Chimera.
/// Blittable struct with 0-byte steady-state GC allocations.
/// 
/// Solves the classic RPG "Identical Duplicate" and "Ghost Item" flaws:
/// - Every individual item possesses a globally unique 64-bit InstanceId.
/// - Distinct OwnerEntityId vs HolderEntityId enables authentic Dwarf Fortress
///   ownership claims, emotional attachments, and theft grievances.
/// - Dynamic physical wear tracks progressive edge dulling (expanding contact area Atip)
///   and mass-conserving sharpening wear.
/// - Contaminant tracks surface blood, venom, or silt coatings.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SimItemInstanceRecord : IEquatable<SimItemInstanceRecord>
{
    /// <summary>Globally unique 64-bit item instance identifier.</summary>
    public ulong InstanceId;

    /// <summary>Canonical archetype ID from the master item catalog (e.g. IronPickaxe, FineDagger).</summary>
    public SimItemArchetypeId Archetype;

    /// <summary>Material composition of the item head / main body.</summary>
    public MaterialId Material;

    /// <summary>Legal, cultural, or emotional owner entity ID (0 = unowned/wild/communal stockpile).</summary>
    public ulong OwnerEntityId;

    /// <summary>Entity ID currently physically holding or carrying the item (0 = lying on ground/unheld).</summary>
    public ulong HolderEntityId;

    /// <summary>Entity ID of the artisan/smith who crafted this item (for family heirlooms and proud thoughts).</summary>
    public ulong CrafterEntityId;

    /// <summary>Craftsmanship quality tier.</summary>
    public SimItemQuality Quality;

    /// <summary>Physical location kind in the simulation world.</summary>
    public ItemSpatialLocationKind Location;

    /// <summary>World coordinate position when lying on ground or in ballistic flight.</summary>
    public Vector3 WorldPosition;

    /// <summary>Ballistic trajectory velocity in m/s when thrown or fired.</summary>
    public Vector3 LinearVelocityMs;

    /// <summary>Physical mass in kilograms (decreases microscopically on sharpening grindstones).</summary>
    public float MassKg;

    /// <summary>Current sharpness ratio (1.0 = razor, 0.85 = chisel pick, 0.05 = blunt hammer).</summary>
    public float SharpnessRatio;

    /// <summary>Effective contact area at the leading edge/tip in mm² (expands as edge dulls).</summary>
    public float ContactAreaMm2;

    /// <summary>Accumulated kinetic abrasion wear before edge micro-fracture.</summary>
    public float WearAccumulated;

    /// <summary>Fluid or tissue coating the blade (e.g. Blood, Venom, Mud, Acid).</summary>
    public MaterialId Contaminant;

    /// <summary>If stored inside a container (backpack, belt pouch, pocket), the container's InstanceId.</summary>
    public ulong ContainerInstanceId;

    /// <summary>Slot index within the container (0..15).</summary>
    public byte ContainerSlotIndex;

    /// <summary>Simulation micro-tick when this item was created or forged.</summary>
    public ulong CreationMicroTick;

    /// <summary>The rune set into this item by a rune stone (<see cref="RuneEnchanting"/>); None for a plain item.</summary>
    public RuneEnchantment Enchantment;

    public SimItemInstanceRecord(
        ulong instanceId,
        SimItemArchetypeId archetype,
        MaterialId material,
        ulong ownerEntityId,
        ulong holderEntityId,
        ulong crafterEntityId,
        SimItemQuality quality,
        ItemSpatialLocationKind location,
        Vector3 worldPosition,
        float massKg,
        float sharpnessRatio,
        float contactAreaMm2,
        ulong creationMicroTick = 0)
    {
        InstanceId = instanceId;
        Archetype = archetype;
        Material = material;
        OwnerEntityId = ownerEntityId;
        HolderEntityId = holderEntityId;
        CrafterEntityId = crafterEntityId;
        Quality = quality;
        Location = location;
        WorldPosition = worldPosition;
        LinearVelocityMs = Vector3.Zero;
        MassKg = MathF.Max(0.001f, massKg);
        SharpnessRatio = Math.Clamp(sharpnessRatio, 0.001f, 50.0f);
        ContactAreaMm2 = MathF.Max(0.01f, contactAreaMm2);
        WearAccumulated = 0.0f;
        Contaminant = MaterialId.None;
        ContainerInstanceId = 0;
        ContainerSlotIndex = 0;
        CreationMicroTick = creationMicroTick;
        Enchantment = RuneEnchantment.None;
    }

    /// <summary>
    /// Constructs a continuous kinetic StrikerGeometry profile directly from this item's real-time physical condition.
    /// </summary>
    public StrikerGeometry ToStrikerGeometry(float swingVelocityMs = 12.0f)
    {
        return new StrikerGeometry(
            massKg: MassKg,
            velocityMs: swingVelocityMs,
            contactAreaMm2: ContactAreaMm2,
            sharpnessRatio: SharpnessRatio,
            strikerMaterial: Material
        );
    }

    public bool Equals(SimItemInstanceRecord other) =>
        InstanceId == other.InstanceId &&
        Archetype == other.Archetype &&
        Material == other.Material &&
        OwnerEntityId == other.OwnerEntityId &&
        HolderEntityId == other.HolderEntityId &&
        Enchantment == other.Enchantment;

    public override bool Equals(object? obj) => obj is SimItemInstanceRecord other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(InstanceId, Archetype, OwnerEntityId, HolderEntityId);

    public static bool operator ==(SimItemInstanceRecord left, SimItemInstanceRecord right) => left.Equals(right);
    public static bool operator !=(SimItemInstanceRecord left, SimItemInstanceRecord right) => !left.Equals(right);
}
