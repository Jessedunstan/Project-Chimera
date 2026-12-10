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

    public NaturalDenSettings(int searchRadius, int maxRoofHeight, int minEnclosedSides)
    {
        SearchRadius = Math.Max(1, searchRadius);
        MaxRoofHeight = Math.Max(3, maxRoofHeight);
        MinEnclosedSides = Math.Clamp(minEnclosedSides, 0, 4);
    }

    public static NaturalDenSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new NaturalDenSettings(
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyDenSearchRadius)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyDenMaxRoofHeight)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyDenMinEnclosedSides)));
    }
}

/// <summary>
/// Finds a natural den for a creature in the real voxels: the nearest air cell with a solid floor, a natural solid
/// roof within the roof height, rock on most sides, and room for the body (the stand rule of the pathfinder).
/// A cell is a den only when a voxel path goes to it from the creature. The search is deterministic.
/// After the constructor it does not allocate.
/// </summary>
public sealed class NaturalDenFinder
{
    private const int CandidateCapacity = 24; // buffer capacity: the nearest static candidates that get a path test

    private readonly Vector3[] _candidates = new Vector3[CandidateCapacity];
    private readonly int[] _candidateDistanceSq = new int[CandidateCapacity];

    /// <summary>
    /// Searches the den nearest to <paramref name="creaturePosition"/>. On success <paramref name="denPosition"/> is the
    /// feet position of the creature in the den (the centre of the air cell above the floor block).
    /// </summary>
    public bool TryFindDen(
        IVoxelVolume volume,
        VoxelPathfinder pathfinder,
        Vector3 creaturePosition,
        in NaturalDenSettings settings,
        out Vector3 denPosition)
        => TryFindDen(volume, pathfinder, creaturePosition, in settings, ReadOnlySpan<Vector3>.Empty, out denPosition);

    /// <summary>
    /// The same search, but a den cell that another creature has claimed (a den position in <paramref name="claimedDens"/>)
    /// is not free. Creatures that search one after the other in a fixed order then get different cells.
    /// </summary>
    public bool TryFindDen(
        IVoxelVolume volume,
        VoxelPathfinder pathfinder,
        Vector3 creaturePosition,
        in NaturalDenSettings settings,
        ReadOnlySpan<Vector3> claimedDens,
        out Vector3 denPosition)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(pathfinder);
        denPosition = default;

        Vector3 startFoot = ZeroAllocPathfinderSteering.ResolveFootBlock(volume, creaturePosition);
        int sx = (int)startFoot.X;
        int sy = (int)startFoot.Y;
        int sz = (int)startFoot.Z;
        int r = settings.SearchRadius;
        int count = 0;

        for (int y = sy - r; y <= sy + r; y++)
        {
            for (int z = sz - r; z <= sz + r; z++)
            {
                for (int x = sx - r; x <= sx + r; x++)
                {
                    int dx = x - sx, dy = y - sy, dz = z - sz;
                    int distSq = (dx * dx) + (dy * dy) + (dz * dz);
                    if (count == CandidateCapacity && distSq >= _candidateDistanceSq[count - 1]) continue;
                    if (IsClaimed(claimedDens, x, y, z)) continue;
                    if (!IsDenCell(volume, x, y, z, in settings)) continue;
                    count = InsertCandidate(new Vector3(x, y, z), distSq, count);
                }
            }
        }

        for (int i = 0; i < count; i++)
        {
            var result = pathfinder.FindPath(volume, startFoot, _candidates[i]);
            if (!result.Success) continue;
            Vector3 foot = _candidates[i];
            denPosition = new Vector3(foot.X + 0.5f, foot.Y + 1.0f, foot.Z + 0.5f);
            return true;
        }
        return false;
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
            roofed = !roof.IsArchitectural; // a den is in rock, not under a built roof
            break;
        }
        if (!roofed) return false;

        int body = y + 1;
        int sides = (volume.GetVoxel(x + 1, body, z).IsSolid ? 1 : 0)
                  + (volume.GetVoxel(x - 1, body, z).IsSolid ? 1 : 0)
                  + (volume.GetVoxel(x, body, z + 1).IsSolid ? 1 : 0)
                  + (volume.GetVoxel(x, body, z - 1).IsSolid ? 1 : 0);
        return sides >= settings.MinEnclosedSides;
    }

    /// <summary>Inserts a candidate in distance order (stable: equal distances keep the scan order). Returns the new count.</summary>
    private int InsertCandidate(Vector3 foot, int distSq, int count)
    {
        int index = count;
        while (index > 0 && _candidateDistanceSq[index - 1] > distSq) index--;
        if (index >= CandidateCapacity) return count;

        int last = Math.Min(count, CandidateCapacity - 1);
        for (int i = last; i > index; i--)
        {
            _candidates[i] = _candidates[i - 1];
            _candidateDistanceSq[i] = _candidateDistanceSq[i - 1];
        }
        _candidates[index] = foot;
        _candidateDistanceSq[index] = distSq;
        return Math.Min(count + 1, CandidateCapacity);
    }
}
