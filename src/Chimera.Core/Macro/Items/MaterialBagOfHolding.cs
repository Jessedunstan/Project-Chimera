using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Unmanaged summary entry for a single material stored in <see cref="MaterialBagOfHolding"/>.
/// </summary>
public readonly record struct MaterialBagEntry(MaterialId Material, long Count);

/// <summary>
/// Second, dedicated Bag of Holding for mined raw materials ONLY (unlimited capacity).
/// Enforces strict materials-only containment: tools, weapons, armor, buildings, fluids,
/// and crafted SimItemArchetypeId items are structurally excluded.
/// Zero steady-state heap allocations; O(1) array indexing by <see cref="MaterialId"/>.
/// </summary>
public sealed class MaterialBagOfHolding
{
    public const int MaxMaterialSlots = 512;

    private readonly long[] _counts = new long[MaxMaterialSlots];
    private long _totalMaterialUnits;
    private int _distinctMaterialCount;

    public long TotalMaterialUnits => _totalMaterialUnits;
    public int DistinctMaterialCount => _distinctMaterialCount;
    public bool IsEmpty => _totalMaterialUnits == 0;

    /// <summary>
    /// Returns true if <paramref name="material"/> is a valid solid/mined material
    /// accepted by the materials-only Bag of Holding (rejects None and bulk fluids).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool CanAcceptMaterial(MaterialId material)
    {
        int idx = (int)material;
        if (idx <= 0 || idx >= MaxMaterialSlots) return false;
        return material != MaterialId.LiquidWater && material != MaterialId.LiquidMagma;
    }

    /// <summary>
    /// Deposits <paramref name="count"/> units of a mined material into the unlimited bag.
    /// Returns false if the material is invalid/fluid or count &lt;= 0.
    /// </summary>
    public bool TryDepositMaterial(MaterialId material, long count = 1)
    {
        if (count <= 0 || !CanAcceptMaterial(material)) return false;

        int idx = (int)material;
        if (_counts[idx] == 0)
            _distinctMaterialCount++;

        _counts[idx] += count;
        _totalMaterialUnits += count;
        return true;
    }

    /// <summary>
    /// Withdraws <paramref name="count"/> units of a stored material from the bag.
    /// </summary>
    public bool TryWithdrawMaterial(MaterialId material, long count = 1)
    {
        if (count <= 0 || !CanAcceptMaterial(material)) return false;

        int idx = (int)material;
        if (_counts[idx] < count) return false;

        _counts[idx] -= count;
        _totalMaterialUnits -= count;
        if (_counts[idx] == 0 && _distinctMaterialCount > 0)
            _distinctMaterialCount--;

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long GetCount(MaterialId material)
    {
        int idx = (int)material;
        if ((uint)idx >= MaxMaterialSlots) return 0;
        return _counts[idx];
    }

    /// <summary>
    /// Copies non-zero material entries into <paramref name="destination"/> sorted descending by count,
    /// using an in-place insertion sort with zero heap allocations.
    /// </summary>
    public int CopyTopEntries(Span<MaterialBagEntry> destination)
    {
        if (destination.IsEmpty || _distinctMaterialCount == 0) return 0;

        int written = 0;
        for (int i = 1; i < MaxMaterialSlots; i++)
        {
            long c = _counts[i];
            if (c <= 0) continue;

            var entry = new MaterialBagEntry((MaterialId)i, c);
            if (written < destination.Length)
            {
                destination[written++] = entry;
            }
            else if (c <= destination[written - 1].Count)
            {
                continue;
            }
            else
            {
                destination[written - 1] = entry;
            }

            // Insertion-sort descending by Count
            for (int j = written - 1; j > 0 && destination[j].Count > destination[j - 1].Count; j--)
            {
                (destination[j], destination[j - 1]) = (destination[j - 1], destination[j]);
            }
        }

        return written;
    }

    public void Clear()
    {
        Array.Clear(_counts, 0, _counts.Length);
        _totalMaterialUnits = 0;
        _distinctMaterialCount = 0;
    }
}
