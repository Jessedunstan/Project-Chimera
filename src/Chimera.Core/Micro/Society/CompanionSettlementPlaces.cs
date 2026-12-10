using System;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Micro.Society;

/// <summary>What a place in a finished building offers to a companion.</summary>
public enum CompanionPlaceKind : byte
{
    /// <summary>A roofed floor cell with standing headroom in a building that has no seats: one sleeper.</summary>
    Rest = 0,

    /// <summary>A wooden seat beside a stone table under a roof: one diner at a time.</summary>
    Dining = 1
}

/// <summary>One resting place or dining place in a finished building.</summary>
public struct CompanionPlace
{
    public CompanionPlaceKind Kind;

    /// <summary>World position in meters: the centre of the cell, at the top of the floor.</summary>
    public Vector3 Position;

    /// <summary>The building that holds the place (index of <see cref="CompanionSettlementPlaces.GetBuildingName"/>).</summary>
    public int BuildingId;

    /// <summary>The roster index of the companion that owns the place, or <see cref="CompanionSettlementPlaces.NoOwner"/>.</summary>
    public int Owner;
}

/// <summary>
/// The resting places and dining places of the finished buildings of the settlement.
/// The blueprint catalog marks no furniture, so the places come from the blueprint voxels (<see cref="DeriveFromLayout"/>):
/// a seat is a wooden voxel beside a stone table voxel, both inside the walls and under a roof;
/// a resting place is a roofed inside floor cell with two cells of headroom, in a building with no seats.
/// </summary>
public sealed class CompanionSettlementPlaces
{
    public const int NoOwner = -1;
    public const int MaxPlaces = 256;    // buffer capacity
    public const int MaxBuildings = 64;  // buffer capacity

    private readonly CompanionPlace[] _places = new CompanionPlace[MaxPlaces];
    private readonly string[] _buildingNames = new string[MaxBuildings];

    public int Count { get; private set; }
    public int BuildingCount { get; private set; }

    public ref readonly CompanionPlace Get(int index) => ref _places[index];

    public string GetBuildingName(int buildingId) => _buildingNames[buildingId];

    /// <summary>Adds a building with no places yet. Returns its id, or -1 when the buffer is full.</summary>
    public int AddBuilding(string displayName)
    {
        if (BuildingCount >= MaxBuildings) return -1;
        _buildingNames[BuildingCount] = displayName;
        return BuildingCount++;
    }

    /// <summary>Adds one place. Returns its index, or -1 when the buffer is full.</summary>
    public int AddPlace(CompanionPlaceKind kind, Vector3 position, int buildingId)
    {
        if (Count >= MaxPlaces) return -1;
        _places[Count] = new CompanionPlace { Kind = kind, Position = position, BuildingId = buildingId, Owner = NoOwner };
        return Count++;
    }

    /// <summary>Adds a finished construction site: one building and all the places that its blueprint offers.</summary>
    public int AddFinishedSite(BlueprintConstructionSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        int buildingId = AddBuilding(site.Layout.Blueprint.DisplayName);
        if (buildingId < 0) return 0;
        Span<CompanionPlace> found = stackalloc CompanionPlace[MaxPlaces];
        int n = DeriveFromLayout(site.Layout, site.OriginX, site.OriginY, site.OriginZ, found);
        int added = 0;
        for (int i = 0; i < n; i++)
        {
            if (AddPlace(found[i].Kind, found[i].Position, buildingId) >= 0) added++;
        }
        return added;
    }

    /// <summary>Sets the owner of a place.</summary>
    public void SetOwner(int placeIndex, int owner) => _places[placeIndex].Owner = owner;

    /// <summary>The first resting place with no owner, or -1.</summary>
    public int FindFreeRestPlace()
    {
        for (int i = 0; i < Count; i++)
        {
            if (_places[i].Kind == CompanionPlaceKind.Rest && _places[i].Owner == NoOwner) return i;
        }
        return -1;
    }

    /// <summary>The nearest dining place to a position, or -1 when the settlement has none.</summary>
    public int FindNearestDiningPlace(Vector3 from)
    {
        int best = -1;
        float bestSq = float.MaxValue;
        for (int i = 0; i < Count; i++)
        {
            if (_places[i].Kind != CompanionPlaceKind.Dining) continue;
            float d = Vector3.DistanceSquared(from, _places[i].Position);
            if (d < bestSq) { bestSq = d; best = i; }
        }
        return best;
    }

    /// <summary>The number of resting places of a building that have an owner.</summary>
    public int CountOwnedRestPlaces(int buildingId)
    {
        int n = 0;
        for (int i = 0; i < Count; i++)
        {
            if (_places[i].BuildingId == buildingId && _places[i].Kind == CompanionPlaceKind.Rest && _places[i].Owner != NoOwner) n++;
        }
        return n;
    }

    /// <summary>
    /// Finds the places that a blueprint layout offers. Writes them to <paramref name="output"/> (building id 0, no owner)
    /// and returns the count. Uses only the voxels of the layout; the world voxels are not read.
    /// </summary>
    public static int DeriveFromLayout(BlueprintLayout layout, int originX, int originY, int originZ, Span<CompanionPlace> output)
    {
        ArgumentNullException.ThrowIfNull(layout);
        int dx = layout.DimX, dy = layout.DimY, dz = layout.DimZ;
        // 0 = air, 1 = solid stone or metal, 2 = solid wood, 3 = fluid.
        var grid = new byte[dx * dy * dz];
        foreach (ref readonly var cell in layout.Cells)
        {
            if (cell.RelX < 0 || cell.RelX >= dx || cell.RelY < 0 || cell.RelY >= dy || cell.RelZ < 0 || cell.RelZ >= dz) continue;
            byte value = cell.Action switch
            {
                BlueprintBuildAction.PlaceSolid => MaterialRegistry.IsWood(cell.Material) ? (byte)2 : (byte)1,
                BlueprintBuildAction.PlaceFluid => 3,
                _ => 0
            };
            grid[(cell.RelY * dz + cell.RelZ) * dx + cell.RelX] = value;
        }

        byte At(int x, int y, int z) => x < 0 || x >= dx || y < 0 || y >= dy || z < 0 || z >= dz ? (byte)0 : grid[(y * dz + z) * dx + x];
        bool IsSolid(int x, int y, int z) { byte v = At(x, y, z); return v == 1 || v == 2; }
        bool IsInside(int x, int z) => x > 0 && x < dx - 1 && z > 0 && z < dz - 1;
        bool IsRoofed(int x, int fromY, int z)
        {
            for (int y = fromY; y < dy; y++) if (IsSolid(x, y, z)) return true;
            return false;
        }
        Vector3 World(int x, int y, int z) => new(originX + x + 0.5f, originY + y, originZ + z + 0.5f); // cell centre, floor top

        int n = 0;
        // Seats: a wooden voxel with air above, under a roof, beside a stone table voxel inside the walls.
        for (int y = 1; y < dy; y++)
        for (int z = 1; z < dz - 1; z++)
        for (int x = 1; x < dx - 1; x++)
        {
            if (At(x, y, z) != 2 || IsSolid(x, y + 1, z) || !IsRoofed(x, y + 2, z)) continue;
            bool table = (IsInside(x - 1, z) && At(x - 1, y, z) == 1) || (IsInside(x + 1, z) && At(x + 1, y, z) == 1)
                || (IsInside(x, z - 1) && At(x, y, z - 1) == 1) || (IsInside(x, z + 1) && At(x, y, z + 1) == 1);
            if (!table || n >= output.Length) continue;
            output[n++] = new CompanionPlace { Kind = CompanionPlaceKind.Dining, Position = World(x, y + 1, z), Owner = NoOwner };
        }
        if (n > 0) return n; // a dining hall is not a bedroom

        // Resting places: an inside floor cell with two cells of headroom under a roof.
        for (int y = 1; y < dy - 2; y++)
        for (int z = 1; z < dz - 1; z++)
        for (int x = 1; x < dx - 1; x++)
        {
            if (At(x, y, z) != 0 || At(x, y + 1, z) != 0 || !IsSolid(x, y - 1, z) || !IsRoofed(x, y + 2, z)) continue;
            if (n >= output.Length) return n;
            output[n++] = new CompanionPlace { Kind = CompanionPlaceKind.Rest, Position = World(x, y, z), Owner = NoOwner };
        }
        return n;
    }
}
