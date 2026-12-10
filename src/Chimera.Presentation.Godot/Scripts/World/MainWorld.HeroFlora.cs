using System.Collections.Concurrent;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Hero crop harvest and crop planting. The simulation worker owns <c>_cavernFloraEngine</c> (it steps it each tick).
/// The Hero strike and the planting click run on the main thread: they send a request to the worker.
/// The worker changes the crop and the voxel and puts the harvested item into the backpack (the worker also writes
/// the backpack for mined drops), then sends only the feedback back. The main thread shows it.
/// </summary>
public partial class MainWorld
{
    private readonly record struct HeroFloraRequest(bool IsHarvest, int X, int Y, int Z);

    private enum HeroFloraOutcome : byte { Sowed, Harvested, NotMature, BackpackFull, Nothing }

    // Main thread -> simulation worker: Hero harvest and planting requests.
    private readonly ConcurrentQueue<HeroFloraRequest> _pendingHeroFloraRequests = new();

    // Simulation worker -> main thread: the feedback of each served request.
    private readonly ConcurrentQueue<(HeroFloraRequest Request, HeroFloraOutcome Outcome, string Backpack)> _heroFloraResults = new();

    private const float HarvestedPlumpHelmetMassKg = 0.45f; // mass of one harvested Plump Helmet item

    /// <summary>
    /// Simulation worker: serves the Hero harvest and planting requests. A harvest first checks the backpack room
    /// (slot and mass): with no room the crop stays on the plant. Then the engine removes the crop and the worker
    /// puts the item into the backpack in the same step, so no other backpack write comes between them.
    /// </summary>
    private void ServiceHeroFloraRequestsOnWorker()
    {
        while (_pendingHeroFloraRequests.TryDequeue(out var request))
        {
            HeroFloraOutcome outcome;
            string backpack = string.Empty;
            if (request.IsHarvest)
            {
                if (_heroBackpack == null || _heroBackpack.IsFull ||
                    _heroBackpack.TotalMassKg + HarvestedPlumpHelmetMassKg > _heroBackpack.MaxWeightCapacityKg)
                {
                    outcome = HeroFloraOutcome.BackpackFull; // the crop stays: mass is kept
                }
                else if (!_cavernFloraEngine.HarvestCrop(request.X, request.Y, request.Z, _voxelWorld, out _))
                {
                    outcome = HeroFloraOutcome.NotMature; // the engine changes nothing for an immature crop
                }
                else
                {
                    var cropItem = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.PlumpHelmetMushroom, quality: SimItemQuality.Standard);
                    cropItem.Location = ItemSpatialLocationKind.InWorldVoxelGround;
                    cropItem.WorldPosition = new System.Numerics.Vector3(request.X + 0.5f, request.Y + 0.1f, request.Z + 0.5f);
                    cropItem.MassKg = HarvestedPlumpHelmetMassKg;
                    _heroBackpack.TryInsertItem(ref cropItem, out _); // room was checked above, on this thread
                    backpack = $"{_heroBackpack.ItemCount}/{_heroBackpack.Capacity}";
                    outcome = HeroFloraOutcome.Harvested;
                    _needsRemesh = true;
                }
            }
            else
            {
                if (!_voxelWorld.GetVoxel(request.X, request.Y, request.Z).IsAir) continue; // the cell was filled after the click
                if (!_cavernFloraEngine.PlantCrop(request.X, request.Y, request.Z, _voxelWorld))
                {
                    // No silt bed: the spores grow as a plain crop voxel (same as before this change).
                    _voxelWorld.SetVoxel(request.X, request.Y, request.Z, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 293, bioluminescence: 70));
                }
                outcome = HeroFloraOutcome.Sowed;
                _needsRemesh = true;
            }

            _heroFloraResults.Enqueue((request, outcome, backpack));
        }
    }

    /// <summary>Main thread: shows the feedback of the served requests (HUD line, chat, sound).</summary>
    private void ApplyHeroFloraResults()
    {
        while (_heroFloraResults.TryDequeue(out var result))
        {
            var r = result.Request;
            switch (result.Outcome)
            {
                case HeroFloraOutcome.Sowed:
                    _lastMiningFeedback = $"[FARMING] Sowed Plump Helmet spores onto arable mud silt bed at ({r.X}, {r.Y}, {r.Z})!";
                    _commandChat?.AddLogMessage("[color=#ce93d8]🌱 Spores Sowed![/color] Planted subterranean crop in fertile mud silt.");
                    _placementAudioPlayer?.Play();
                    break;
                case HeroFloraOutcome.NotMature:
                    _lastMiningFeedback = $"[HARVEST] The Plump Helmet at ({r.X}, {r.Y}, {r.Z}) is not mature yet.";
                    break;
                case HeroFloraOutcome.BackpackFull:
                    _lastMiningFeedback = $"[HARVEST] Backpack full: the Plump Helmet at ({r.X}, {r.Y}, {r.Z}) stays. Make room first.";
                    _commandChat?.AddLogMessage("[color=#ba68c8]🍄 Backpack full.[/color] The Plump Helmet stays on the plant.");
                    break;
                case HeroFloraOutcome.Harvested:
                    _lastMiningFeedback = $"[HARVEST] Harvested Plump Helmet mushroom ({HarvestedPlumpHelmetMassKg:0.00}kg)! Backpack: {result.Backpack} slots.";
                    _commandChat?.AddLogMessage("[color=#ba68c8]🍄 Plump Helmet Harvested![/color] Gathered fresh cavern mushroom & fungal spores (0.45kg).");
                    _placementAudioPlayer?.Play();
                    break;
            }
        }
    }
}
