using Chimera.Core.Macro.Items;
using Chimera.Presentation.Godot.UI;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The Hero backpack and the shelter crate belong to the simulation worker: it writes them (mined drops, harvests,
/// workshop artifacts, storyteller gifts) and it applies the commands of <c>_heroInventoryCommands</c>.
/// Main-thread code never writes them: it sends a command and acts on the result in
/// <see cref="ApplyHeroInventoryResults"/>. Main-thread code reads the published copies
/// <c>_heroBackpackView</c> and <c>_shelterCrateView</c>, which this file refreshes once each frame.
/// </summary>
public partial class MainWorld
{
    // The caller of a command: it says what the main thread does with the result.
    private const int InventoryTagAlembicRetortCrop = 1;
    private const int InventoryTagAlembicDrink = 2;
    private const int InventoryTagCaveWheat = 3;
    private const int InventoryTagBrewDraw = 4;
    private const int InventoryTagMalachorShard = 5;
    private const int InventoryTagMalachorLastShard = 6;
    private const int InventoryTagCropReturned = 7;
    private const int InventoryTagCrateToBackpack = ContainerStorageMenu.TagCrateToBackpack;
    private const int InventoryTagBackpackToCrate = ContainerStorageMenu.TagBackpackToCrate;

    private readonly HeroInventoryCommandQueue _heroInventoryCommands = new();
    private PublishedContainerCopy? _heroBackpackPublished;
    private PublishedContainerCopy? _shelterCratePublished;
    private SimItemContainer? _heroBackpackView; // main thread only
    private SimItemContainer? _shelterCrateView; // main thread only

    /// <summary>Startup, before the worker starts: makes the published copies and the main-thread views.</summary>
    private void InitializeHeroInventoryPublishing()
    {
        if (_heroBackpack == null || _shelterStorageCrate == null) return;
        _heroBackpackPublished = new PublishedContainerCopy(_heroBackpack);
        _shelterCratePublished = new PublishedContainerCopy(_shelterStorageCrate);
        _heroBackpackView = _heroBackpackPublished.CreateView();
        _shelterCrateView = _shelterCratePublished.CreateView();
    }

    /// <summary>
    /// Simulation worker, once each tick after every other backpack write of the tick: applies the commands,
    /// then publishes the backpack and the crate.
    /// </summary>
    private void ServiceHeroInventoryOnWorker()
    {
        if (_heroBackpack == null) return;
        _heroInventoryCommands.Service(_heroBackpack);
        _heroBackpackPublished?.Publish(_heroBackpack);
        if (_shelterStorageCrate != null) _shelterCratePublished?.Publish(_shelterStorageCrate);
    }

    /// <summary>Main thread, once each frame: refreshes the views, then acts on each command result.</summary>
    private void ApplyHeroInventoryResults()
    {
        if (_heroBackpackView != null) _heroBackpackPublished?.CopyTo(_heroBackpackView);
        if (_shelterCrateView != null) _shelterCratePublished?.CopyTo(_shelterCrateView);

        while (_heroInventoryCommands.TryDequeueResult(out HeroInventoryResult result))
        {
            switch (result.Tag)
            {
                case InventoryTagAlembicRetortCrop:
                    ContinueAlembicRetortLoad(in result);
                    break;
                case InventoryTagCaveWheat:
                    _lastMiningFeedback = result.Done
                        ? $"[HARVEST] Harvested Cave Wheat sheaf ({result.Item.MassKg:0.00}kg, {result.Item.Quality})! Backpack: {_heroBackpackView?.ItemCount ?? 0}/{_heroBackpackView?.Capacity ?? 0} slots."
                        : $"[HARVEST] Harvested Cave Wheat sheaf ({result.Item.MassKg:0.00}kg)! Backpack full: dropped on the ground.";
                    break;
                case InventoryTagMalachorLastShard:
                    _commandChat?.AddLogMessage($"[color=#e0f7fa]💎 Malachor V:[/color] Carried Malachor V mass = [b]{ComputeCarriedMalachorMassKg():F1} kg[/b] (magnetic buoyancy active in AabbVoxelCollider).");
                    break;
                case InventoryTagCrateToBackpack:
                case InventoryTagBackpackToCrate:
                    _containerStorageMenu?.ShowTransferResult(in result, toBackpack: result.Tag == InventoryTagCrateToBackpack);
                    break;
            }

            // Every refused insert says so: before this seam such an item vanished without a message.
            if (!result.Done && result.Kind == HeroInventoryCommandKind.Insert && result.Tag != InventoryTagCaveWheat)
            {
                _commandChat?.AddLogMessage($"[color=#ffab40]🎒 Backpack full:[/color] {result.Item.Archetype} did not fit and is lost.");
            }
        }
    }
}
