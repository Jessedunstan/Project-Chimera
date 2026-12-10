using System;
using Godot;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture <c>--capture-scaffold-proof</c> (Commander Building Mode part 3): on the TEST SEED, the builder crew
/// builds a blueprint higher than its reach, with too little stock of one material. The scaffold and the quarry loop
/// must both run. Log lines are the proof; 3 pictures go to <c>TESTS/proofs/57_builder_scaffold_quarry/</c>.
/// </summary>
public partial class MainWorld
{
    private const string ScaffoldProofBlueprintId = "dwarven_barbican_gate"; // 8 blocks high: more than the reach
    private const int ScaffoldProofShortUnits = 10; // units of the short material that quarriers must supply

    private bool _autoCaptureScaffoldProof;
    private int _scaffoldProofStage;
    private int _scaffoldProofFrames;
    private int _scaffoldProofWaitFrames;
    private Vector3I _scaffoldProofOrigin;
    private int _scaffoldProofStableFrames;
    private int _scaffoldProofLastChunks;
    private bool _scaffoldProofQuarryShotSaved;
    private bool _scaffoldProofScaffoldShotSaved;
    private int _scaffoldProofTimedStage = -1;
    private ulong _scaffoldProofStageStartMs;

    // Wall-clock limit of each stage (index = stage), in minutes. Stage 3 is the whole build with the quarry loop.
    private static readonly int[] ScaffoldProofStageLimitMinutes = { 3, 3, 1, 20, 1 };

    // Main thread -> worker: the stock set-up runs on the worker, which owns the stockpile.
    private volatile bool _scaffoldProofSetupRequested;
    private bool _scaffoldProofSetupDone; // worker only
    private MaterialId _scaffoldProofShortMaterial; // worker only
    private int _scaffoldProofSourceCountBefore; // worker only
    private int _scaffoldProofFallbacks; // worker only
    private bool _scaffoldProofSummaryDone; // worker only
    private bool _scaffoldProofPlanLogged; // worker only
    private MaterialId _scaffoldProofWood; // worker only
    private int _scaffoldProofWoodBefore; // worker only

    // Worker -> main thread: published copies for the capture stages.
    private volatile int _proofScaffoldUp;
    private volatile int _proofPlacedFromScaffold;
    private volatile int _proofQuarrierX = int.MinValue;
    private volatile int _proofQuarrierY;
    private volatile int _proofQuarrierZ;
    private volatile bool _proofCrewAllIdle;
    private volatile int _proofUnitsQuarried;
    private volatile int _proofNoSourceReports;

    /// <summary>Simulation worker: the stock set-up, the published copies, and the log lines of the proof.</summary>
    private void StepScaffoldProofOnWorker()
    {
        if (!_autoCaptureScaffoldProof || !_builderCrewReady) return;
        var crew = _builderCrew!;
        var stock = _constructionStockpile;

        if (_scaffoldProofSetupRequested && !_scaffoldProofSetupDone)
        {
            _scaffoldProofSetupDone = true;
            var layout = BlueprintLayout.Resolve(BlueprintCatalog.Get(ScaffoldProofBlueprintId)!);
            int radius = crew.Settings.QuarrySearchRadiusVoxels;

            // The short material: the blueprint material with the most exposed natural voxels near the stockpile.
            MaterialId best = MaterialId.None;
            int bestExposed = -1;
            var cells = layout.Cells;
            for (int i = 0; i < cells.Length; i++)
            {
                MaterialId m = cells[i].Material;
                if (cells[i].Action != BlueprintBuildAction.PlaceSolid || m == best) continue;
                int exposed = CountNaturalVoxelsNearStockpile(m, radius, exposedOnly: true);
                if (exposed > bestExposed) { best = m; bestExposed = exposed; }
            }
            _scaffoldProofShortMaterial = best;

            int need = 0;
            for (int i = 0; i < cells.Length; i++) if (cells[i].Material == best) need++;
            int before = stock.GetUnits(best);
            int keep = Math.Max(0, need - ScaffoldProofShortUnits);
            stock.Withdraw(best, Math.Max(0, before - keep));
            _scaffoldProofSourceCountBefore = CountNaturalVoxelsNearStockpile(best, radius, exposedOnly: false);
            GD.Print($"[MainWorld] Scaffold proof: short material {best}: blueprint needs {need}, stock {before} -> {stock.GetUnits(best)}; exposed natural {best} voxels in range {radius}: {bestExposed}; natural {best} voxels in range before: {_scaffoldProofSourceCountBefore}.");
            GD.Print($"[MainWorld] Scaffold proof: wood stock before: Pine {stock.GetUnits(MaterialId.WoodPine)}, Oak {stock.GetUnits(MaterialId.WoodOak)}, Redwood {stock.GetUnits(MaterialId.WoodRedwood)}, TowerCap {stock.GetUnits(MaterialId.WoodTowerCap)}.");

            // The scaffold wood must come from the quarry loop too: the proof takes all wood out of the stock (the
            // blueprint needs no wood). The crew then selects a wood that a quarrier can find in range.
            int woodTaken = stock.Withdraw(MaterialId.WoodPine, int.MaxValue) + stock.Withdraw(MaterialId.WoodOak, int.MaxValue)
                + stock.Withdraw(MaterialId.WoodRedwood, int.MaxValue) + stock.Withdraw(MaterialId.WoodTowerCap, int.MaxValue);
            GD.Print($"[MainWorld] Scaffold proof: took {woodTaken} wood units out of the stock; natural wood in range {radius}: Pine {CountNaturalVoxelsNearStockpile(MaterialId.WoodPine, radius, false)}, Oak {CountNaturalVoxelsNearStockpile(MaterialId.WoodOak, radius, false)}, Redwood {CountNaturalVoxelsNearStockpile(MaterialId.WoodRedwood, radius, false)}, TowerCap {CountNaturalVoxelsNearStockpile(MaterialId.WoodTowerCap, radius, false)}.");
        }

        if (!_scaffoldProofPlanLogged && crew.ScaffoldCellsPlanned > 0)
        {
            _scaffoldProofPlanLogged = true;
            var site = _constructionLedger.GetActiveSite(0);
            _scaffoldProofWood = site != null ? crew.GetScaffoldMaterial(site) : MaterialId.None;
            _scaffoldProofWoodBefore = CountNaturalVoxelsNearStockpile(_scaffoldProofWood, crew.Settings.QuarrySearchRadiusVoxels, exposedOnly: false);
            GD.Print($"[MainWorld] Scaffold proof: scaffold planned: {crew.ScaffoldCellsPlanned} cells of {_scaffoldProofWood}; stock {stock.GetUnits(_scaffoldProofWood)}; natural {_scaffoldProofWood} voxels in range {_scaffoldProofWoodBefore}.");
        }

        _proofScaffoldUp = crew.ScaffoldVoxelsUp;
        _proofPlacedFromScaffold = crew.UnitsPlacedFromScaffold;
        int qx = int.MinValue, qy = 0, qz = 0;
        bool allIdle = true;
        for (int b = 0; b < crew.BuilderCount; b++)
        {
            if (crew.TryGetQuarryTarget(b, out int x, out int y, out int z, out _) && qx == int.MinValue) { qx = x; qy = y; qz = z; }
            if (crew.GetActivity(b) != BuilderActivity.Idle || crew.GetCarriedUnits(b) != 0) allIdle = false;
        }
        _proofQuarrierY = qy;
        _proofQuarrierZ = qz;
        _proofQuarrierX = qx;
        // Idle with empty hands is not enough: a builder that removed the last scaffold voxels is idle for one tick at
        // the stair before it carries them home. All scaffold units must be back in the stock.
        _proofCrewAllIdle = allIdle && crew.ScaffoldUnitsReturned == crew.ScaffoldUnitsPlaced;
        _proofUnitsQuarried = crew.UnitsQuarried;
        _proofNoSourceReports = crew.NoSourceReports;

        // No source in range is a real result. Then the proof adds the short units by the /stockpile path, so that the
        // scaffold part still runs, and says so in the log.
        if (_scaffoldProofSetupDone && crew.NoSourceReports > _scaffoldProofFallbacks && crew.NoSourceMaterial != MaterialId.None)
        {
            _scaffoldProofFallbacks = crew.NoSourceReports;
            var missing = crew.NoSourceMaterial;
            GD.Print($"[MainWorld] Scaffold proof: RESULT none in range for {missing} (radius {crew.Settings.QuarrySearchRadiusVoxels}). Proof fallback: /stockpile add {missing} {ScaffoldProofShortUnits * 4}.");
            _pendingStockpileDeposits.Enqueue(new BlueprintMaterialRequirement(missing, ScaffoldProofShortUnits * 4));
        }

        if (_scaffoldProofSetupDone && !_scaffoldProofSummaryDone && _constructionCompletedSites > 0 && crew.ScaffoldVoxelsUp == 0 && _proofCrewAllIdle)
        {
            _scaffoldProofSummaryDone = true;
            var m = _scaffoldProofShortMaterial;
            int after = CountNaturalVoxelsNearStockpile(m, crew.Settings.QuarrySearchRadiusVoxels, exposedOnly: false);
            GD.Print($"[MainWorld] Scaffold proof: COMPLETE. Units quarried {crew.UnitsQuarried}; natural {m} voxels in range {_scaffoldProofSourceCountBefore} -> {after} (lost {_scaffoldProofSourceCountBefore - after}); scaffold placed {crew.ScaffoldUnitsPlaced}, returned {crew.ScaffoldUnitsReturned}, up {crew.ScaffoldVoxelsUp}; blueprint voxels placed from the scaffold {crew.UnitsPlacedFromScaffold}; path requests {crew.PathRequests}; strike removals dropped {crew.StrikeRemovalsDropped}.");
            GD.Print($"[MainWorld] Scaffold proof: scaffold wood {_scaffoldProofWood}: natural voxels in range {_scaffoldProofWoodBefore} -> {CountNaturalVoxelsNearStockpile(_scaffoldProofWood, crew.Settings.QuarrySearchRadiusVoxels, exposedOnly: false)}.");
            GD.Print($"[MainWorld] Scaffold proof: wood stock after: Pine {stock.GetUnits(MaterialId.WoodPine)}, Oak {stock.GetUnits(MaterialId.WoodOak)}, Redwood {stock.GetUnits(MaterialId.WoodRedwood)}, TowerCap {stock.GetUnits(MaterialId.WoodTowerCap)}; {m} stock {stock.GetUnits(m)}.");
        }
    }

    private int CountNaturalVoxelsNearStockpile(MaterialId material, int radius, bool exposedOnly)
    {
        var c = _constructionStockpile.Position;
        int cx = (int)MathF.Floor(c.X), cy = (int)MathF.Floor(c.Y), cz = (int)MathF.Floor(c.Z);
        int count = 0;
        for (int y = cy - radius; y <= cy + radius; y++)
            for (int z = cz - radius; z <= cz + radius; z++)
                for (int x = cx - radius; x <= cx + radius; x++)
                {
                    var v = _voxelWorld.GetVoxel(x, y, z);
                    if (!v.IsSolid || v.Material != material || v.IsArchitectural) continue;
                    if (exposedOnly && _voxelWorld.GetVoxel(x + 1, y, z).IsSolid && _voxelWorld.GetVoxel(x - 1, y, z).IsSolid
                        && _voxelWorld.GetVoxel(x, y, z + 1).IsSolid && _voxelWorld.GetVoxel(x, y, z - 1).IsSolid) continue;
                    count++;
                }
        return count;
    }

    /// <summary>Main thread: stages of the proof. Stages advance on the published copies, not on frame counts.</summary>
    private void ProcessMainWorldScaffoldProofCapture()
    {
        _scaffoldProofFrames++;
        ulong nowMs = Time.GetTicksMsec();
        if (_scaffoldProofTimedStage != _scaffoldProofStage)
        {
            _scaffoldProofTimedStage = _scaffoldProofStage;
            _scaffoldProofStageStartMs = nowMs;
        }
        if (_scaffoldProofStage < ScaffoldProofStageLimitMinutes.Length
            && nowMs - _scaffoldProofStageStartMs > (ulong)ScaffoldProofStageLimitMinutes[_scaffoldProofStage] * 60_000UL)
        {
            GD.PrintErr($"[MainWorld] Scaffold proof FAILED: stage {_scaffoldProofStage} took more than {ScaffoldProofStageLimitMinutes[_scaffoldProofStage]} min. Not met: {DescribeScaffoldProofWait()} | {_builderCrewHudStatus}");
            SafeQuitAutomatedCapture("[MainWorld] Automated scaffold proof capture stopped (stage time limit). Quitting.");
            return;
        }

        var projector = _blueprintProjector;
        if (projector == null || _cameraController == null || _architectMenu == null) return;
        var layout = BlueprintLayout.Resolve(BlueprintCatalog.Get(ScaffoldProofBlueprintId)!);
        var siteCenter = new Vector3(_scaffoldProofOrigin.X + layout.DimX * 0.5f, _scaffoldProofOrigin.Y + layout.DimY * 0.4f, _scaffoldProofOrigin.Z + layout.DimZ * 0.5f);
        float span = Math.Max(layout.DimX, layout.DimZ);

        switch (_scaffoldProofStage)
        {
            case 0: // World loaded and crew mustered: find a site near the stockpile, set up the short stock.
                if (_scaffoldProofFrames < 60 || !_builderCrewReady) return;
                var stock = _constructionStockpile.Position;
                if (!TryFindBlueprintSiteNear(layout, new Vector3(stock.X, stock.Y, stock.Z), out _scaffoldProofOrigin))
                {
                    SafeQuitAutomatedCapture("[MainWorld] Scaffold proof: no valid site near the stockpile. Quitting.");
                    return;
                }
                siteCenter = new Vector3(_scaffoldProofOrigin.X + layout.DimX * 0.5f, _scaffoldProofOrigin.Y + layout.DimY * 0.4f, _scaffoldProofOrigin.Z + layout.DimZ * 0.5f);
                _cameraController.SetCommanderOrbitView(siteCenter, distance: span * 2.4f);
                SetScaffoldProofSiteCamera(siteCenter, span);
                if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
                _scaffoldProofSetupRequested = true;
                GD.Print($"[MainWorld] Scaffold proof: site {ScaffoldProofBlueprintId} at ({_scaffoldProofOrigin.X}, {_scaffoldProofOrigin.Y}, {_scaffoldProofOrigin.Z}), stockpile ({stock.X:F0}, {stock.Y:F0}, {stock.Z:F0}).");
                _scaffoldProofStage = 1;
                break;

            case 1: // Wait for stable streaming, then place through the real Commander placement path.
                if (_loadedChunkCount != _scaffoldProofLastChunks) { _scaffoldProofLastChunks = _loadedChunkCount; _scaffoldProofStableFrames = 0; return; }
                if (++_scaffoldProofStableFrames < 240) return;
                _architectMenu.SelectBlueprint(ScaffoldProofBlueprintId);
                _blueprintCursorLockedForCapture = true;
                projector.UpdateCursorPosition(new Vector3(_scaffoldProofOrigin.X + layout.DimX * 0.5f, _scaffoldProofOrigin.Y, _scaffoldProofOrigin.Z + layout.DimZ * 0.5f), _voxelWorld);
                _scaffoldProofWaitFrames = 0;
                _scaffoldProofStage = 2;
                break;

            case 2:
                if (++_scaffoldProofWaitFrames < 30) return;
                if (!TryPlaceActiveBlueprint())
                {
                    SafeQuitAutomatedCapture($"[MainWorld] Scaffold proof: placement failed ({_lastMiningFeedback}). Quitting.");
                    return;
                }
                _architectMenu.ClearSelection();
                _scaffoldProofWaitFrames = 0;
                _scaffoldProofStage = 3;
                break;

            case 3: // Site in work: one picture of a quarrier at its source, one of the scaffold with a builder on it.
                if (!_scaffoldProofQuarryShotSaved && _proofQuarrierX != int.MinValue)
                {
                    var target = new Vector3(_proofQuarrierX + 0.5f, _proofQuarrierY + 0.5f, _proofQuarrierZ + 0.5f);
                    if (_scaffoldProofWaitFrames == 0)
                    {
                        var toSite = new Vector3(siteCenter.X - target.X, 0f, siteCenter.Z - target.Z).Normalized();
                        _cameraController.SetExplicitCameraView(target - (toSite * 7f) + new Vector3(0f, 4f, 0f), target);
                    }
                    if (++_scaffoldProofWaitFrames < 90) return;
                    SaveScaffoldProofScreenshot("screenshot_2_quarrier_at_source.png");
                    GD.Print($"[MainWorld] Scaffold proof: quarrier at ({_proofQuarrierX}, {_proofQuarrierY}, {_proofQuarrierZ}), {new Vector3(_constructionStockpile.Position.X, _constructionStockpile.Position.Y, _constructionStockpile.Position.Z).DistanceTo(target):F1} m from the stockpile.");
                    _scaffoldProofQuarryShotSaved = true;
                    _scaffoldProofWaitFrames = 0;
                    SetScaffoldProofSiteCamera(siteCenter, span);
                    return;
                }
                if (!_scaffoldProofScaffoldShotSaved && _proofScaffoldUp > 0 && _proofPlacedFromScaffold > 0)
                {
                    if (++_scaffoldProofWaitFrames < 20) return;
                    SaveScaffoldProofScreenshot("screenshot_1_scaffold_with_builder.png");
                    GD.Print($"[MainWorld] Scaffold proof: scaffold up {_proofScaffoldUp} voxels, {_proofPlacedFromScaffold} blueprint voxels placed from it | {_builderCrewHudStatus}");
                    _scaffoldProofScaffoldShotSaved = true;
                    _scaffoldProofWaitFrames = 0;
                    return;
                }
                if (_constructionCompletedSites == 0 || _proofScaffoldUp > 0 || !_proofCrewAllIdle) return;
                SetScaffoldProofSiteCamera(siteCenter, span);
                _scaffoldProofWaitFrames = 0;
                _scaffoldProofStage = 4;
                break;

            case 4: // Complete and no scaffold left.
                if (++_scaffoldProofWaitFrames < 60) return;
                SaveScaffoldProofScreenshot("screenshot_3_complete_no_scaffold.png");
                GD.Print($"[MainWorld] Scaffold proof: final | {_builderCrewHudStatus}");
                // The site is complete and the scaffold is down. The proof also needs the scaffold in use and the supply
                // loop at work: a quarried block, or a "none in range" report that the player sees.
                string notMet = string.Empty;
                if (!_scaffoldProofScaffoldShotSaved) notMet += " no blueprint voxel was placed from a scaffold;";
                if (_proofUnitsQuarried == 0 && _proofNoSourceReports == 0) notMet += " no block was quarried and no 'none in range' report came;";
                if (notMet.Length == 0) GD.Print($"[MainWorld] Scaffold proof: RESULT PASS | quarried {_proofUnitsQuarried} blocks, {_proofNoSourceReports} 'none in range' reports.");
                else GD.PrintErr($"[MainWorld] Scaffold proof: RESULT FAIL:{notMet} quarried {_proofUnitsQuarried}, 'none in range' reports {_proofNoSourceReports}.");
                _scaffoldProofStage = 5;
                break;

            default:
                SafeQuitAutomatedCapture("[MainWorld] Automated scaffold proof capture complete. Quitting.");
                break;
        }
    }

    /// <summary>The conditions that the current stage waits for, with their values (for the time-limit failure line).</summary>
    private string DescribeScaffoldProofWait() => _scaffoldProofStage switch
    {
        0 => $"crew mustered and a site near the stockpile (crew ready {_builderCrewReady})",
        1 => $"chunk streaming stable for 240 frames (stable {_scaffoldProofStableFrames}, loaded chunks {_loadedChunkCount})",
        2 => "blueprint placement",
        3 => $"quarry picture {_scaffoldProofQuarryShotSaved} (quarried {_proofUnitsQuarried}, 'none in range' reports {_proofNoSourceReports}); "
             + $"scaffold picture {_scaffoldProofScaffoldShotSaved} (scaffold up {_proofScaffoldUp}, blueprint voxels placed from it {_proofPlacedFromScaffold}); "
             + $"site complete {_constructionCompletedSites > 0}; scaffold down {_proofScaffoldUp == 0}; crew idle with all scaffold units back {_proofCrewAllIdle}",
        _ => "final picture"
    };

    private void SetScaffoldProofSiteCamera(Vector3 siteCenter, float span)
    {
        var stock = _constructionStockpile.Position;
        var away = new Vector3(siteCenter.X - stock.X, 0f, siteCenter.Z - stock.Z).Normalized();
        var side = new Vector3(-away.Z, 0f, away.X);
        _cameraController!.SetExplicitCameraView(siteCenter + (away * span * 1.5f) + (side * span * 1.2f) + new Vector3(0f, span * 1.0f, 0f), siteCenter);
    }

    private void SaveScaffoldProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;
            string targetDir = ResolveProofOutputDirectory("57_builder_scaffold_quarry");
            System.IO.Directory.CreateDirectory(targetDir);
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            if (img.SavePng(targetFile) == Error.Ok) GD.Print($"[MainWorld] Saved scaffold proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Scaffold proof screenshot error: {ex.Message}");
        }
    }
}
