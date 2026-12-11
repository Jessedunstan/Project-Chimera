using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Economy;

/// <summary>
/// The voxel stores of the market plots: one <see cref="MerchantStorePlan"/> for each plot slot of the economy.
/// <see cref="Sync"/> follows the economy: a new plot gets a store, a merchant that buys more land or a storey gets a taller store on
/// each of its plots, a freed plot loses its store. Chunk generation applies the stores to each chunk it makes (the same path as
/// the historical ruins), so a store stands whenever its chunks load. A store that appears or grows while its chunks are
/// loaded is built over ticks by <see cref="StepConstruction"/>. Owner: the simulation worker. No heap allocation after construction.
/// </summary>
public sealed class MerchantStoreRegistry
{
    private static readonly ConditionalWeakTable<VoxelWorld, MerchantStoreRegistry> Registries = new();

    private readonly MerchantStoreSettings _s;
    private readonly MerchantStorePlan[] _plans;
    private readonly bool[] _active;
    private readonly int[] _merchant;
    private readonly int[] _market;
    private readonly int[] _cursor; // next cell to build; Count when the store is complete in the world

    public MerchantStoreRegistry(int plotCapacity, in MerchantStoreSettings settings)
    {
        _s = settings;
        int n = Math.Max(1, plotCapacity);
        _plans = new MerchantStorePlan[n];
        for (int i = 0; i < n; i++) _plans[i] = new MerchantStorePlan(settings);
        _active = new bool[n];
        _merchant = new int[n];
        _market = new int[n];
        _cursor = new int[n];
    }

    public int Capacity => _plans.Length;
    public bool IsActive(int index) => _active[index];
    public MerchantStorePlan Plan(int index) => _plans[index];
    public int MerchantOf(int index) => _merchant[index];
    public int MarketOf(int index) => _market[index];
    public bool IsUnderConstruction(int index) => _active[index] && _cursor[index] < _plans[index].Count;
    public int Count { get; private set; }
    /// <summary>Stores that appeared and stores that grew, since the start.</summary>
    public int StoresOpened { get; private set; }
    public int StoresGrown { get; private set; }
    public int VoxelsBuilt { get; private set; }
    /// <summary>Stores that are being built now.</summary>
    public int UnderConstruction { get; private set; }

    /// <summary>
    /// Brings the stores in line with the plots of <paramref name="economy"/>. With <paramref name="buildInWorld"/> a new or
    /// changed store is built over ticks (<see cref="StepConstruction"/>); without it the store is complete at once (start-up:
    /// chunk generation puts it in the world). Returns the number of stores that appeared, grew or went away.
    /// </summary>
    public int Sync(MarketEconomy economy, ulong seed, Func<int, int, int> elevation, bool buildInWorld)
    {
        ArgumentNullException.ThrowIfNull(economy);
        var plots = economy.Plots;
        int changed = 0, count = 0;
        int n = Math.Min(_plans.Length, plots.Capacity);
        for (int i = 0; i < n; i++)
        {
            if (!plots.IsUsed(i))
            {
                if (_active[i]) { _active[i] = false; changed++; }
                continue;
            }
            ref readonly var plot = ref plots.Get(i);
            var merchant = economy.Merchants[plot.Merchant];
            var traits = MerchantStoreTraits.Of(merchant, economy.Settings.PlotPrice, _s);
            var plan = _plans[i];
            int floors = Math.Clamp(traits.Level, 1, Math.Max(1, _s.MaxFloors));
            if (_active[i] && _merchant[i] == plot.Merchant && plan.PlotX == plot.X && plan.PlotZ == plot.Z && plan.Floors == floors)
            {
                count++;
                continue;
            }
            bool grows = _active[i] && _merchant[i] == plot.Merchant && plan.PlotX == plot.X && plan.PlotZ == plot.Z;
            var market = economy.Markets[plot.Market];
            if (!plan.Build(seed, plot.X, plot.Z, market.X, market.Z, traits, elevation))
            {
                _active[i] = false;
                continue;
            }
            _active[i] = true;
            _merchant[i] = plot.Merchant;
            _market[i] = plot.Market;
            _cursor[i] = buildInWorld ? 0 : plan.Count;
            if (grows) StoresGrown++; else StoresOpened++;
            changed++;
            count++;
        }
        Count = count;
        CountUnderConstruction();
        return changed;
    }

    /// <summary>
    /// Builds the stores that appeared or grew: up to <paramref name="voxelBudget"/> changed voxels in all, in build order
    /// (bottom layer first). A cell whose chunk is not loaded is left to chunk generation. Returns the voxels changed.
    /// </summary>
    public int StepConstruction(VoxelWorld world, int voxelBudget)
    {
        ArgumentNullException.ThrowIfNull(world);
        int written = 0;
        for (int i = 0; i < _plans.Length && written < voxelBudget; i++)
        {
            if (!IsUnderConstruction(i)) continue;
            var cells = _plans[i].Cells;
            int c = _cursor[i];
            while (c < cells.Length && written < voxelBudget)
            {
                ref readonly var cell = ref cells[c++];
                if (!world.TryGetChunk(VoxelWorld.WorldToChunk(cell.X, cell.Y, cell.Z, out _, out _, out _), out _)) continue;
                if (BlueprintConstructionSite.ApplyStep(world, in cell)) written++;
            }
            _cursor[i] = c;
        }
        VoxelsBuilt += written;
        CountUnderConstruction();
        return written;
    }

    private void CountUnderConstruction()
    {
        int n = 0;
        for (int i = 0; i < _plans.Length; i++) if (IsUnderConstruction(i)) n++;
        UnderConstruction = n;
    }

    /// <summary>The store whose plot holds the column, or -1.</summary>
    public int StoreAt(int x, int z)
    {
        for (int i = 0; i < _plans.Length; i++) if (_active[i] && _plans[i].ContainsColumn(x, z)) return i;
        return -1;
    }

    /// <summary>True when the column is within <paramref name="margin"/> metres of a store plot.</summary>
    public bool IsNearStore(int x, int z, int margin)
    {
        for (int i = 0; i < _plans.Length; i++)
        {
            if (!_active[i]) continue;
            var p = _plans[i];
            if (x >= p.PlotX - margin && x < p.PlotX + p.PlotSize + margin && z >= p.PlotZ - margin && z < p.PlotZ + p.PlotSize + margin) return true;
        }
        return false;
    }

    /// <summary>Counts the plan cells of a store that the world holds now (solid cells of the right material, air cells empty).</summary>
    public (int Solids, int Airs) CountInWorld(VoxelWorld world, int index)
    {
        ArgumentNullException.ThrowIfNull(world);
        int solids = 0, airs = 0;
        foreach (ref readonly var cell in _plans[index].Cells)
        {
            var v = world.GetVoxel(cell.X, cell.Y, cell.Z);
            if (cell.Action == BlueprintBuildAction.ClearToAir) { if (v.IsAir) airs++; }
            else if (!v.IsAir && v.Material == cell.Material) solids++;
        }
        return (solids, airs);
    }

    /// <summary>Makes chunk generation of <paramref name="world"/> apply these stores.</summary>
    public void AttachTo(VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        Registries.AddOrUpdate(world, this);
    }

    /// <summary>Called by chunk generation after the terrain, the structures and the ruins of a chunk. Zero allocation.</summary>
    public static void ApplyToChunk(VoxelWorld world, ChunkCoord coord)
    {
        if (Registries.TryGetValue(world, out var registry)) registry.Apply(world, coord);
    }

    /// <summary>Applies the stores to every chunk that exists now (the first region is generated before the registry exists).</summary>
    public void ApplyToExistingChunks(VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        for (int i = 0; i < _plans.Length; i++)
        {
            if (!_active[i]) continue;
            foreach (ref readonly var cell in _plans[i].Cells)
            {
                if (world.TryGetChunk(VoxelWorld.WorldToChunk(cell.X, cell.Y, cell.Z, out _, out _, out _), out _)) BlueprintConstructionSite.ApplyStep(world, in cell);
            }
        }
    }

    private void Apply(VoxelWorld world, ChunkCoord coord)
    {
        int x0 = coord.X * VoxelChunk.SizeX, y0 = coord.Y * VoxelChunk.SizeY, z0 = coord.Z * VoxelChunk.SizeZ;
        for (int i = 0; i < _plans.Length; i++)
        {
            if (!_active[i]) continue;
            var p = _plans[i];
            if (p.PlotX + p.PlotSize <= x0 || p.PlotX >= x0 + VoxelChunk.SizeX || p.PlotZ + p.PlotSize <= z0 || p.PlotZ >= z0 + VoxelChunk.SizeZ
                || p.MaxY < y0 || p.MinY >= y0 + VoxelChunk.SizeY)
            {
                continue;
            }
            foreach (ref readonly var cell in p.Cells)
            {
                if ((uint)(cell.X - x0) >= VoxelChunk.SizeX || (uint)(cell.Y - y0) >= VoxelChunk.SizeY || (uint)(cell.Z - z0) >= VoxelChunk.SizeZ) continue;
                BlueprintConstructionSite.ApplyStep(world, in cell);
            }
        }
    }
}
