using System.Collections.Concurrent;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Hero crop harvest and crop planting. The simulation worker owns <c>_cavernFloraEngine</c> (it steps it each tick).
/// The Hero strike and the planting click run on the main thread: they send a request to the worker.
/// The worker changes the crop and the voxel, then sends the result back. The main thread gives the item and the feedback.
/// </summary>
public partial class MainWorld
{
    // IsReturn: a harvested crop that found no room goes back into the ground as a mature crop (mass is kept).
    private readonly record struct HeroFloraRequest(bool IsHarvest, int X, int Y, int Z, bool IsReturn = false);

    // Main thread -> simulation worker: Hero harvest and planting requests.
    private readonly ConcurrentQueue<HeroFloraRequest> _pendingHeroFloraRequests = new();

    // Simulation worker -> main thread: the requests that the worker served, with the result.
    private readonly ConcurrentQueue<(HeroFloraRequest Request, bool Success)> _heroFloraResults = new();

    private const float HarvestedPlumpHelmetMassKg = 0.45f; // mass of one harvested Plump Helmet item
    private int _heroHarvestSlotsReserved; // main thread only: backpack room held for harvest requests at the worker

    /// <summary>
    /// Main thread: true if the backpack can take one more harvested crop, with the room of the requests that are at
    /// the worker. The backpack belongs to the main thread, so the check is here, before the worker removes the crop.
    /// </summary>
    private bool TryReserveHeroHarvestSlot()
    {
        if (_heroBackpack == null) return false;
        int slotsNeeded = _heroBackpack.ItemCount + _heroHarvestSlotsReserved + 1;
        float massNeeded = _heroBackpack.TotalMassKg + ((_heroHarvestSlotsReserved + 1) * HarvestedPlumpHelmetMassKg);
        if (slotsNeeded > _heroBackpack.Capacity || massNeeded > _heroBackpack.MaxWeightCapacityKg) return false;
        _heroHarvestSlotsReserved++;
        return true;
    }

    /// <summary>Simulation worker: serves the Hero harvest and planting requests.</summary>
    private void ServiceHeroFloraRequestsOnWorker()
    {
        while (_pendingHeroFloraRequests.TryDequeue(out var request))
        {
            bool success;
            if (request.IsReturn)
            {
                if (_voxelWorld.GetVoxel(request.X, request.Y, request.Z).IsAir &&
                    !_cavernFloraEngine.PlantCrop(request.X, request.Y, request.Z, _voxelWorld, initialProgress: 1.0f, isWild: true))
                {
                    _voxelWorld.SetVoxel(request.X, request.Y, request.Z, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 293, bioluminescence: 70));
                }
                _needsRemesh = true;
                continue; // the main thread already told the player
            }
            if (request.IsHarvest)
            {
                // The engine removes the crop voxel and its crop record. An immature crop stays.
                success = _cavernFloraEngine.HarvestCrop(request.X, request.Y, request.Z, _voxelWorld, out _);
            }
            else
            {
                if (!_voxelWorld.GetVoxel(request.X, request.Y, request.Z).IsAir) continue; // the cell was filled after the click
                success = _cavernFloraEngine.PlantCrop(request.X, request.Y, request.Z, _voxelWorld);
                if (!success)
                {
                    // No silt bed: the spores grow as a plain crop voxel (same as before this change).
                    _voxelWorld.SetVoxel(request.X, request.Y, request.Z, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 293, bioluminescence: 70));
                    success = true;
                }
            }

            if (success) _needsRemesh = true;
            _heroFloraResults.Enqueue((request, success));
        }
    }

    /// <summary>Main thread: gives the harvested item to the Hero and shows the feedback.</summary>
    private void ApplyHeroFloraResults()
    {
        while (_heroFloraResults.TryDequeue(out var result))
        {
            var r = result.Request;
            if (r.IsHarvest) _heroHarvestSlotsReserved--; // the request is back from the worker
            if (!r.IsHarvest)
            {
                _lastMiningFeedback = $"[FARMING] Sowed Plump Helmet spores onto arable mud silt bed at ({r.X}, {r.Y}, {r.Z})!";
                _commandChat?.AddLogMessage("[color=#ce93d8]🌱 Spores Sowed![/color] Planted subterranean crop in fertile mud silt.");
                _placementAudioPlayer?.Play();
                continue;
            }

            if (!result.Success)
            {
                _lastMiningFeedback = $"[HARVEST] The Plump Helmet at ({r.X}, {r.Y}, {r.Z}) is not mature yet.";
                continue;
            }

            var cropItem = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.PlumpHelmetMushroom, quality: SimItemQuality.Standard);
            cropItem.Location = ItemSpatialLocationKind.InWorldVoxelGround;
            cropItem.WorldPosition = new System.Numerics.Vector3(r.X + 0.5f, r.Y + 0.1f, r.Z + 0.5f);
            cropItem.MassKg = HarvestedPlumpHelmetMassKg;
            if (_heroBackpack != null && _heroBackpack.TryInsertItem(ref cropItem, out _))
            {
                _lastMiningFeedback = $"[HARVEST] Harvested Plump Helmet mushroom (0.45kg, {cropItem.Quality})! Backpack: {_heroBackpack.ItemCount}/{_heroBackpack.Capacity} slots.";
            }
            else
            {
                // The backpack filled after the request: the crop goes back into the ground (nothing is lost).
                _pendingHeroFloraRequests.Enqueue(new HeroFloraRequest(IsHarvest: false, r.X, r.Y, r.Z, IsReturn: true));
                _lastMiningFeedback = $"[HARVEST] Backpack full: the Plump Helmet stays at ({r.X}, {r.Y}, {r.Z}).";
                continue;
            }
            _commandChat?.AddLogMessage("[color=#ba68c8]🍄 Plump Helmet Harvested![/color] Gathered fresh cavern mushroom & fungal spores (0.45kg).");
            _placementAudioPlayer?.Play();
        }
    }
}
