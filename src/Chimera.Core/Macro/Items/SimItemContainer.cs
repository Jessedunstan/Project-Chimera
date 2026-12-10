using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.History;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Authoritative unmanaged storage container for Project Chimera items.
/// Follows Law I (Zero Godot dependencies in Core; pure C#), Law IX (Embodied Grounding & Anti-Ghost Items),
/// and Law X (Mass Conservation).
/// 
/// Solves canonical RPG item containment flaws:
/// - Replaces abstract string item arrays with fully embodied unmanaged SimItemInstanceRecord slots.
/// - Supports in-world voxel anchoring (e.g. Colony Storage Crates, Strongboxes) and mobile carriers (Backpacks).
/// - Enforces volume slot capacities and physical weight limits (MaxWeightCapacityKg).
/// - Provides atomic, transactional bi-directional item transfer with 0 steady-state heap allocations.
/// </summary>
public sealed class SimItemContainer
{
    public const int DefaultCapacity = 18;
    public const int MaxCapacity = 36;
    public const float DefaultMaxWeightKg = 250.0f;

    public readonly ulong ContainerId;
    public FixedString64 Name;
    public int VoxelX;
    public int VoxelY;
    public int VoxelZ;
    public readonly int Capacity;
    public float MaxWeightCapacityKg;

    private readonly SimItemInstanceRecord[] _slots;
    private readonly bool[] _slotOccupied;
    private int _itemCount;
    private float _totalMassKg;

    public int ItemCount => _itemCount;
    public float TotalMassKg => _totalMassKg;
    public bool IsFull => _itemCount >= Capacity;
    public bool IsEmpty => _itemCount == 0;
    public bool IsInWorld => VoxelX != 0 || VoxelY != 0 || VoxelZ != 0;

    public SimItemContainer(
        ulong containerId,
        FixedString64 name,
        int capacity = DefaultCapacity,
        float maxWeightKg = DefaultMaxWeightKg,
        int voxelX = 0,
        int voxelY = 0,
        int voxelZ = 0)
    {
        if (capacity <= 0 || capacity > MaxCapacity)
            throw new ArgumentOutOfRangeException(nameof(capacity), $"Capacity must be between 1 and {MaxCapacity}");

        ContainerId = containerId;
        Name = name;
        Capacity = capacity;
        MaxWeightCapacityKg = MathF.Max(1.0f, maxWeightKg);
        VoxelX = voxelX;
        VoxelY = voxelY;
        VoxelZ = voxelZ;

        _slots = new SimItemInstanceRecord[capacity];
        _slotOccupied = new bool[capacity];
        _itemCount = 0;
        _totalMassKg = 0.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsSlotOccupied(int slotIndex)
    {
        if ((uint)slotIndex >= (uint)Capacity) return false;
        return _slotOccupied[slotIndex];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly SimItemInstanceRecord GetSlot(int slotIndex)
    {
        if ((uint)slotIndex >= (uint)Capacity)
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        return ref _slots[slotIndex];
    }

    /// <summary>
    /// Attempts to insert an item into the first available slot in the container.
    /// Updates item spatial grounding and container metadata with 0 heap allocations.
    /// </summary>
    public bool TryInsertItem(ref SimItemInstanceRecord item, out int assignedSlot)
    {
        assignedSlot = -1;
        if (IsFull) return false;
        if (_totalMassKg + item.MassKg > MaxWeightCapacityKg) return false;

        for (int i = 0; i < Capacity; i++)
        {
            if (!_slotOccupied[i])
            {
                if (TryInsertAt(i, ref item))
                {
                    assignedSlot = i;
                    return true;
                }
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Attempts to insert an item into an explicit slot index.
    /// </summary>
    public bool TryInsertAt(int slotIndex, ref SimItemInstanceRecord item)
    {
        if ((uint)slotIndex >= (uint)Capacity) return false;
        if (_slotOccupied[slotIndex]) return false;
        if (_totalMassKg + item.MassKg > MaxWeightCapacityKg) return false;

        item.ContainerInstanceId = ContainerId;
        item.ContainerSlotIndex = (byte)slotIndex;
        item.Location = IsInWorld ? ItemSpatialLocationKind.StoredInWorldContainer : ItemSpatialLocationKind.CarriedInContainer;
        item.LinearVelocityMs = System.Numerics.Vector3.Zero;

        _slots[slotIndex] = item;
        _slotOccupied[slotIndex] = true;
        _itemCount++;
        _totalMassKg += item.MassKg;
        return true;
    }

    /// <summary>Takes one item of the given kind (the first slot that holds one). False when the container holds none.</summary>
    public bool TryExtractFirstOf(SimItemArchetypeId archetype, out SimItemInstanceRecord extractedItem)
    {
        extractedItem = default;
        if (archetype == SimItemArchetypeId.None) return false;
        for (int i = 0; i < Capacity; i++)
        {
            if (_slotOccupied[i] && _slots[i].Archetype == archetype) return TryExtractItem(i, out extractedItem);
        }
        return false;
    }

    /// <summary>
    /// Extracts an item from an explicit slot index, resetting its container metadata.
    /// </summary>
    public bool TryExtractItem(int slotIndex, out SimItemInstanceRecord extractedItem)
    {
        extractedItem = default;
        if ((uint)slotIndex >= (uint)Capacity) return false;
        if (!_slotOccupied[slotIndex]) return false;

        extractedItem = _slots[slotIndex];
        _slots[slotIndex] = default;
        _slotOccupied[slotIndex] = false;
        _itemCount--;
        _totalMassKg = MathF.Max(0.0f, _totalMassKg - extractedItem.MassKg);

        extractedItem.ContainerInstanceId = 0;
        extractedItem.ContainerSlotIndex = 0;
        return true;
    }

    /// <summary>
    /// Transactionally transfers an item from this container into a target container.
    /// Operates atomically: if the target rejects the item, this container retains it.
    /// Allocates 0 bytes on the managed heap.
    /// </summary>
    public bool TryTransferItem(int sourceSlot, SimItemContainer targetContainer, int targetSlot = -1)
    {
        if (targetContainer == null) return false;
        if ((uint)sourceSlot >= (uint)Capacity) return false;
        if (!_slotOccupied[sourceSlot]) return false;

        // Peak at the item
        var candidate = _slots[sourceSlot];

        // Check target weight and capacity
        if (targetContainer.IsFull) return false;
        if (targetContainer.TotalMassKg + candidate.MassKg > targetContainer.MaxWeightCapacityKg) return false;

        // Perform atomic transfer
        if (!TryExtractItem(sourceSlot, out var extracted))
        {
            return false;
        }

        bool inserted = targetSlot >= 0
            ? targetContainer.TryInsertAt(targetSlot, ref extracted)
            : targetContainer.TryInsertItem(ref extracted, out _);

        if (!inserted)
        {
            // Roll back to source slot
            TryInsertAt(sourceSlot, ref extracted);
            return false;
        }

        return true;
    }

    /// <summary>True if <paramref name="other"/> holds the same items in the same slots (same capacity). Allocates 0 bytes.</summary>
    public bool ContentEquals(SimItemContainer other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other.Capacity != Capacity || other._itemCount != _itemCount || other._totalMassKg != _totalMassKg) return false;
        for (int i = 0; i < Capacity; i++)
        {
            if (_slotOccupied[i] != other._slotOccupied[i]) return false;
            if (_slotOccupied[i] && !_slots[i].Equals(other._slots[i])) return false;
        }
        return true;
    }

    /// <summary>
    /// Makes this container an exact copy of <paramref name="source"/> (slots, count, mass, name, weight limit).
    /// Both must have the same capacity. Allocates 0 bytes.
    /// </summary>
    public void CopyFrom(SimItemContainer source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Capacity != Capacity)
            throw new ArgumentException($"Capacity {source.Capacity} differs from {Capacity}: make the copy with the same capacity.", nameof(source));
        Array.Copy(source._slots, _slots, Capacity);
        Array.Copy(source._slotOccupied, _slotOccupied, Capacity);
        _itemCount = source._itemCount;
        _totalMassKg = source._totalMassKg;
        Name = source.Name;
        MaxWeightCapacityKg = source.MaxWeightCapacityKg;
    }

    /// <summary>
    /// Copies all active items into a destination buffer with 0 heap allocations.
    /// </summary>
    public void CopyActiveItemsTo(Span<SimItemInstanceRecord> destination, out int count)
    {
        count = 0;
        for (int i = 0; i < Capacity && count < destination.Length; i++)
        {
            if (_slotOccupied[i])
            {
                destination[count++] = _slots[i];
            }
        }
    }

    /// <summary>
    /// Clears all slots in the container.
    /// </summary>
    public void Clear()
    {
        Array.Clear(_slots, 0, Capacity);
        Array.Clear(_slotOccupied, 0, Capacity);
        _itemCount = 0;
        _totalMassKg = 0.0f;
    }
}
