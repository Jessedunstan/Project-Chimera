using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Commander Building Mode: [V] (Commander) -> Architect dock -> [Blueprints] -> hologram -> Left-Click.
/// A placed blueprint becomes a <see cref="BlueprintConstructionSite"/>. The 60 Hz simulation worker builds the
/// site from the bottom layer up as real architectural voxels in <see cref="VoxelWorld"/> (Law IV).
/// Main thread: hologram, input, HUD. Simulation worker: all voxel writes (through <see cref="ColonyConstructionLedger"/>).
/// </summary>
public partial class MainWorld
{
    private readonly record struct PendingBlueprintPlacement(StructureBlueprint Blueprint, int OriginX, int OriginY, int OriginZ, int RotationSteps);

    private HolographicBlueprintProjector? _blueprintProjector;
    private readonly ColonyConstructionLedger _constructionLedger = new();
    private readonly ConcurrentQueue<PendingBlueprintPlacement> _pendingBlueprintPlacements = new();
    private readonly BlueprintBuildStep[] _constructionModifiedScratch = new BlueprintBuildStep[ColonyConstructionLedger.MaxActiveSites];

    // Written by the simulation worker, read by the HUD and the proof capture on the main thread.
    private volatile string _constructionHudStatus = "No active sites";
    private volatile int _constructionCompletedSites;
    private volatile int _constructionActiveSites;
    private volatile float _constructionLeadSiteProgress;

    /// <summary>Simulation ticks between chunk remesh requests while a site is in work (buffer cadence: 10 Hz at 60 Hz ticks).</summary>
    private const ulong ConstructionRemeshIntervalTicks = 6;
    private bool _constructionRemeshPending; // simulation worker only

    private bool _autoCaptureBuildingModeProof;
    private int _buildingProofLastLoadedChunks;
    private int _buildingProofStreamingStableFrames;
    private Vector3I _buildingProofOrigin;
    private int _buildingProofStage;
    private int _buildingProofFrames;
    private int _buildingProofSettleFrames;
    private bool _blueprintCursorLockedForCapture;

    private void SetupBuildingMode()
    {
        _blueprintProjector = new HolographicBlueprintProjector { Name = "BlueprintProjector" };
        AddChild(_blueprintProjector);

        _blueprintProjector.OnBlueprintPlaced += (blueprint, origin, rotationSteps) =>
        {
            _pendingBlueprintPlacements.Enqueue(new PendingBlueprintPlacement(blueprint, origin.X, origin.Y, origin.Z, rotationSteps));
            _lastMiningFeedback = $"Blueprint placed: {blueprint.DisplayName} at ({origin.X}, {origin.Y}, {origin.Z}). Construction started.";
        };

        if (_architectMenu != null)
        {
            _architectMenu.OnSelectionChanged += selection =>
            {
                if (_blueprintProjector == null) return;
                if (selection.IsBlueprint && BlueprintCatalog.Get(selection.BlueprintId!) is { } blueprint)
                {
                    _blueprintProjector.SetBlueprint(blueprint);
                    _lastMiningFeedback = $"Blueprint: {blueprint.DisplayName} | Left-Click to place, [R] to rotate, Right-Click to cancel";
                }
                else if (_blueprintProjector.HasActiveBlueprint)
                {
                    _blueprintProjector.CancelPlacement();
                }
            };
        }

        if (_cameraController != null)
        {
            _cameraController.ModeChanged += mode =>
            {
                // The hologram is a Commander tool. Leave it when the player goes back to the Hero.
                if (mode != CameraMode.CommanderOrbit && _blueprintProjector != null && _blueprintProjector.HasActiveBlueprint)
                {
                    _architectMenu?.ClearSelection();
                }
            };
        }
    }

    /// <summary>Main thread, each frame: moves the hologram to the ground cell below the mouse cursor.</summary>
    private void UpdateBuildingMode()
    {
        if (_blueprintProjector == null || !_blueprintProjector.HasActiveBlueprint || _blueprintCursorLockedForCapture) return;
        if (_cameraController?.Camera == null || _cameraController.Mode != CameraMode.CommanderOrbit) return;

        var cam = _cameraController.Camera;
        Vector2 mouse = GetViewport().GetMousePosition();
        var rayOrigin = cam.ProjectRayOrigin(mouse);
        var rayNormal = cam.ProjectRayNormal(mouse);
        var o = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
        var d = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);

        if (VoxelRaycast.Cast(_voxelWorld, o, d, maxDistance: 160.0f, out var hit))
        {
            // The cell above the ground voxel: the foundation layer then sits on the ground, not in it.
            _blueprintProjector.UpdateCursorPosition(new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 1, hit.VoxelZ + 0.5f), _voxelWorld);
        }
    }

    /// <summary>
    /// Main thread: input while a blueprint hologram is active in Commander mode.
    /// Returns true if the event was used. Left-Click places, [R] rotates, Right-Click cancels.
    /// </summary>
    private bool HandleBuildingModeInput(InputEvent @event)
    {
        if (_blueprintProjector == null || !_blueprintProjector.HasActiveBlueprint) return false;
        if (_cameraController == null || _cameraController.Mode != CameraMode.CommanderOrbit) return false;

        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.R)
        {
            _blueprintProjector.Rotate();
            GetViewport().SetInputAsHandled();
            return true;
        }

        if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                TryPlaceActiveBlueprint();
                GetViewport().SetInputAsHandled();
                return true;
            }

            if (mb.ButtonIndex == MouseButton.Right && !Input.IsKeyPressed(Key.Alt))
            {
                _architectMenu?.ClearSelection();
                _lastMiningFeedback = "Blueprint placement cancelled.";
                GetViewport().SetInputAsHandled();
                return true;
            }
        }

        return false;
    }

    private bool TryPlaceActiveBlueprint()
    {
        var projector = _blueprintProjector;
        if (projector?.ActiveBlueprint == null) return false;

        if (!projector.IsPlacementValid)
        {
            _lastMiningFeedback = projector.PlacementReport.Verdict switch
            {
                BlueprintPlacementVerdict.FoundationSubmerged => "Cannot build here: the foundation is in a fluid.",
                BlueprintPlacementVerdict.FoundationUnsupported => "Cannot build here: the ground is too far below the foundation.",
                _ => "Cannot build here: move the cursor to solid ground."
            };
            return false;
        }

        // Do not build a structure around the Hero's body.
        var origin = projector.CurrentOriginVoxel;
        var (dimX, dimY, dimZ) = projector.ActiveBlueprint.GetRotatedDimensions(projector.RotationSteps);
        var hero = _heroKinematicBody.Bounds;
        bool heroInside =
            hero.Max.X > origin.X && hero.Min.X < origin.X + dimX &&
            hero.Max.Y > origin.Y && hero.Min.Y < origin.Y + dimY &&
            hero.Max.Z > origin.Z && hero.Min.Z < origin.Z + dimZ;
        if (heroInside)
        {
            _lastMiningFeedback = "Cannot build here: the Hero is inside the site. Move the Hero or the blueprint.";
            return false;
        }

        return projector.TryConfirmPlacement();
    }

    /// <summary>
    /// Simulation worker, each 60 Hz tick: opens queued sites and advances each active site by one construction step.
    /// One step per tick per site is the build rate (60 voxels each second for one site).
    /// The chunk remesh is requested at <see cref="ConstructionRemeshIntervalTicks"/> so that the mesher cost
    /// (about 5 ms for each dirty chunk) does not load each 60 Hz tick.
    /// </summary>
    private void StepBlueprintConstruction(ulong microTick)
    {
        while (_pendingBlueprintPlacements.TryDequeue(out var pending))
        {
            var layout = BlueprintLayout.Resolve(pending.Blueprint, pending.RotationSteps);
            var report = BlueprintConstructionSite.EvaluatePlacement(_voxelWorld, layout, pending.OriginX, pending.OriginY, pending.OriginZ);
            if (!report.IsValid)
            {
                _lastMiningFeedback = $"Construction of {pending.Blueprint.DisplayName} rejected: {report.Verdict}.";
                GD.Print($"[Chimera.Construction] Site rejected: {pending.Blueprint.Id} at ({pending.OriginX},{pending.OriginY},{pending.OriginZ}): {report.Verdict}.");
                continue;
            }

            var site = BlueprintConstructionSite.Create(_voxelWorld, layout, pending.OriginX, pending.OriginY, pending.OriginZ);
            if (!_constructionLedger.TryAddSite(site))
            {
                _lastMiningFeedback = $"Construction of {pending.Blueprint.DisplayName} rejected: {ColonyConstructionLedger.MaxActiveSites} sites are active. Wait for one to complete.";
            }
            else
            {
                GD.Print($"[Chimera.Construction] Site opened: {pending.Blueprint.Id} at ({pending.OriginX},{pending.OriginY},{pending.OriginZ}) rot {pending.RotationSteps * 90} deg | {site.TotalSteps} steps ({report.PlinthVoxels} plinth, {report.TerrainVoxelsReplaced} terrain voxels replaced).");
            }
        }

        if (_constructionLedger.ActiveSiteCount == 0)
        {
            if (_constructionRemeshPending)
            {
                _constructionRemeshPending = false;
                _needsRemesh = true;
            }
            if (_constructionActiveSites != 0)
            {
                _constructionActiveSites = 0;
                _constructionLeadSiteProgress = 1f;
            }
            return;
        }

        int completedBefore = _constructionLedger.CompletedSiteCount;
        int changed = _constructionLedger.StepAssembly(_voxelWorld, stepsPerSite: 1, _constructionModifiedScratch);
        if (changed > 0)
        {
            _constructionRemeshPending = true;
            int reported = Math.Min(changed, _constructionModifiedScratch.Length);
            for (int i = 0; i < reported; i++)
            {
                ref readonly var step = ref _constructionModifiedScratch[i];
                if (step.Action == BlueprintBuildAction.PlaceSolid && _hydrologyEngine != null)
                {
                    SubterraneanHydrologyCoupler.NotifySolidVoxelPlaced(_hydrologyEngine, step.X, step.Y, step.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                }
            }
        }

        if (_constructionRemeshPending && (microTick % ConstructionRemeshIntervalTicks == 0 || _constructionLedger.ActiveSiteCount == 0))
        {
            _constructionRemeshPending = false;
            _needsRemesh = true;
        }

        _constructionActiveSites = _constructionLedger.ActiveSiteCount;
        var lead = _constructionLedger.GetActiveSite(0);
        if (lead != null)
        {
            _constructionLeadSiteProgress = lead.Progress01;
        }

        if (_constructionLedger.CompletedSiteCount > completedBefore)
        {
            _constructionCompletedSites = _constructionLedger.CompletedSiteCount;
            var done = _constructionLedger.LastCompletedSite;
            if (done != null)
            {
                _lastMiningFeedback = $"Construction complete: {done.Layout.Blueprint.DisplayName} ({done.VoxelsWritten} voxels placed).";
                GD.Print($"[Chimera.Construction] Site complete: {done.Layout.Blueprint.Id} | {done.VoxelsWritten} voxels written in {done.TotalSteps} steps.");
                _constructionHudStatus = $"{_constructionLedger.ActiveSiteCount} active | {_constructionLedger.CompletedSiteCount} complete | last: {done.Layout.Blueprint.DisplayName}";
            }
        }
        else if (lead != null && (lead.NextStepIndex & 15) == 0)
        {
            // Refresh the HUD text on each 16th step only: the worker tick must not build a string each tick.
            _constructionHudStatus = $"{_constructionLedger.ActiveSiteCount} active | {lead.Layout.Blueprint.DisplayName} {lead.NextStepIndex}/{lead.TotalSteps} voxels";
        }
    }

    /// <summary>Command Chat: <c>/blueprint</c>, <c>/blueprint list</c>, <c>/blueprint &lt;id&gt;</c>, <c>/blueprint cancel</c>, <c>/blueprint status</c>.</summary>
    private void HandleBlueprintCommand(string[] parts)
    {
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "list";
        switch (sub)
        {
            case "list":
                _commandChat?.AddLogMessage("[color=#4fc3f7]📐 Blueprints[/color] (use [b]/blueprint <id>[/b], then Left-Click the ground in Commander mode):");
                foreach (var blueprint in BlueprintCatalog.AllBlueprints)
                {
                    _commandChat?.AddLogMessage($"  [color=#b0bec5]{blueprint.Id}[/color] — {blueprint.DisplayName} ({blueprint.SizeX}x{blueprint.SizeY}x{blueprint.SizeZ}, {blueprint.Category})");
                }
                break;

            case "cancel":
                _architectMenu?.ClearSelection();
                _commandChat?.AddLogMessage("[color=#ffb74d]Blueprint placement cancelled.[/color]");
                break;

            case "status":
                _commandChat?.AddLogMessage($"[color=#4fc3f7]🏗 Construction:[/color] {_constructionHudStatus}");
                break;

            default:
                if (BlueprintCatalog.Get(sub) is not { } selected)
                {
                    _commandChat?.AddLogMessage($"[color=#ef5350]Unknown blueprint '{sub}'. Use /blueprint list.[/color]");
                    break;
                }

                if (_cameraController != null && _cameraController.Mode != CameraMode.CommanderOrbit)
                {
                    _cameraController.CycleMode();
                }
                _architectMenu?.SelectBlueprint(selected.Id);
                _commandChat?.AddLogMessage($"[color=#00e676]Blueprint selected: {selected.DisplayName}.[/color] Left-Click the ground to place, [R] to rotate, Right-Click to cancel.");
                break;
        }
    }

    /// <summary>
    /// Finds a valid site for <paramref name="layout"/> near a world position. The search radius comes from the
    /// blueprint footprint and the candidate height from the terrain surface (Law V: no fixed coordinates).
    /// The best site needs the fewest plinth voxels and replaces the fewest existing voxels.
    /// </summary>
    private bool TryFindBlueprintSiteNear(BlueprintLayout layout, Vector3 center, out Vector3I origin)
    {
        origin = default;
        if (_stratigraphy == null) return false;

        int footprint = Math.Max(layout.DimX, layout.DimZ);
        int bestScore = int.MaxValue;
        const int directions = 16; // angular samples on each search ring

        for (int ring = 1; ring <= 6; ring++)
        {
            float radius = footprint * (0.75f + ring * 0.5f);
            for (int i = 0; i < directions; i++)
            {
                float angle = i * (MathF.Tau / directions);
                int cx = (int)MathF.Floor(center.X + MathF.Cos(angle) * radius);
                int cz = (int)MathF.Floor(center.Z + MathF.Sin(angle) * radius);
                int ox = cx - layout.DimX / 2;
                int oz = cz - layout.DimZ / 2;
                int oy = _stratigraphy.GetSurfaceElevation(cx, cz) + 1;

                var report = BlueprintConstructionSite.EvaluatePlacement(_voxelWorld, layout, ox, oy, oz);
                if (!report.IsValid) continue;

                int score = report.PlinthVoxels + report.TerrainVoxelsReplaced;
                if (score < bestScore)
                {
                    bestScore = score;
                    origin = new Vector3I(ox, oy, oz);
                }
            }

            if (bestScore == 0) break;
        }

        return bestScore != int.MaxValue;
    }

    /// <summary>
    /// <c>--capture-building-mode-proof</c>: selects a blueprint, shows the hologram, places it, and captures the
    /// hologram, the site in work, and the complete structure. Stages advance on construction progress, not on a
    /// fixed frame count, because the build runs on the simulation worker.
    /// </summary>
    private void ProcessMainWorldBuildingModeProofCapture()
    {
        _buildingProofFrames++;
        if (_buildingProofFrames > 14000)
        {
            GD.PrintErr($"[MainWorld] Building Mode proof capture timed out at stage {_buildingProofStage} (wallMs={Time.GetTicksMsec()}, paused={_isPaused}, simTick={_currentSimMicroTick}, queued={_pendingBlueprintPlacements.Count}, active={_constructionActiveSites}, progress={_constructionLeadSiteProgress:F2}, simFaulted={_simTask?.IsFaulted}, simError={_simTask?.Exception?.InnerException?.Message}).");
            SafeQuitAutomatedCapture("[MainWorld] Automated Commander Building Mode proof capture stopped (timeout). Quitting.");
            return;
        }

        var projector = _blueprintProjector;
        if (projector == null || _cameraController == null || _architectMenu == null) return;

        switch (_buildingProofStage)
        {
            case 0: // Let the world load and the first meshes upload.
                if (_buildingProofFrames < 60) return;

                var blueprint = BlueprintCatalog.Get("dwarven_vaulted_dining_hall")!;
                var layout = BlueprintLayout.Resolve(blueprint);
                if (_buildingProofSettleFrames == 0)
                {
                    if (!TryFindBlueprintSiteNear(layout, _shelterCenterPos, out _buildingProofOrigin))
                    {
                        GD.PrintErr("[MainWorld] Building Mode proof: no valid site near the shelter.");
                        SafeQuitAutomatedCapture("[MainWorld] Automated Commander Building Mode proof capture stopped (no site). Quitting.");
                        return;
                    }

                    var siteCenter = new Vector3(_buildingProofOrigin.X + layout.DimX * 0.5f, _buildingProofOrigin.Y + layout.DimY * 0.4f, _buildingProofOrigin.Z + layout.DimZ * 0.5f);
                    float span = Math.Max(layout.DimX, layout.DimZ);
                    _cameraController.SetCommanderOrbitView(siteCenter, distance: span * 2.4f);
                    // A low three-quarter view shows the walls and the door; the orbit view above sets the streaming centre.
                    _cameraController.SetExplicitCameraView(siteCenter + new Vector3(span * 0.95f, span * 0.6f, span * 1.25f), siteCenter);
                    if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
                    _buildingProofSettleFrames = 1;
                    return;
                }

                // The camera move starts chunk streaming at the site. Wait until the loaded chunk count is stable.
                if (_loadedChunkCount != _buildingProofLastLoadedChunks)
                {
                    _buildingProofLastLoadedChunks = _loadedChunkCount;
                    _buildingProofStreamingStableFrames = 0;
                    return;
                }
                if (++_buildingProofStreamingStableFrames < 240) return;

                var origin = _buildingProofOrigin;
                _architectMenu.SelectBlueprint(blueprint.Id);
                _blueprintCursorLockedForCapture = true;
                projector.UpdateCursorPosition(new Vector3(origin.X + layout.DimX * 0.5f, origin.Y, origin.Z + layout.DimZ * 0.5f), _voxelWorld);
                _buildingProofSettleFrames = 0;
                _buildingProofStage = 1;
                break;

            case 1: // Hologram visible: capture it, then place the blueprint.
                if (++_buildingProofSettleFrames < 30) return;
                SaveBuildingModeProofScreenshot("screenshot_1_blueprint_hologram.png");
                if (!TryPlaceActiveBlueprint())
                {
                    GD.PrintErr($"[MainWorld] Building Mode proof: placement failed ({_lastMiningFeedback}).");
                    SafeQuitAutomatedCapture("[MainWorld] Automated Commander Building Mode proof capture stopped (placement failed). Quitting.");
                    return;
                }
                _architectMenu.ClearSelection();
                _buildingProofStage = 2;
                break;

            case 2: // Site in work.
                if (_constructionCompletedSites == 0 && _constructionLeadSiteProgress < 0.5f) return;
                if (_constructionCompletedSites == 0)
                {
                    SaveBuildingModeProofScreenshot("screenshot_2_construction_in_work.png");
                }
                _buildingProofStage = 3;
                break;

            case 3: // Structure complete: wait for the last chunk meshes, then capture.
                if (_constructionCompletedSites == 0) return;
                _buildingProofSettleFrames = 0;
                _buildingProofStage = 4;
                break;

            case 4:
                if (++_buildingProofSettleFrames < 45) return;
                SaveBuildingModeProofScreenshot("screenshot_3_structure_complete.png");
                GD.Print($"[MainWorld] Building Mode proof: {_constructionHudStatus}");
                _buildingProofStage = 5;
                break;

            default:
                SafeQuitAutomatedCapture("[MainWorld] Automated Commander Building Mode proof capture complete. Quitting.");
                break;
        }
    }

    private void SaveBuildingModeProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("45_commander_building_mode");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            if (img.SavePng(targetFile) == Error.Ok)
            {
                GD.Print($"[MainWorld] Saved Commander Building Mode proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Building Mode proof capture error: {ex.Message}");
        }
    }
}
