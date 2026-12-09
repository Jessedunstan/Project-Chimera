using System;
using System.Numerics;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Architecture;

/// <summary>One line of a material list: a material and a number of block units.</summary>
public readonly record struct BlueprintMaterialRequirement(MaterialId Material, int Units);

/// <summary>
/// The colony stock of construction materials. One unit is one block: the quantity that one blueprint voxel needs.
/// Builders withdraw units here, carry them to a <see cref="BlueprintConstructionSite"/> and place them.
/// The stock is a fixed array indexed by <see cref="MaterialId"/>: deposit, withdraw and count do not allocate.
/// </summary>
public sealed class ConstructionMaterialStockpile
{
    private static readonly int MaterialSlotCount = ResolveMaterialSlotCount();

    // Volume of one carried block item, from the item registry: granite block mass / granite density.
    private static readonly float BlockItemVolumeM3 =
        SimItemArchetypeRegistry.GetDefinition(SimItemArchetypeId.GraniteVoxelBlock).BaseMassKg /
        MaterialRegistry.GetProperties(MaterialId.RockGranite).SolidDensity;

    private readonly int[] _units = new int[MaterialSlotCount];

    /// <summary>Feet position where a builder stands to load (world space).</summary>
    public Vector3 Position { get; set; }

    /// <summary>When true, a withdrawal always succeeds and does not change the stock (Creative mode).</summary>
    public bool IsUnlimited { get; set; }

    /// <summary>Sum of all units in stock.</summary>
    public int TotalUnits { get; private set; }

    /// <summary>Units withdrawn since creation (telemetry).</summary>
    public int TotalUnitsWithdrawn { get; private set; }

    public int GetUnits(MaterialId material) => _units[(ushort)material];

    public void Deposit(MaterialId material, int units)
    {
        if (material == MaterialId.None || units <= 0) return;
        _units[(ushort)material] += units;
        TotalUnits += units;
    }

    /// <summary>Removes up to <paramref name="maxUnits"/> units. Returns the number of units removed.</summary>
    public int Withdraw(MaterialId material, int maxUnits)
    {
        if (material == MaterialId.None || maxUnits <= 0) return 0;
        if (IsUnlimited)
        {
            TotalUnitsWithdrawn += maxUnits;
            return maxUnits;
        }

        int available = _units[(ushort)material];
        int taken = Math.Min(available, maxUnits);
        _units[(ushort)material] = available - taken;
        TotalUnits -= taken;
        TotalUnitsWithdrawn += taken;
        return taken;
    }

    /// <summary>
    /// Adds the materials that <paramref name="copies"/> copies of a blueprint need (solid and fluid cells).
    /// Foundation plinths are not included: their number depends on the ground below the site.
    /// </summary>
    public void DepositBillOfMaterials(BlueprintLayout layout, int copies = 1)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var cells = layout.Cells;
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i].Action != BlueprintBuildAction.ClearToAir)
            {
                Deposit(cells[i].Material, copies);
            }
        }
    }

    /// <summary>Copies the stock lines with one unit or more into <paramref name="destination"/>. Returns the line count.</summary>
    public int CopyStock(Span<BlueprintMaterialRequirement> destination)
    {
        int count = 0;
        for (int i = 0; i < _units.Length && count < destination.Length; i++)
        {
            if (_units[i] > 0)
            {
                destination[count++] = new BlueprintMaterialRequirement((MaterialId)i, _units[i]);
            }
        }
        return count;
    }

    /// <summary>
    /// Mass of one block unit in kg: material density x the block item volume of the item registry
    /// (27 kg for granite). A material with no registry entry uses the granite block mass.
    /// </summary>
    public static float GetUnitMassKg(MaterialId material)
    {
        float density = MaterialRegistry.TryGetProperties(material, out var properties)
            ? properties.SolidDensity
            : MaterialRegistry.GetProperties(MaterialId.RockGranite).SolidDensity;
        return density * BlockItemVolumeM3;
    }

    private static int ResolveMaterialSlotCount()
    {
        int max = 0;
        foreach (MaterialId id in Enum.GetValues<MaterialId>())
        {
            max = Math.Max(max, (ushort)id);
        }
        return max + 1;
    }
}
