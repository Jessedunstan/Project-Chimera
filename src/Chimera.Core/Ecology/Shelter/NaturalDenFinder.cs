using System;
using System.Numerics;
using Chimera.Core.MathEngine;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology.Shelter;

/// <summary>Natural den search parameters from the slider bank.</summary>
public readonly struct NaturalDenSettings
{
    /// <summary>The search distance (blocks) from the creature, horizontal and vertical.</summary>
    public int SearchRadius { get; }
    /// <summary>The highest roof (blocks above the floor) that still makes a den.</summary>
    public int MaxRoofHeight { get; }
    /// <summary>The lowest number of the 4 side cells at body height that must be solid rock.</summary>
    public int MinEnclosedSides { get; }
    /// <summary>The most standable cells that one search visits (the walking search stops after them).</summary>
    public int MaxCells { get; }
    /// <summary>The most ticks in one hazard that a search that could not start (creature in the air) is tried again.</summary>
    public int StartRetryTicks { get; }
    /// <summary>The most cells that one search visits in one simulation tick; a larger search continues on the next ticks.</summary>
    public int CellsPerTick { get; }

    public NaturalDenSettings(int searchRadius, int maxRoofHeight, int minEnclosedSides, int maxCells = 4096, int startRetryTicks = 300, int cellsPerTick = 256)
    {
        CellsPerTick = Math.Max(1, cellsPerTick);
        StartRetryTicks = Math.Max(0, startRetryTicks);
        SearchRadius = Math.Clamp(searchRadius, 1, NaturalDenFinder.MaxSearchRadius);
        MaxRoofHeight = Math.Max(3, maxRoofHeight);
        MinEnclosedSides = Math.Clamp(minEnclosedSides, 0, 4);
        MaxCells = Math.Max(1, maxCells);
    }

    public static NaturalDenSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new NaturalDenSettings(
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyDenSearchRadius)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyDenMaxRoofHeight)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyDenMinEnclosedSides)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyDenSearchMaxCells)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyDenStartRetryTicks)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyDenSearchCellsPerTick)));
    }
}

/// <summary>
/// Finds a natural den for a creature in the real voxels: the nearest air cell with a solid floor, a natural solid
/// roof within the roof height, rock on most sides, and room for the body (the stand rule of the pathfinder).
/// The search walks breadth-first over the standable cells from the creature, with the step rules of
/// <see cref="VoxelPathfinder"/>. So every cell that it visits is reachable, and the first den cell that it finds is
/// the nearest one by walking steps. The search is deterministic. After the first search it does not allocate.
/// </summary>
public sealed class NaturalDenFinder
{
    /// <summary>The largest search radius (blocks): the size of the visited-cell table.</summary>
    public const int MaxSearchRadius = 48;
    private const int Side = (2 * MaxSearchRadius) + 1;

    private readonly int[] _visitStamp = new int[Side * Side * Side]; // a cell is visited when its stamp is the search number
    private int _searchNumber;
    private int[] _queueX = Array.Empty<int>();
    private int[] _queueY = Array.Empty<int>();
    private int[] _queueZ = Array.Empty<int>();

    /// <summary>The number of standable cells that the last search visited.</summary>
    public int LastVisitedCells { get; private set; }

    /// <summary>
    /// False when the last search could not start: no standable cell under the creature (it was in the air, for
    /// example in a jump or a fall). Then the caller must search again on a later tick, not give up for the hazard.
    /// </summary>
    public bool LastSearchStarted { get; private set; }

    /// <summary>True while a search has started and has not ended (it continues with <see cref="ContinueSearch"/>).</summary>
    public bool IsSearching { get; private set; }

    private int _head, _tail, _sx, _sy, _sz;

    /// <summary>
    /// Searches the den nearest to <paramref name="creaturePosition"/> by walking steps, in one call. On success
    /// <paramref name="denPosition"/> is the feet position of the creature in the den (the centre of the air cell
    /// above the floor block).
    /// </summary>
    public bool TryFindDen(IVoxelVolume volume, Vector3 creaturePosition, in NaturalDenSettings settings, out Vector3 denPosition)
        => TryFindDen(volume, creaturePosition, in settings, ReadOnlySpan<Vector3>.Empty, out denPosition);

    /// <summary>
    /// The same search, but a den cell that another creature has claimed (a den position in <paramref name="claimedDens"/>)
    /// is not free. Creatures that search one after the other in a fixed order then get different cells.
    /// </summary>
    public bool TryFindDen(
        IVoxelVolume volume,
        Vector3 creaturePosition,
        in NaturalDenSettings settings,
        ReadOnlySpan<Vector3> claimedDens,
        out Vector3 denPosition)
    {
        denPosition = default;
        if (!BeginSearch(volume, creaturePosition, in settings)) return false;
        return ContinueSearch(volume, in settings, claimedDens, int.MaxValue, out denPosition) == NaturalDenSearchStatus.Found;
    }

    /// <summary>
    /// Starts a search from the creature's place. False when it cannot start (no standable cell under the creature);
    /// then <see cref="LastSearchStarted"/> is false. A search that was in progress ends.
    /// </summary>
    public bool BeginSearch(IVoxelVolume volume, Vector3 creaturePosition, in NaturalDenSettings settings)
    {
        ArgumentNullException.ThrowIfNull(volume);
        if (_queueX.Length < settings.MaxCells)
        {
            _queueX = new int[settings.MaxCells];
            _queueY = new int[settings.MaxCells];
            _queueZ = new int[settings.MaxCells];
        }
        if (++_searchNumber == int.MaxValue)
        {
            Array.Clear(_visitStamp);
            _searchNumber = 1;
        }

        Vector3 startFoot = ZeroAllocPathfinderSteering.ResolveFootBlock(volume, creaturePosition);
        _sx = (int)startFoot.X; _sy = (int)startFoot.Y; _sz = (int)startFoot.Z;
        _head = 0; _tail = 0;
        LastVisitedCells = 0;
        LastSearchStarted = VoxelPathfinder.IsValidStandPosition(volume, _sx, _sy, _sz); // ResolveFootBlock looks 24 cells down
        IsSearching = LastSearchStarted;
        if (!LastSearchStarted) return false;
        Visit(_sx, _sy, _sz, _sx, _sy, _sz);
        _queueX[_tail] = _sx; _queueY[_tail] = _sy; _queueZ[_tail] = _sz; _tail++;
        return true;
    }

    /// <summary>
    /// Continues the started search for at most <paramref name="cellBudget"/> cells. The claims are read at each call,
    /// so a den claimed while this search runs is not given.
    /// </summary>
    public NaturalDenSearchStatus ContinueSearch(
        IVoxelVolume volume,
        in NaturalDenSettings settings,
        ReadOnlySpan<Vector3> claimedDens,
        int cellBudget,
        out Vector3 denPosition)
    {
        ArgumentNullException.ThrowIfNull(volume);
        denPosition = default;
        if (!IsSearching) return NaturalDenSearchStatus.NotFound;
        int r = settings.SearchRadius;
        int limit = Math.Min(settings.MaxCells, _queueX.Length);
        for (int done = 0; _head < _tail; done++)
        {
            if (done >= cellBudget)
            {
                LastVisitedCells = _tail;
                return NaturalDenSearchStatus.InProgress;
            }
            int x = _queueX[_head], y = _queueY[_head], z = _queueZ[_head];
            _head++;
            if (!IsClaimed(claimedDens, x, y, z) && IsDenCell(volume, x, y, z, in settings))
            {
                LastVisitedCells = _tail;
                IsSearching = false;
                denPosition = new Vector3(x + 0.5f, y + 1.0f, z + 0.5f);
                return NaturalDenSearchStatus.Found;
            }

            for (int d = 0; d < 4; d++)
            {
                int dx = d == 0 ? 1 : d == 1 ? -1 : 0;
                int dz = d == 2 ? 1 : d == 3 ? -1 : 0;
                if (_tail >= limit) break;
                if (!VoxelPathfinder.TryGetTransition(volume, x, y, z, dx, dz, out int nx, out int ny, out int nz)) continue;
                if (Math.Abs(nx - _sx) > r || Math.Abs(ny - _sy) > r || Math.Abs(nz - _sz) > r) continue;
                if (!Visit(nx, ny, nz, _sx, _sy, _sz)) continue;
                _queueX[_tail] = nx; _queueY[_tail] = ny; _queueZ[_tail] = nz; _tail++;
            }
        }
        LastVisitedCells = _tail;
        IsSearching = false;
        return NaturalDenSearchStatus.NotFound;
    }

    /// <summary>Ends a search that is in progress (for example when the hazard ends).</summary>
    public void CancelSearch() => IsSearching = false;

    /// <summary>Marks the cell visited. False when it was visited already in this search.</summary>
    private bool Visit(int x, int y, int z, int sx, int sy, int sz)
    {
        int index = ((((x - sx) + MaxSearchRadius) * Side) + ((y - sy) + MaxSearchRadius)) * Side + ((z - sz) + MaxSearchRadius);
        if (_visitStamp[index] == _searchNumber) return false;
        _visitStamp[index] = _searchNumber;
        return true;
    }

    private static bool IsClaimed(ReadOnlySpan<Vector3> claimedDens, int x, int y, int z)
    {
        for (int i = 0; i < claimedDens.Length; i++)
        {
            Vector3 d = claimedDens[i]; // a den position is (x + 0.5, y + 1, z + 0.5) of its floor block
            if ((int)MathF.Floor(d.X) == x && (int)MathF.Round(d.Y) - 1 == y && (int)MathF.Floor(d.Z) == z) return true;
        }
        return false;
    }

    /// <summary>
    /// True when the floor block at (x, y, z) makes a den: the creature can stand on it, a natural roof is above it
    /// within the roof height, and at least the minimum number of side cells at body height are solid.
    /// </summary>
    public static bool IsDenCell(IVoxelVolume volume, int x, int y, int z, in NaturalDenSettings settings)
    {
        if (!VoxelPathfinder.IsValidStandPosition(volume, x, y, z)) return false;
        if (volume.GetVoxel(x, y, z).IsFluid) return false;
        // A den under water is no shelter: the body cell and the head cell must not hold fluid.
        if (volume.GetVoxel(x, y + 1, z).IsFluid || volume.GetVoxel(x, y + 2, z).IsFluid) return false;

        bool roofed = false;
        for (int k = 3; k <= settings.MaxRoofHeight + 1; k++) // y + 1 and y + 2 are the body cells (air)
        {
            var roof = volume.GetVoxel(x, y + k, z);
            if (!roof.IsSolid) continue;
            roofed = IsNaturalSolid(roof); // a den is in rock, not under a built roof
            break;
        }
        if (!roofed) return false;

        int body = y + 1;
        int sides = (IsNaturalSolid(volume.GetVoxel(x + 1, body, z)) ? 1 : 0)
                  + (IsNaturalSolid(volume.GetVoxel(x - 1, body, z)) ? 1 : 0)
                  + (IsNaturalSolid(volume.GetVoxel(x, body, z + 1)) ? 1 : 0)
                  + (IsNaturalSolid(volume.GetVoxel(x, body, z - 1)) ? 1 : 0);
        return sides >= settings.MinEnclosedSides;
    }

    /// <summary>
    /// A solid that nature made: not architectural (the shelter, blueprints, blocks that the Hero places) and not
    /// player-built (quench results). A built shelter is the shelter den fallback, not a natural den.
    /// </summary>
    private static bool IsNaturalSolid(Voxel voxel) => voxel.IsSolid && !voxel.IsArchitectural && !voxel.IsPlayerBuilt;

}

/// <summary>The result of one <see cref="NaturalDenFinder.ContinueSearch"/> call.</summary>
public enum NaturalDenSearchStatus
{
    /// <summary>The search found a free den.</summary>
    Found,
    /// <summary>The search ended without a den (or no search was in progress).</summary>
    NotFound,
    /// <summary>The cell budget of this call is used: continue on a later tick.</summary>
    InProgress,
}
