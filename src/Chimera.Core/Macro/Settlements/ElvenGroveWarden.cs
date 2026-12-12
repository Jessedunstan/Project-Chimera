using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structures;
using Chimera.Core.Micro.Races;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Settlements;

/// <summary>
/// Tree health ledger of an elven grove.
/// For every tree it holds the list of wood and leaf voxels that the world generator makes (built once by running
/// the real generator into a private scratch world, minus the cells that the settlement plan opens on purpose).
/// At tick time it checks a few of those voxels against the real <see cref="VoxelWorld"/> (no full scans):
/// a voxel that was seen alive and is gone now counts as missing and lowers the health of its tree.
/// It also regrows missing voxels on request (the Tend activity). Tick-time methods allocate nothing.
/// </summary>
public sealed class ElvenGroveWarden
{
    private const byte SeenFlag = 1;
    private const byte MissingFlag = 2;
    private const int RegrowScanBudget = 256;

    // Packed entry: relY + YBias in bits 16.., dx + XzBias in bits 8..15, dz + XzBias in bits 0..7.
    private const int YBias = 16;
    private const int XzBias = 64;

    private readonly ElvenCanopySettlement _settlement;
    private readonly int _treeCount;
    private readonly int[][] _entries;
    private readonly byte[][] _flags;
    private readonly int[] _woodCount;
    private readonly int[] _leafCount;
    private readonly int[] _woodMissing;
    private readonly int[] _leafMissing;
    private readonly int[] _woodCursor;
    private readonly int[] _leafCursor;
    private readonly int[] _regrowCursor;

    public int TreeCount => _treeCount;

    /// <summary>Count of voxels (wood and leaf, all trees) that were seen alive and are known to be gone.</summary>
    public int TotalKnownMissing { get; private set; }

    public ElvenGroveWarden(ElvenCanopySettlement settlement)
    {
        ArgumentNullException.ThrowIfNull(settlement);
        _settlement = settlement;
        _treeCount = settlement.TreeCount;
        _entries = new int[_treeCount][];
        _flags = new byte[_treeCount][];
        _woodCount = new int[_treeCount];
        _leafCount = new int[_treeCount];
        _woodMissing = new int[_treeCount];
        _leafMissing = new int[_treeCount];
        _woodCursor = new int[_treeCount];
        _leafCursor = new int[_treeCount];
        _regrowCursor = new int[_treeCount];

        // Cells that the settlement opens on purpose (chambers, doorways, climbing lane) are not damage.
        var opened = new HashSet<(int X, int Y, int Z)>();
        foreach (ref readonly ElvenVoxelOp op in settlement.VoxelOps)
        {
            if (op.IsCarve)
            {
                opened.Add((op.X, op.Y, op.Z));
            }
        }

        int reach = (int)GiantRedwoodLocator.CanopyBranchBaseSpan + GiantRedwoodLocator.ArmLeafClusterRadius;
        int crownTop = GiantRedwoodLocator.CrownLeafClusterRise + GiantRedwoodLocator.CrownLeafClusterRadius;
        var wood = new List<int>();
        var leaves = new List<int>();
        for (int t = 0; t < _treeCount; t++)
        {
            GiantRedwoodSite site = settlement.GetTree(t);

            // The real generator is the single source of the tree shape.
            var scratch = new VoxelWorld();
            ProceduralStructurePlacer.GenerateGiantRedwoodTree(scratch, site.OriginX, site.SurfaceY, site.OriginZ, site.Height);

            wood.Clear();
            leaves.Clear();
            for (int relY = 1 - YBias; relY < site.Height + crownTop + 1; relY++)
            {
                for (int dz = -reach; dz <= reach; dz++)
                {
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        int x = site.OriginX + dx;
                        int y = site.SurfaceY + relY;
                        int z = site.OriginZ + dz;
                        MaterialId material = scratch.GetVoxel(x, y, z).Material;
                        if (material != MaterialId.WoodRedwood && material != MaterialId.FloraLeaves)
                        {
                            continue;
                        }

                        if (opened.Contains((x, y, z)))
                        {
                            continue;
                        }

                        int packed = ((relY + YBias) << 16) | ((dx + XzBias) << 8) | (dz + XzBias);
                        (material == MaterialId.WoodRedwood ? wood : leaves).Add(packed);
                    }
                }
            }

            _woodCount[t] = wood.Count;
            _leafCount[t] = leaves.Count;
            _entries[t] = new int[wood.Count + leaves.Count];
            _flags[t] = new byte[wood.Count + leaves.Count];
            wood.CopyTo(_entries[t], 0);
            leaves.CopyTo(_entries[t], wood.Count);
        }
    }

    /// <summary>Count of trunk and branch voxels in the ledger of a tree.</summary>
    public int GetWoodVoxelCount(int tree) => _woodCount[tree];

    /// <summary>Count of leaf voxels in the ledger of a tree.</summary>
    public int GetLeafVoxelCount(int tree) => _leafCount[tree];

    /// <summary>[0..1] share of the tree's wood voxels that are not known to be missing.</summary>
    public float GetHealth01(int tree) =>
        _woodCount[tree] > 0 ? 1.0f - ((float)_woodMissing[tree] / _woodCount[tree]) : 1.0f;

    /// <summary>[0..1] share of the tree's leaf voxels that are not known to be missing.</summary>
    public float GetFoliage01(int tree) =>
        _leafCount[tree] > 0 ? 1.0f - ((float)_leafMissing[tree] / _leafCount[tree]) : 1.0f;

    /// <summary>Count of voxels of a tree that are known to be missing.</summary>
    public int GetKnownMissing(int tree) => _woodMissing[tree] + _leafMissing[tree];

    /// <summary>Lost health plus lost foliage of one tree, in tree units (0 = whole, 2 = all wood and all leaves gone).</summary>
    public float GetDeficit(int tree) => (1.0f - GetHealth01(tree)) + (1.0f - GetFoliage01(tree));

    /// <summary>Sum of <see cref="GetDeficit"/> over the grove.</summary>
    public float TotalDeficit
    {
        get
        {
            float sum = 0.0f;
            for (int t = 0; t < _treeCount; t++)
            {
                sum += GetDeficit(t);
            }
            return sum;
        }
    }

    /// <summary>
    /// Checks the next wood voxel (or leaf voxel) of a tree against the world and moves the sweep cursor.
    /// Returns the change of the tree's deficit: positive for a new loss, negative for a recovery, 0 otherwise.
    /// Voxels in chunks that are not resident, or whose terrain is not generated yet (<see cref="VoxelChunk.IsAwaitingTerrain"/>),
    /// are unknown and are skipped.
    /// </summary>
    public float ObserveNext(VoxelWorld world, int tree, bool leafPass)
    {
        int count = leafPass ? _leafCount[tree] : _woodCount[tree];
        if (count == 0)
        {
            return 0.0f;
        }

        int index;
        if (leafPass)
        {
            index = _woodCount[tree] + _leafCursor[tree];
            _leafCursor[tree] = (_leafCursor[tree] + 1) % count;
        }
        else
        {
            index = _woodCursor[tree];
            _woodCursor[tree] = (_woodCursor[tree] + 1) % count;
        }

        return ObserveEntry(world, tree, index);
    }

    /// <summary>
    /// Checks one world position at once (for example where the player just struck). Returns true when the
    /// position belongs to a tree of the grove. <paramref name="deficitDelta"/> is as for <see cref="ObserveNext"/>.
    /// </summary>
    public bool ObserveAt(VoxelWorld world, int x, int y, int z, out float deficitDelta)
    {
        deficitDelta = 0.0f;
        for (int t = 0; t < _treeCount; t++)
        {
            GiantRedwoodSite site = _settlement.GetTree(t);
            int dx = x - site.OriginX;
            int dz = z - site.OriginZ;
            int relY = y - site.SurfaceY;
            if (Math.Abs(dx) >= XzBias || Math.Abs(dz) >= XzBias || relY + YBias < 0)
            {
                continue;
            }

            int packed = ((relY + YBias) << 16) | ((dx + XzBias) << 8) | (dz + XzBias);
            int[] entries = _entries[t];
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i] == packed)
                {
                    deficitDelta = ObserveEntry(world, t, i);
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Checks every voxel of every loaded tree once. Not for tick use: call it at spawn to set the baseline.</summary>
    public void ObserveAll(VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        for (int t = 0; t < _treeCount; t++)
        {
            for (int i = 0; i < _entries[t].Length; i++)
            {
                ObserveEntry(world, t, i);
            }
        }
    }

    private float ObserveEntry(VoxelWorld world, int tree, int index)
    {
        Decode(tree, index, out int x, out int y, out int z);
        ChunkCoord coord = VoxelWorld.WorldToChunk(x, y, z, out int lx, out int ly, out int lz);
        if (!world.TryGetChunk(coord, out VoxelChunk? chunk) || chunk.IsAwaitingTerrain)
        {
            return 0.0f;
        }

        bool alive = ElvenArborealComfort.IsLivingMaterial(chunk.GetVoxel(lx, ly, lz).Material);
        ref byte flags = ref _flags[tree][index];
        bool isLeaf = index >= _woodCount[tree];
        float unit = 1.0f / (isLeaf ? _leafCount[tree] : _woodCount[tree]);

        if (alive)
        {
            flags |= SeenFlag;
            if ((flags & MissingFlag) != 0)
            {
                flags &= unchecked((byte)~MissingFlag);
                AdjustMissing(tree, isLeaf, -1);
                return -unit;
            }

            return 0.0f;
        }

        // Only a voxel that was seen alive can go missing. Cells that the generator never filled are ignored.
        if ((flags & SeenFlag) != 0 && (flags & MissingFlag) == 0)
        {
            flags |= MissingFlag;
            AdjustMissing(tree, isLeaf, 1);
            return unit;
        }

        return 0.0f;
    }

    /// <summary>
    /// Regrows one missing voxel of a tree into air (wood before leaves). Returns false when no missing voxel
    /// could be regrown in this call. Scans a bounded count of ledger entries for each call.
    /// </summary>
    public bool TryRegrowNext(VoxelWorld world, int tree, out ElvenVoxelChange change)
    {
        change = default;
        int total = _entries[tree].Length;
        if (total == 0 || GetKnownMissing(tree) == 0)
        {
            return false;
        }

        // Wood first: start each search at the wood section while wood is missing.
        if (_woodMissing[tree] > 0 && _regrowCursor[tree] >= _woodCount[tree])
        {
            _regrowCursor[tree] = 0;
        }

        byte[] flags = _flags[tree];
        for (int n = 0; n < RegrowScanBudget; n++)
        {
            int index = _regrowCursor[tree];
            _regrowCursor[tree] = (index + 1) % total;
            if ((flags[index] & MissingFlag) == 0)
            {
                continue;
            }

            Decode(tree, index, out int x, out int y, out int z);
            ChunkCoord coord = VoxelWorld.WorldToChunk(x, y, z, out int lx, out int ly, out int lz);
            if (!world.TryGetChunk(coord, out VoxelChunk? chunk) || chunk.IsAwaitingTerrain)
            {
                continue;
            }

            Voxel current = chunk.GetVoxel(lx, ly, lz);
            bool isLeaf = index >= _woodCount[tree];
            if (current.IsAir)
            {
                MaterialId material = isLeaf ? MaterialId.FloraLeaves : MaterialId.WoodRedwood;
                if (!world.PlaceVoxel(x, y, z, material))
                {
                    continue;
                }

                flags[index] &= unchecked((byte)~MissingFlag);
                AdjustMissing(tree, isLeaf, -1);
                change = new ElvenVoxelChange(x, y, z, (ushort)material);
                return true;
            }

            if (ElvenArborealComfort.IsLivingMaterial(current.Material))
            {
                // Something alive already fills the cell: the wound is closed.
                flags[index] &= unchecked((byte)~MissingFlag);
                AdjustMissing(tree, isLeaf, -1);
            }
        }

        return false;
    }

    private void AdjustMissing(int tree, bool isLeaf, int delta)
    {
        if (isLeaf)
        {
            _leafMissing[tree] += delta;
        }
        else
        {
            _woodMissing[tree] += delta;
        }

        TotalKnownMissing += delta;
    }

    private void Decode(int tree, int index, out int x, out int y, out int z)
    {
        int packed = _entries[tree][index];
        GiantRedwoodSite site = _settlement.GetTree(tree);
        x = site.OriginX + ((packed >> 8) & 0xFF) - XzBias;
        y = site.SurfaceY + (packed >> 16) - YBias;
        z = site.OriginZ + (packed & 0xFF) - XzBias;
    }
}
