using System;
using System.Text;
using Godot;
using Chimera.Core.Macro.Economy;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The merchant stores in the game: each store plot of the market economy is a real voxel store (Core:
/// <see cref="MerchantStorePlan"/>, <see cref="MerchantStoreRegistry"/>). Start-up plans the stores of the plots that exist at
/// the end of the history; chunk generation puts them into each chunk that it makes (so a store stands whenever it comes
/// into view). Each second the worker follows the economy: a merchant that buys land gets a new store and a taller store on
/// each plot, and a merchant with no free land near home builds a storey; a store that appears or grows while its chunks are loaded is built voxel by voxel over ticks (slider
/// MerchantStoreBuildVoxelsPerSecond). The Hero trades inside a store with the store's market (<c>/market sell|buy</c>).
/// Chat: <c>/market stores</c>, <c>/market store &lt;n&gt;</c> (travel, a test command), <c>/market expand &lt;n&gt;</c> (test command:
/// the merchant grows its store now, by a plot or a storey).
/// The registry is worker-owned; the main thread reads it under <see cref="_economyLock"/>.
/// </summary>
public partial class MainWorld
{
    private MerchantStoreRegistry? _merchantStores;
    private MerchantStoreSettings _merchantStoreSettings = MerchantStoreSettings.Default;
    private float _storeBuildCarry;
    private bool _storeRemeshPending;
    private double _storeStepWorstMs;   // worker: the sync each second and the construction each tick (frame budget)
    private int _storeVoxelsBuiltView;  // main thread reads it (proof)

    /// <summary>Start-up, inside <see cref="InitializeEconomy"/>: plans the stores of the present day and attaches them to chunk generation.</summary>
    private void InitializeMerchantStores(MarketWorld world)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var stores = new MerchantStoreRegistry(EconomyPlotCapacity, _merchantStoreSettings);
        stores.Sync(world.Economy, _config.Seed, _stratigraphy.GetSurfaceElevation, buildInWorld: false);
        stores.AttachTo(_voxelWorld);
        stores.ApplyToExistingChunks(_voxelWorld);
        lock (_economyLock) _merchantStores = stores;
        var s = _merchantStoreSettings;
        GD.Print($"[Chimera.Stores] {stores.Count} merchant stores stand on the {world.Economy.Plots.Count} plots of the present day (planned in {watch.Elapsed.TotalMilliseconds:F1} ms). Sliders 1117-1123: plot {s.PlotSize} m, slope {s.PlotMaxRise} m, storey {s.StoreyHeight} m, up to {s.MaxFloors} floors, rich at {s.RichCoinPlots} plot prices, build {s.BuildVoxelsPerSecond} voxels/s, trees {s.TreeClearance} m away.");
        for (int i = 0; i < stores.Capacity; i++)
        {
            if (stores.IsActive(i)) GD.Print($"[Chimera.Stores] {DescribeStore(world.Economy, stores, i)}");
        }
    }

    /// <summary>Simulation worker, inside the economy lock after the economy step: new and grown stores.</summary>
    private void SyncMerchantStores()
    {
        if (_merchantStores == null || _marketWorld == null) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int grownBefore = _merchantStores.StoresGrown, openedBefore = _merchantStores.StoresOpened;
        int changed = _merchantStores.Sync(_marketWorld.Economy, _config.Seed, _stratigraphy.GetSurfaceElevation, buildInWorld: true);
        NoteStoreStepCost(start);
        if (changed == 0) return;
        var stores = _merchantStores;
        System.Numerics.Vector3 hero;
        lock (_heroInputLock) hero = _heroKinematicBody.Position;
        for (int i = 0; i < stores.Capacity; i++)
        {
            if (!stores.IsUnderConstruction(i)) continue;
            string line = DescribeStore(_marketWorld.Economy, stores, i);
            GD.Print($"[Chimera.Stores] Building: {line}");
            var p = stores.Plan(i);
            if (new Vector2(p.DoorX - hero.X, p.DoorZ - hero.Z).Length() <= _marketWorld.Economy.Settings.LandSampleRadius)
            {
                _commandChat?.AddLogMessage($"[color=#ffd54f]🏗 A merchant builds:[/color] {line}");
            }
        }
        GD.Print($"[Chimera.Stores] {changed} store change(s): {_merchantStores.StoresOpened - openedBefore} new, {_merchantStores.StoresGrown - grownBefore} grown; {_merchantStores.Count} stores.");
    }

    /// <summary>Simulation worker, each tick: the stores that appeared or grew are built at the slider rate.</summary>
    private void StepMerchantStoreConstruction(ulong microTick)
    {
        var stores = _merchantStores;
        if (stores == null) return;
        if (stores.UnderConstruction == 0)
        {
            _storeBuildCarry = 0f;
        }
        else
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            _storeBuildCarry += _merchantStoreSettings.BuildVoxelsPerSecond / 60f; // 60 Hz ticks
            int budget = (int)_storeBuildCarry;
            if (budget > 0)
            {
                _storeBuildCarry -= budget;
                int written;
                lock (_economyLock) written = stores.StepConstruction(_voxelWorld, budget);
                _storeVoxelsBuiltView = stores.VoxelsBuilt;
                if (written > 0) _storeRemeshPending = true;
            }
            NoteStoreStepCost(start);
        }
        if (_storeRemeshPending && (microTick % ConstructionRemeshIntervalTicks == 0 || stores.UnderConstruction == 0))
        {
            _storeRemeshPending = false;
            RequestRemesh(RemeshWriter.MerchantStores);
        }
    }

    private void NoteStoreStepCost(long start)
    {
        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (ms > _storeStepWorstMs) _storeStepWorstMs = ms;
    }

    /// <summary>Chunk loading (worker): no tree grows on or near a store plot.</summary>
    private bool IsNearMerchantStore(int x, int z) =>
        _merchantStores != null && _merchantStores.IsNearStore(x, z, _merchantStoreSettings.TreeClearance);

    /// <summary>The store whose plot holds the Hero, or -1. Main thread, under the economy lock.</summary>
    private int StoreUnderHeroLocked()
    {
        if (_merchantStores == null || _cameraController == null) return -1;
        var hero = _cameraController.HeroPosition;
        return _merchantStores.StoreAt((int)MathF.Floor(hero.X), (int)MathF.Floor(hero.Z));
    }

    private static string DescribeStore(MarketEconomy e, MerchantStoreRegistry stores, int i)
    {
        var p = stores.Plan(i);
        int k = stores.MerchantOf(i);
        var me = e.Merchants[k];
        string goods = p.Traits.HasSecondGood ? $"{p.Traits.Trade} + {p.Traits.SecondGood}" : p.Traits.Trade.ToString();
        string state = stores.IsUnderConstruction(i) ? ", being built" : "";
        return $"store {i}: merchant #{k} of {e.Markets[me.HomeMarket].Name}, {goods}, {(p.Traits.Rich ? "stone" : "timber")} ({p.Materials.Foundation}/{p.Materials.Wall}/{p.Materials.Floor}), {p.Floors} floor(s), {p.SolidCount} voxels{state}, door at ({p.DoorX}, {p.FloorY + 1}, {p.DoorZ}); merchant coin {me.Coin:F0}, {me.Plots} plot(s), {me.Storeys} added storey(s)";
    }

    /// <summary>/market stores | store &lt;n&gt; | expand &lt;n&gt;.</summary>
    private void HandleMerchantStoreCommand(string sub, string[] parts)
    {
        switch (sub)
        {
            case "stores":
            {
                var text = new StringBuilder();
                lock (_economyLock)
                {
                    if (_merchantStores == null || _marketWorld == null) text.Append(" none");
                    else
                    {
                        var hero = _cameraController?.HeroPosition ?? Vector3.Zero;
                        for (int i = 0; i < _merchantStores.Capacity; i++)
                        {
                            if (!_merchantStores.IsActive(i)) continue;
                            var p = _merchantStores.Plan(i);
                            text.Append($"\n  {DescribeStore(_marketWorld.Economy, _merchantStores, i)}, {new Vector2(p.DoorX - hero.X, p.DoorZ - hero.Z).Length():F0} m away");
                        }
                    }
                }
                _commandChat?.AddLogMessage($"[color=#ffd54f]🏪 Merchant stores:[/color]{(text.Length == 0 ? " none" : text.ToString())}\n  /market store <n> travels to the door (test); /market expand <n> makes its merchant grow its store now (test).");
                return;
            }
            case "store":
            {
                if (!TryStoreFront(parts, out Vector3 front, out float yaw, out string error))
                {
                    _commandChat?.AddLogMessage($"[color=#ffcc80]🏪 Stores:[/color] {error}");
                    return;
                }
                TeleportHero(front);
                _cameraController?.SetHeroOrientation(yaw, 0f);
                _commandChat?.AddLogMessage($"[color=#ffd54f]🏪 Stores:[/color] You stand before the door at ({front.X:F0}, {front.Y:F0}, {front.Z:F0}). Walk in and trade: /market sell|buy <good> [n].");
                return;
            }
            case "expand":
                _commandChat?.AddLogMessage($"[color=#ffd54f]🏪 Stores:[/color] {ExpandStore(parts)}");
                return;
        }
    }

    private bool TryStoreIndex(string[] parts, out int index, out string error)
    {
        error = "";
        index = parts.Length >= 3 && int.TryParse(parts[2], out int n) ? n : -1;
        if (_merchantStores == null || index < 0 || index >= _merchantStores.Capacity || !_merchantStores.IsActive(index))
        {
            error = "Name a store: /market stores lists them.";
            return false;
        }
        return true;
    }

    /// <summary>A standing point 3 m in front of the store's door, facing the door.</summary>
    private bool TryStoreFront(string[] parts, out Vector3 front, out float yaw, out string error)
    {
        front = Vector3.Zero;
        yaw = 0f;
        lock (_economyLock)
        {
            if (!TryStoreIndex(parts, out int i, out error)) return false;
            var p = _merchantStores!.Plan(i);
            int x = p.DoorX + (3 * p.DoorOutX), z = p.DoorZ + (3 * p.DoorOutZ);
            front = new Vector3(x + 0.5f, Mathf.Max(_stratigraphy.GetSurfaceElevation(x, z), p.FloorY) + 1.05f, z + 0.5f);
            yaw = Mathf.Atan2(p.DoorOutX, p.DoorOutZ); // the camera looks along -Z turned by yaw: face back toward the door
            return true;
        }
    }

    /// <summary>/market expand &lt;n&gt;: the merchant of store n grows its store now: a new plot, or a storey where no land is free (the price applies).</summary>
    private string ExpandStore(string[] parts)
    {
        lock (_economyLock)
        {
            if (!TryStoreIndex(parts, out int i, out string error)) return error;
            var e = _marketWorld!.Economy;
            int k = _merchantStores!.MerchantOf(i);
            int plots = e.Merchants[k].Plots;
            if (!e.TryGrowStore(k))
            {
                var me = e.Merchants[k];
                return $"Merchant #{k} cannot grow its store now: coin {me.Coin:F0} of {e.Settings.PlotPrice + e.Settings.MerchantStartCapital:F0} needed (the price and the working capital).";
            }
            var now = e.Merchants[k];
            string what = now.Plots > plots ? $"bought its plot number {now.Plots}" : $"built storey number {now.Plots + now.Storeys} of its store (no free land near {e.Markets[now.HomeMarket].Name})";
            string line = $"Merchant #{k} {what} for {e.Settings.PlotPrice:F0} coin. Its stores grow in the next second.";
            GD.Print($"[Chimera.Stores] Expansion: {line}");
            return line;
        }
    }
}
