using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for colonist hauling and harvesting: <c>--capture-haul-harvest-proof</c>.
/// The simulation worker puts a loose limestone block and a mature (wild) Plump Helmet near the colonist and gives
/// the colonist a HaulToStockpile and a HarvestCrop order (the same order queue as the Architect menu).
/// The capture takes a picture of the orders, of the colonist with a load, and of the colonist at the stockpile after
/// both deliveries. The log has one line for each pick-up and each delivery.
/// </summary>
public partial class MainWorld
{
    private const int HaulProofStableFrames = 240;       // frames with a constant chunk count before the set-up
    private const int HaulProofSettleFrames = 30;        // drawn frames before a shot
    private const ulong HaulProofTerrainWaitMs = 120_000; // the longest wait for stable terrain; then the capture continues (log line)
    private const ulong HaulProofJobWaitMs = 900_000;     // the longest wait for a pick-up or the two deliveries; then the capture fails
    private const int HaulProofSearchRadius = 6;          // cells around the colonist to search for free ground cells
    private const float HaulProofOrbitDistance = 14.0f;  // Commander orbit distance for the shots (UI bound)

    private bool _autoCaptureHaulHarvestProof;
    private int _haulProofStep = -1;
    private int _haulProofStableFrames;
    private int _haulProofLastLoadedChunks = -1;
    private int _haulProofNextDrawnFrame;
    private ulong _haulProofWaitStartMs; // Time.GetTicksMsec at the start of the current wait

    // Main thread -> worker: the set-up request. Worker -> main thread: the state that the capture shows.
    private volatile bool _haulProofSetupRequested;
    private volatile bool _haulProofSetupDone;
    private volatile bool _haulProofColonistCarries;
    private volatile int _haulProofUnitsHauled;
    private SVector3 _haulProofColonistPos; // written by the worker; a torn read only moves the camera a little
    private (int X, int Y, int Z) _haulProofBlockCell;
    private (int X, int Y, int Z) _haulProofCropCell;

    /// <summary>Simulation worker: does the set-up once, then publishes the colonist state for the capture.</summary>
    private void ServiceHaulHarvestProofOnWorker()
    {
        if (!_autoCaptureHaulHarvestProof) return;

        if (_haulProofSetupRequested && !_haulProofSetupDone)
        {
            var feet = _creatureAgents[4].Position;
            int fx = (int)MathF.Floor(feet.X);
            int fy = (int)MathF.Floor(feet.Y + 1e-3f);
            int fz = (int)MathF.Floor(feet.Z);
            if (!TryFindHaulProofCell(fx, fy, fz, 1, out _haulProofBlockCell) ||
                !TryFindHaulProofCell(fx, fy, fz, -1, out _haulProofCropCell))
            {
                GD.PrintErr($"[MainWorld] Haul proof: no free ground cells near the colonist at ({fx}, {fy}, {fz}).");
                _haulProofSetupRequested = false;
                return;
            }

            var (bx, by, bz) = _haulProofBlockCell;
            var (cx, cy, cz) = _haulProofCropCell;
            _voxelWorld.SetVoxel(bx, by, bz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockLimestone));
            bool planted = _cavernFloraEngine.PlantCrop(cx, cy, cz, _voxelWorld, initialProgress: 1.0f, isWild: true);
            _needsRemesh = true;

            foreach (var order in new[] { ArchitectDesignationOrder.CreateHaulToStockpile(bx, by, bz), ArchitectDesignationOrder.CreateHarvestCrop(cx, cy, cz) })
            {
                _pendingArchitectOrders.Enqueue(order); // the Architect menu path
                _colonyRegistry.AddDesignation(in order);
            }
            _designationOverlayDirty = true;
            GD.Print($"[MainWorld] Haul proof set-up: colonist at {feet}, loose limestone block at ({bx}, {by}, {bz}), mature crop at ({cx}, {cy}, {cz}) planted {planted}, stockpile at {_constructionStockpile.Position}.");
            _haulProofSetupDone = true;
        }

        _haulProofColonistPos = _creatureAgents[4].Position;
        _haulProofColonistCarries = _colonistJobDriver.CarriedMaterial != MaterialId.None;
        _haulProofUnitsHauled = _colonistJobDriver.TotalUnitsHauled;
    }

    /// <summary>Simulation worker: a free ground cell (air, air above, solid below, air on the 4 sides) on one side of the colonist.</summary>
    private bool TryFindHaulProofCell(int fx, int fy, int fz, int side, out (int X, int Y, int Z) cell)
    {
        // Square rings on one side of the colonist (side: +X or -X, so the two proof cells differ). On a slope the free
        // ground is up to one cell higher or lower for each cell of distance, so the height range grows with the ring.
        for (int r = 2; r <= HaulProofSearchRadius; r++)
        {
            for (int dx = 1; dx <= r; dx++)
            for (int dz = -r; dz <= r; dz++)
            {
                if (dx != r && Math.Abs(dz) != r) continue; // ring cells only
                int x = fx + side * dx;
                int z = fz + dz;
                for (int y = fy - r; y <= fy + r; y++)
                {
                    bool free = _voxelWorld.GetVoxel(x, y, z).IsAir && _voxelWorld.GetVoxel(x, y + 1, z).IsAir &&
                                _voxelWorld.GetVoxel(x, y - 1, z).IsSolid &&
                                _voxelWorld.GetVoxel(x + 1, y, z).IsAir && _voxelWorld.GetVoxel(x - 1, y, z).IsAir &&
                                _voxelWorld.GetVoxel(x, y, z + 1).IsAir && _voxelWorld.GetVoxel(x, y, z - 1).IsAir;
                    if (free)
                    {
                        cell = (x, y, z);
                        return true;
                    }
                }
            }
        }
        cell = default;
        return false;
    }

    private void ProcessMainWorldHaulHarvestProofCapture()
    {
        const int done = 6;
        if (_cameraController == null || _haulProofStep >= done) return;

        if (_haulProofStep < 0)
        {
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            _haulProofStep = 0;
            return;
        }

        if (_haulProofStep == 0)
        {
            if (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _haulProofLastLoadedChunks)
            {
                _haulProofLastLoadedChunks = _loadedChunkCount;
                _haulProofStableFrames = 0;
                if (_haulProofWaitStartMs == 0) _haulProofWaitStartMs = Time.GetTicksMsec();
                if (Time.GetTicksMsec() - _haulProofWaitStartMs < HaulProofTerrainWaitMs) return;
                // Director incidents and colonist work set the remesh flag again and again: continue with the loaded terrain.
                GD.Print($"[MainWorld] Haul proof: terrain not stable after {HaulProofTerrainWaitMs / 1000} s (pending chunks {_pendingChunkLoadCount}, remesh {_needsRemesh}, loaded chunks {_loadedChunkCount}); continuing.");
            }
            else if (++_haulProofStableFrames < HaulProofStableFrames) return;
            _haulProofSetupRequested = true;
            _haulProofWaitStartMs = Time.GetTicksMsec();
            _haulProofStep = 1;
            return;
        }

        if (_haulProofStep == 1)
        {
            if (!_haulProofSetupDone)
            {
                if (!_haulProofSetupRequested) FailHaulProof("the worker found no free ground cells near the colonist");
                else if (Time.GetTicksMsec() - _haulProofWaitStartMs > HaulProofJobWaitMs) FailHaulProof("the simulation worker did not do the set-up");
                return;
            }
            AimHaulProofView(_haulProofColonistPos);
            _haulProofNextDrawnFrame = Engine.GetFramesDrawn() + HaulProofSettleFrames;
            _haulProofStep = 2;
            return;
        }

        if (Engine.GetFramesDrawn() < _haulProofNextDrawnFrame) return;

        switch (_haulProofStep)
        {
            case 2:
                SaveHaulProofScreenshot("1_orders_block_and_crop_near_the_colonist.png");
                _haulProofWaitStartMs = Time.GetTicksMsec();
                _haulProofStep = 3;
                break;
            case 3:
                if (!_haulProofColonistCarries)
                {
                    if (Time.GetTicksMsec() - _haulProofWaitStartMs > HaulProofJobWaitMs) FailHaulProof("the colonist did not pick up a load");
                    break;
                }
                AimHaulProofView(_haulProofColonistPos);
                SaveHaulProofScreenshot("2_colonist_carries_a_load_to_the_stockpile.png");
                _haulProofWaitStartMs = Time.GetTicksMsec();
                _haulProofStep = 4;
                break;
            case 4:
                if (_haulProofUnitsHauled < 2)
                {
                    if (Time.GetTicksMsec() - _haulProofWaitStartMs > HaulProofJobWaitMs) FailHaulProof($"only {_haulProofUnitsHauled} of 2 units arrived at the stockpile");
                    else if (Engine.GetFramesDrawn() % 60 == 0) AimHaulProofView(_haulProofColonistPos); // follow the colonist (about once a second)
                    break;
                }
                AimHaulProofView(_haulProofColonistPos);
                _haulProofNextDrawnFrame = Engine.GetFramesDrawn() + HaulProofSettleFrames;
                _haulProofStep = 5;
                break;
            case 5:
                SaveHaulProofScreenshot("3_colonist_at_the_stockpile_after_both_deliveries.png");
                GD.Print($"[MainWorld] Haul proof complete: units hauled {_haulProofUnitsHauled}, stockpile limestone {_constructionStockpile.GetUnits(MaterialId.RockLimestone)}, Plump Helmet {_constructionStockpile.GetUnits(MaterialId.FloraPlumpHelmet)}, block cell air {_voxelWorld.GetVoxel(_haulProofBlockCell.X, _haulProofBlockCell.Y, _haulProofBlockCell.Z).IsAir}, crop cell air {_voxelWorld.GetVoxel(_haulProofCropCell.X, _haulProofCropCell.Y, _haulProofCropCell.Z).IsAir}, HUD: {_lastMiningFeedback}");
                _haulProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated haul and harvest proof capture complete. Quitting.");
                break;
        }
    }

    private void FailHaulProof(string reason)
    {
        GD.PrintErr($"[MainWorld] Haul proof failed: {reason}. HUD: {_lastMiningFeedback}");
        _haulProofStep = 6;
        SafeQuitAutomatedCapture("[MainWorld] Automated haul and harvest proof capture failed. Quitting.");
    }

    /// <summary>Puts the Commander orbit camera (the colony view of the player) on the colonist.</summary>
    private void AimHaulProofView(SVector3 colonist)
    {
        _cameraController.SetCommanderOrbitView(new Vector3(colonist.X, colonist.Y, colonist.Z), HaulProofOrbitDistance);
    }

    private void SaveHaulProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[MainWorld] Haul proof: no viewport image for {fileName}.");
            return;
        }

        string targetDir = ResolveProofOutputDirectory("54_haul_and_harvest");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[MainWorld] Haul proof screenshot {targetFile}: {result}");
    }
}
