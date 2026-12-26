using System;
using System.Collections.Concurrent;
using System.Threading;
using Godot;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Society;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Commander Building Mode: [V] (Commander) -> Architect dock -> [Blueprints] -> hologram -> Left-Click.
/// A placed blueprint becomes a <see cref="BlueprintConstructionSite"/>. The builder crew
/// (<see cref="BlueprintBuilderCrew"/>) carries block units from the colony stockpile to the site and places
/// them from the bottom layer up as real architectural voxels in <see cref="VoxelWorld"/> (Laws IV and IX).
/// In Creative mode the site assembles itself (one voxel per tick, no materials).
/// Main thread: hologram, input, HUD, carried-block visuals. Simulation worker: crew, stockpile, all voxel writes.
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
    private volatile string _constructionStructuralStatus = "DF Structural: ready";
    private volatile int _constructionCompletedSites;
    private volatile int _constructionActiveSites;
    private volatile float _constructionLeadSiteProgress;

    // --- DfStructuralIntegrityScanner hologram cache + Unified [V] Commander (DF + Elven + Crimson Sky) ---
    private enum CommanderDomain : byte { DwarvenFortress = 0, ElvenTreehouse = 1, CrimsonSkyIsland = 2 }
    private enum UnifiedDesignationTool : byte { None = 0, DfRoomDig = 1, DfFloorBuild = 2, ElvenTalanDesignate = 3, ElvenSongBuild = 4, ElvenTendGrove = 5, ElvenForageCanopy = 6, SkyDeckBrace = 7, SkyTetherExtend = 8 }
    private readonly record struct BlueprintStructuralReport(bool IsSupported, int UnsupportedCantileverCells, int MaxOverhangVoxels, float MaxAllowedSpanMeters, string StatusText);
    private readonly record struct ElvenCommanderOrder(UnifiedDesignationTool Tool, int WorldX, int WorldY, int WorldZ, int TargetJobIndex);

    private Label3D? _blueprintStructuralTag;
    private StructureBlueprint? _cachedStructuralBlueprint;
    private Vector3I _cachedStructuralOrigin;
    private int _cachedStructuralRot = -1;
    private BlueprintStructuralReport _cachedStructuralReport;

    private CommanderDomain _activeCommanderDomain = CommanderDomain.DwarvenFortress;
    private UnifiedDesignationTool _activeUnifiedTool = UnifiedDesignationTool.None;
    private readonly ConcurrentQueue<ElvenCommanderOrder> _pendingElvenCommanderOrders = new();
    private volatile int _activeElvenCommanderOrders;
    private volatile int _elvenCommanderFocusY = int.MinValue;
    private volatile string _elvenCommanderSummary = string.Empty;
    private PanelContainer? _unifiedCommanderPanel;
    private Label? _unifiedCommanderDomainLabel;
    private Label? _unifiedCommanderSliceLabel;
    private Label? _unifiedCommanderStatusLabel;
    private Button[]? _unifiedDomainButtons;
    private HBoxContainer? _unifiedToolRow;
    private ulong _unifiedHudLastUpdateMs;

    /// <summary>Simulation ticks between chunk remesh requests while a site is in work (buffer cadence: 10 Hz at 60 Hz ticks).</summary>
    private const ulong ConstructionRemeshIntervalTicks = 6;
    private bool _constructionRemeshPending; // simulation worker only

    // --- Part 2: builder crew and colony stockpile (simulation worker owns these) ---
    private const ulong FirstBuilderEntityId = 401;
    private static readonly System.Numerics.Vector3 BuilderTunicColorRgb = new(0.82f, 0.50f, 0.16f); // amber work tunic (art colour)

    private readonly ConstructionMaterialStockpile _constructionStockpile = new();
    private BlueprintBuilderCrew? _builderCrew;
    private volatile bool _builderCrewReady;
    private readonly ConcurrentQueue<BlueprintMaterialRequirement> _pendingStockpileDeposits = new();
    private readonly BuilderCarryRenderState[][] _builderCarryBuffers =
    {
        new BuilderCarryRenderState[BlueprintBuilderCrew.MaxBuilders],
        new BuilderCarryRenderState[BlueprintBuilderCrew.MaxBuilders]
    };
    private volatile int _builderCarryFrontIndex;
    private volatile int _builderCarryCount;
    private BuilderCrewPresenter? _builderCrewPresenter;
    private bool _stockpileBeaconRegistered;
    private volatile string _builderCrewHudStatus = "Builders: not mustered";
    private int _builderNoSourceReportsSeen; // simulation worker only

    private bool _autoCaptureBuildingModeProof;
    private bool _autoCaptureBuilderCrewProof; // set with _autoCaptureBuildingModeProof: builders do the work
    private bool _buildingProofHaulShotSaved;
    private ulong _buildingProofStartMs;
    private int _buildingProofLastLoadedChunks;
    private int _buildingProofStreamingStableFrames;
    private Vector3I _buildingProofOrigin;
    private int _buildingProofStage;
    private int _buildingProofFrames;
    private int _buildingProofSettleFrames;
    private bool _blueprintCursorLockedForCapture;

    // --- Priority 2: Chore Barn & Town Hall Council Summon bridge (simulation worker owns board) ---
    private enum ChoreCouncilCommandKind : byte
    {
        AssignChore = 0,
        UnassignChore = 1,
        PrioritizeChore = 2,
        SetChoreStatus = 3,
        EnqueueDefaultChore = 4,
        SummonCouncil = 5,
        SeatAllAndBrief = 6,
        AdjournCouncil = 7,
        ApproveDecision = 8,
        RejectDecision = 9,
        SeedProofScenario = 10
    }

    private readonly record struct ChoreCouncilCommand(
        ChoreCouncilCommandKind Kind,
        uint TargetId = 0,
        byte CompanionSlot = 0,
        int IntArg = 0,
        ChoreStatus StatusArg = ChoreStatus.Idle);

    private ChoreBarnCouncilBoard? _choreBarnBoard;
    private readonly ConcurrentQueue<ChoreCouncilCommand> _pendingChoreCouncilCommands = new();
    private readonly ChoreBarnItem[][] _choreSnapshotBuffers =
    {
        new ChoreBarnItem[ChoreBarnCouncilBoard.MaxChores],
        new ChoreBarnItem[ChoreBarnCouncilBoard.MaxChores]
    };
    private readonly CompanionChoreSlotState[][] _companionSlotSnapshotBuffers =
    {
        new CompanionChoreSlotState[ChoreBarnCouncilBoard.CompanionCount],
        new CompanionChoreSlotState[ChoreBarnCouncilBoard.CompanionCount]
    };
    private readonly CouncilDecisionEntry[][] _decisionSnapshotBuffers =
    {
        new CouncilDecisionEntry[ChoreBarnCouncilBoard.MaxCouncilDecisions],
        new CouncilDecisionEntry[ChoreBarnCouncilBoard.MaxCouncilDecisions]
    };
    private readonly string[][] _companionNameSnapshotBuffers =
    {
        new string[ChoreBarnCouncilBoard.CompanionCount],
        new string[ChoreBarnCouncilBoard.CompanionCount]
    };
    private readonly CompanionOathState[][] _companionOathSnapshotBuffers =
    {
        new CompanionOathState[ChoreBarnCouncilBoard.CompanionCount],
        new CompanionOathState[ChoreBarnCouncilBoard.CompanionCount]
    };
    private readonly ChoreBarnBoardTelemetry[] _choreTelemetrySnapshots = new ChoreBarnBoardTelemetry[2];
    private volatile int _choreCouncilFrontIndex;
    private volatile int _choreSnapshotCount;
    private volatile int _decisionSnapshotCount;
    private long _choreCouncilStateVersion;

    private void SetupBuildingMode()
    {
        _blueprintProjector = new HolographicBlueprintProjector { Name = "BlueprintProjector" };
        AddChild(_blueprintProjector);

        _blueprintStructuralTag = new Label3D
        {
            Name = "BlueprintStructuralTag",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FixedSize = true,
            PixelSize = 0.0014f,
            NoDepthTest = true,
            FontSize = 24,
            OutlineSize = 8,
            Visible = false
        };
        _blueprintProjector.AddChild(_blueprintStructuralTag);

        _builderCrewPresenter = new BuilderCrewPresenter { Name = "BuilderCrewPresenter" };
        AddChild(_builderCrewPresenter);

        BuildUnifiedCommanderDock();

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

            _architectMenu.OnChoreAssignRequested += (choreId, slot) =>
                _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.AssignChore, choreId, slot));
            _architectMenu.OnChoreUnassignRequested += choreId =>
                _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.UnassignChore, choreId));
            _architectMenu.OnChorePrioritizeRequested += (choreId, delta) =>
                _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.PrioritizeChore, choreId, IntArg: delta));
            _architectMenu.OnChoreStatusRequested += (choreId, status) =>
                _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.SetChoreStatus, choreId, StatusArg: status));
            _architectMenu.OnChoreEnqueueForCompanionRequested += slot =>
                _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.EnqueueDefaultChore, CompanionSlot: slot));
            _architectMenu.OnCouncilSummonRequested += () =>
                _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.SummonCouncil));
            _architectMenu.OnCouncilAdjournRequested += () =>
                _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.AdjournCouncil));
            _architectMenu.OnCouncilDecisionApproved += decisionId =>
                _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.ApproveDecision, decisionId));
            _architectMenu.OnCouncilDecisionRejected += decisionId =>
                _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.RejectDecision, decisionId));
        }

        if (_cameraController != null)
        {
            _cameraController.ModeChanged += mode =>
            {
                // The hologram is a Commander tool. Leave it when the player goes back to the Hero.
                if (mode != CameraMode.CommanderOrbit)
                {
                    if (_blueprintProjector != null && _blueprintProjector.HasActiveBlueprint)
                    {
                        _architectMenu?.ClearSelection();
                    }
                    _architectMenu?.CloseChoreCouncilPanel();
                }
            };
        }
    }

    /// <summary>Main thread, each frame: moves the hologram to the ground cell below the mouse cursor.</summary>
    private void UpdateBuildingMode()
    {
        _builderCrewPresenter?.UpdateFromStates(_builderCarryBuffers[_builderCarryFrontIndex], _builderCarryCount);
        UpdateColonistCarryPresenter();
        if (_builderCrewReady && !_stockpileBeaconRegistered && _beaconManager != null)
        {
            // [B] shows the beacons: the stockpile is where the builders load their blocks.
            var stock = _constructionStockpile.Position;
            _beaconManager.RegisterOrUpdateBeacon("colony_stockpile", "📦 Colony Stockpile", new Vector3(stock.X, stock.Y + 1.6f, stock.Z), new Color(0.95f, 0.70f, 0.25f));
            _stockpileBeaconRegistered = true;
        }

        if (_blueprintProjector == null || !_blueprintProjector.HasActiveBlueprint || _blueprintCursorLockedForCapture)
        {
            if (_blueprintStructuralTag != null && (!(_blueprintProjector?.HasActiveBlueprint ?? false)))
                _blueprintStructuralTag.Visible = false;
            UpdateUnifiedCommanderHud();
            return;
        }
        if (_cameraController?.Camera == null || _cameraController.Mode != CameraMode.CommanderOrbit)
        {
            UpdateUnifiedCommanderHud();
            return;
        }

        var cam = _cameraController.Camera;
        Vector2 mouse = GetViewport().GetMousePosition();
        var rayOrigin = cam.ProjectRayOrigin(mouse);
        var rayNormal = cam.ProjectRayNormal(mouse);
        var o = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
        var d = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);

        bool sliceActive = _currentSliceY < VoxelSliceCapRenderer.SliceDisabledSentinel;
        if (VoxelRaycast.Cast(_voxelWorld, o, d, maxDistance: 160.0f, out var hit) && (!sliceActive || hit.VoxelY + 1 <= MathF.Floor(_currentSliceY)))
        {
            // The cell above the ground voxel: the foundation layer then sits on the ground, not in it.
            _blueprintProjector.UpdateCursorPosition(new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 1, hit.VoxelZ + 0.5f), _voxelWorld);
        }
        else if (sliceActive && MathF.Abs(rayNormal.Y) > 0.0001f)
        {
            // 3D Z-slice placement plane when slicing caverns/multi-story floors or treehouse tiers.
            float sliceFloorY = MathF.Floor(_currentSliceY);
            float t = (sliceFloorY - rayOrigin.Y) / rayNormal.Y;
            if (t > 0.0f && t < 240.0f)
            {
                Vector3 pt = rayOrigin + rayNormal * t;
                _blueprintProjector.UpdateCursorPosition(new Vector3(MathF.Floor(pt.X) + 0.5f, sliceFloorY, MathF.Floor(pt.Z) + 0.5f), _voxelWorld);
            }
        }

        UpdateBlueprintStructuralHologram();
        UpdateUnifiedCommanderHud();
    }

    /// <summary>
    /// Main thread: unified [V] Commander Mode + building hologram input.
    /// Returns true if the event was used. [Tab] switches DF / Elven / Sky-Island domain;
    /// blueprint mode uses Left-Click / [R] / Right-Click; armed unified tools dispatch on Left-Click.
    /// </summary>
    private bool HandleBuildingModeInput(InputEvent @event)
    {
        if (_cameraController == null || _cameraController.Mode != CameraMode.CommanderOrbit) return false;

        if (@event is InputEventKey tabKey && tabKey.Pressed && !tabKey.Echo && tabKey.Keycode == Key.Tab)
        {
            CycleCommanderDomain();
            GetViewport().SetInputAsHandled();
            return true;
        }

        if (_blueprintProjector != null && _blueprintProjector.HasActiveBlueprint)
        {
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

        if (_activeUnifiedTool != UnifiedDesignationTool.None && @event is InputEventMouseButton umb && umb.Pressed)
        {
            if (umb.ButtonIndex == MouseButton.Right && !Input.IsKeyPressed(Key.Alt))
            {
                SetActiveUnifiedTool(UnifiedDesignationTool.None);
                _lastMiningFeedback = "Unified Commander designation cleared.";
                GetViewport().SetInputAsHandled();
                return true;
            }
            if (umb.ButtonIndex == MouseButton.Left)
            {
                if (TryDispatchUnifiedCommanderClick(umb.Position))
                {
                    GetViewport().SetInputAsHandled();
                    return true;
                }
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

        var layout = BlueprintLayout.Resolve(projector.ActiveBlueprint, projector.RotationSteps);
        var structural = EvaluateBlueprintStructuralIntegrity(layout, origin.X, origin.Y, origin.Z);
        if (!structural.IsSupported)
        {
            _lastMiningFeedback = $"Cannot build here: {structural.StatusText}";
            _constructionStructuralStatus = structural.StatusText;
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
        ProcessElvenCommanderOrders();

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

            var structural = EvaluateBlueprintStructuralIntegrity(layout, pending.OriginX, pending.OriginY, pending.OriginZ);
            _constructionStructuralStatus = structural.StatusText;
            if (!structural.IsSupported)
            {
                _lastMiningFeedback = $"Construction rejected: {structural.StatusText}";
                GD.Print($"[Chimera.Construction] Cantilever rejected: {pending.Blueprint.Id} -> {structural.StatusText}");
                continue;
            }

            var site = BlueprintConstructionSite.Create(_voxelWorld, layout, pending.OriginX, pending.OriginY, pending.OriginZ);
            if (!_constructionLedger.TryAddSite(site))
            {
                _lastMiningFeedback = $"Construction of {pending.Blueprint.DisplayName} rejected: {ColonyConstructionLedger.MaxActiveSites} sites are active. Wait for one to complete.";
            }
            else
            {
                GD.Print($"[Chimera.Construction] Site opened: {pending.Blueprint.Id} at ({pending.OriginX},{pending.OriginY},{pending.OriginZ}) rot {pending.RotationSteps * 90} deg | {site.TotalSteps} steps | {structural.StatusText}");
            }
        }

        while (_pendingStockpileDeposits.TryDequeue(out var deposit))
        {
            _constructionStockpile.Deposit(deposit.Material, deposit.Units);
        }

        StepChoreBarnAndCouncil(microTick);

        bool creative = GameManager.IsCreativeMode;
        if (!_builderCrewReady)
        {
            TryMusterBuilderCrew();
        }

        if (_constructionLedger.ActiveSiteCount == 0)
        {
            if (_constructionRemeshPending)
            {
                _constructionRemeshPending = false;
                RequestRemesh(RemeshWriter.Construction);
            }
            if (_constructionActiveSites != 0)
            {
                _constructionActiveSites = 0;
                _constructionLeadSiteProgress = 1f;
            }

            // With no site, the builders walk back to the stockpile.
            // The builders also remove the scaffolds of complete sites here: remesh the cells that they change.
            if (_builderCrewReady && !creative)
            {
                if (_builderCrew!.StepMicroTick(microTick, _voxelWorld, _constructionLedger, _constructionStockpile, _constructionModifiedScratch) > 0)
                {
                    _constructionRemeshPending = true;
                }
                ApplyQuarryStrikeConsequences();
                PublishBuilderCrewState(microTick);
                StepScaffoldProofOnWorker();
            }
            return;
        }

        int completedBefore = _constructionLedger.CompletedSiteCount;
        int changed;
        if (creative)
        {
            // Creative mode: the site assembles itself, one voxel per tick, with no materials.
            changed = _constructionLedger.StepAssembly(_voxelWorld, stepsPerSite: 1, _constructionModifiedScratch);
        }
        else if (_builderCrewReady)
        {
            changed = _builderCrew!.StepMicroTick(microTick, _voxelWorld, _constructionLedger, _constructionStockpile, _constructionModifiedScratch);
            ApplyQuarryStrikeConsequences();
            PublishBuilderCrewState(microTick);
            StepScaffoldProofOnWorker();
        }
        else
        {
            changed = 0; // The stockpile chunk is not loaded yet: the crew is not mustered.
        }
        if (changed > 0)
        {
            _constructionRemeshPending = true;
            int reported = Math.Min(changed, _constructionModifiedScratch.Length);
            for (int i = 0; i < reported; i++)
            {
                ref readonly var step = ref _constructionModifiedScratch[i];
                if (step.Action != BlueprintBuildAction.ClearToAir)
                {
                    if (_hydrologyEngine != null)
                    {
                        SubterraneanHydrologyCoupler.NotifySolidVoxelPlaced(_hydrologyEngine, step.X, step.Y, step.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                    }
                    OnSolidVoxelPlacedPressurizedHydrology(step.X, step.Y, step.Z, step.Material);
                    if (step.Action == BlueprintBuildAction.PlaceSolid && !step.IsFoundationPlinth &&
                        !DfStructuralIntegrityScanner.CheckStructuralIntegrity(_voxelWorld, step.X, step.Y, step.Z, out int distToPillar, out float maxSpan, maxSearchRadius: 8))
                    {
                        _constructionStructuralStatus = $"⚠ Real-time cantilever stress at ({step.X},{step.Y},{step.Z}): {(distToPillar == int.MaxValue ? "floating" : $"{distToPillar}m")} > {maxSpan:F1}m";
                        if (distToPillar == int.MaxValue)
                        {
                            DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, step.X, step.Y, step.Z, _quarryCaveInScratch.AsSpan());
                            _lastMiningFeedback = _constructionStructuralStatus;
                        }
                    }
                }
            }
        }

        if (_constructionRemeshPending && (microTick % ConstructionRemeshIntervalTicks == 0 || _constructionLedger.ActiveSiteCount == 0))
        {
            _constructionRemeshPending = false;
            RequestRemesh(RemeshWriter.Construction);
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
        else if (lead != null && microTick % HudStatusIntervalTicks == 0)
        {
            // Refresh the HUD text two times each second only: the worker tick must not build a string each tick.
            _constructionHudStatus = $"{_constructionLedger.ActiveSiteCount} active | {lead.Layout.Blueprint.DisplayName} {lead.CompletedSteps}/{lead.TotalSteps} steps | {_constructionStructuralStatus}";
        }
    }

    private const ulong HudStatusIntervalTicks = 30;

    /// <summary>
    /// Simulation worker: puts the builders at the colony stockpile when its ground chunk is loaded.
    /// The stockpile is at the ore stockpile landmark of <see cref="Chimera.Core.Logistics.ColonistLogisticsEngine"/>
    /// (derived from the shelter position). The first stock is one bill of materials for each catalog blueprint.
    /// </summary>
    private void TryMusterBuilderCrew()
    {
        if (_colonistLogistics == null || _stratigraphy == null || _heroBackpack == null) return;

        var (sx, surfaceY, sz) = ResolveColonyStockpileCell();
        if (!_voxelWorld.GetVoxel(sx, surfaceY, sz).IsSolid) return; // chunk not loaded (or the surface was mined): try again

        // The landmark can be under water (TEST SEED: a pond 2 blocks deep). No builder can walk to the bottom of a pond,
        // so the stockpile goes to the nearest dry ground cell (slider 877).
        int dryRadius = BuilderCrewSettings.Default.StockpileDrySearchRadiusVoxels;
        if (BlueprintBuilderCrew.TryFindDryStockpileFeet(_voxelWorld, sx, sz, dryRadius, _stratigraphy.GetSurfaceElevation, out var dryFeet))
        {
            _constructionStockpile.Position = dryFeet;
            if ((int)MathF.Floor(dryFeet.X) != sx || (int)MathF.Floor(dryFeet.Z) != sz)
            {
                GD.Print($"[Chimera.Construction] Stockpile landmark ({sx}, {surfaceY + 1}, {sz}) is under water: the stockpile is on dry ground at ({dryFeet.X - 0.5f:F0}, {dryFeet.Y:F0}, {dryFeet.Z - 0.5f:F0}).");
            }
        }
        else
        {
            _constructionStockpile.Position = new SVector3(sx + 0.5f, surfaceY + 1.0f, sz + 0.5f);
            GD.PrintErr($"[Chimera.Construction] No dry ground within {dryRadius} blocks of the stockpile landmark ({sx}, {surfaceY + 1}, {sz}): the builders cannot walk to the stockpile. Raise slider BuilderStockpileDrySearchRadius.");
        }
        foreach (var blueprint in BlueprintCatalog.AllBlueprints)
        {
            _constructionStockpile.DepositBillOfMaterials(BlueprintLayout.Resolve(blueprint));
        }

        // A builder carries the same pack as the Hero: the load limit is the backpack weight limit.
        _builderCrew = new BlueprintBuilderCrew(BlueprintBuilderCrew.MaxBuilders, FirstBuilderEntityId, _heroBackpack.MaxWeightCapacityKg, BuilderTunicColorRgb);
        _builderCrew.Muster(_voxelWorld, _constructionStockpile.Position);
        _builderCrewReady = true;
        GD.Print($"[Chimera.Construction] Builder crew mustered: {_builderCrew.BuilderCount} builders at the stockpile ({_constructionStockpile.Position.X - 0.5f:F0}, {_constructionStockpile.Position.Y:F0}, {_constructionStockpile.Position.Z - 0.5f:F0}), {_constructionStockpile.TotalUnits} block units in stock, carry limit {_heroBackpack.MaxWeightCapacityKg:F0} kg.");
    }

    /// <summary>
    /// The ground cell of the colony stockpile: the ore stockpile landmark of the logistics engine (derived from the
    /// shelter position) on the seed surface. The stockpile feet position is one block above it.
    /// </summary>
    private (int X, int SurfaceY, int Z) ResolveColonyStockpileCell()
    {
        var landmark = _colonistLogistics.OreStockpilePos;
        int sx = (int)MathF.Floor(landmark.X);
        int sz = (int)MathF.Floor(landmark.Z);
        return (sx, _stratigraphy.GetSurfaceElevation(sx, sz), sz);
    }

    private readonly StrikeRemovalEvent[] _quarryStrikeScratch = new StrikeRemovalEvent[BlueprintBuilderCrew.MaxStrikeRemovals];
    private readonly Chimera.Core.Macro.Geology.DfCaveInEvent[] _quarryCaveInScratch = new Chimera.Core.Macro.Geology.DfCaveInEvent[32]; // same capacity as the worker loop

    /// <summary>
    /// Simulation worker: a voxel that a quarrier struck out has the same consequences as a Hero strike (the calls of the
    /// mine edit in the worker loop): hydrology breach, cave-in scan, talus avalanche, debris, sound, cracks, ceiling check.
    /// </summary>
    private void ApplyQuarryStrikeConsequences()
    {
        int count = _builderCrew!.DrainStrikeRemovals(_quarryStrikeScratch);
        for (int i = 0; i < count; i++)
        {
            var e = _quarryStrikeScratch[i];
            _needsRemesh = true;
            _microBrickPool.RemoveBrick(e.X, e.Y, e.Z);
            var cellCenter = new SVector3(e.X + 0.5f, e.Y + 0.5f, e.Z + 0.5f);
            _detonateEngine.EmitTerrainMicroDebris(cellCenter, new SVector3(0f, 1.8f, 0f), e.Material, 16);
            _detonateEngine.WakeDebrisNear(cellCenter, 2.5f);
            bool breachedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifyVoxelMined(_hydrologyEngine, e.X, e.Y, e.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
            bool breachedPressurized = OnVoxelMinedPressurizedHydrology(e.X, e.Y, e.Z, _currentSimMicroTick, out float pressHeadKPa);
            bool breachedLocal = SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, e.X, e.Y, e.Z, out float breachKPa);
            breachKPa = MathF.Max(breachKPa, pressHeadKPa);
            int caveIns = Chimera.Core.Macro.Geology.DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, e.X, e.Y, e.Z, _quarryCaveInScratch.AsSpan());
            TriggerGranularAvalancheFromMining(e.X, e.Y, e.Z, e.Material);
            NotifyElvesOfBrokenVoxel(e.X, e.Y, e.Z);
            TriggerVolumetricAcousticImpulse(e.X, e.Y, e.Z, e.Material);
            var pick = Chimera.Core.Macro.Materials.StrikerGeometry.CreatePickaxe();
            TriggerStructuralCrackPropagation(e.X, e.Y, e.Z, in pick);
            EvaluateCantileverCeilingSafety(e.X, e.Y, e.Z);
            GD.Print($"[Chimera.Construction] Quarrier struck out {e.Material} at ({e.X},{e.Y},{e.Z}) | breach {(breachedHydrology || breachedPressurized || breachedLocal ? $"YES {breachKPa:F1} kPa" : "no")} | cave-ins {caveIns}");
        }
    }

    /// <summary>Simulation worker: copies the carried-block states into the back buffer and swaps the buffers.</summary>
    private void PublishBuilderCrewState(ulong microTick)
    {
        var crew = _builderCrew!;
        int back = _builderCarryFrontIndex ^ 1;
        _builderCarryCount = crew.ProjectCarryStates(_builderCarryBuffers[back]);
        _builderCarryFrontIndex = back;

        if (microTick % HudStatusIntervalTicks == 0)
        {
            int hauling = crew.CountActivity(BuilderActivity.Loading) + crew.CountActivity(BuilderActivity.HaulingToSite);
            int placing = crew.CountActivity(BuilderActivity.Placing);
            int returning = crew.CountActivity(BuilderActivity.ReturningToStockpile);
            var site = crew.GetSiteStatus(_constructionLedger.GetActiveSite(0), _constructionStockpile);
            string missing = string.Empty;
            if (_constructionLedger.ActiveSiteCount > 0)
            {
                for (int i = 0; i < site.MissingLines.Count; i++)
                {
                    var line = site.MissingLines[i];
                    missing += (i == 0 ? " | missing " : ", ") + $"{line.Units} {line.Material}";
                }
            }
            string reason = site.Reason switch
            {
                BuildWaitReason.MissingMaterial => $" | WAITING FOR {site.ReasonMaterial} ({site.QuarriersAtWork} quarrying; /stockpile add {site.ReasonMaterial} <units>)",
                BuildWaitReason.NoSourceInRange => $" | WAITING FOR {site.ReasonMaterial}: none in range (/stockpile add {site.ReasonMaterial} <units>)",
                BuildWaitReason.ScaffoldsOff => " | WAITING: next layer out of reach, scaffolds are off",
                BuildWaitReason.NoRoomForScaffold => " | WAITING: next layer out of reach, no room for a scaffold",
                BuildWaitReason.NoBuilderFree => " | WAITING: no builder is free",
                _ => string.Empty
            };
            string siteLine = site.TotalSteps > 0 ? $" | site {site.BuiltSteps}/{site.TotalSteps}" : string.Empty;
            _builderCrewHudStatus = $"Builders: {hauling} hauling, {placing} placing, {returning} returning, {crew.QuarriersAtWork} quarrying, {crew.CountActivity(BuilderActivity.Idle)} idle ({site.DisabledBuilders} off duty) | placed {crew.UnitsPlaced} blocks in {crew.TripsCompleted} trips ({crew.TripsAbandoned} abandoned){siteLine} | scaffold {site.ScaffoldVoxelsUp} up | stock {_constructionStockpile.TotalUnits} units{missing}{reason}";

            // "None in range" goes to the chat once for each material, not on each retry.
            if (crew.NoSourceReports != _builderNoSourceReportsSeen)
            {
                _builderNoSourceReportsSeen = crew.NoSourceReports;
                _commandChat?.AddLogMessage($"[color=#ffb74d]Builders: waiting for {crew.NoSourceMaterial}: none in range of the stockpile.[/color]");
            }
        }
    }

    /// <summary>Simulation worker: writes the builder pawns into the last slots of the pawn snapshot buffer.</summary>
    private void ProjectBuilderCrewPawns(Core.Presentation.PawnRenderState[] pawns)
    {
        if (!_builderCrewReady) return;
        _builderCrew!.ProjectRenderStates(pawns, pawns.Length - BlueprintBuilderCrew.MaxBuilders, out _);
        OverrideCompanionPawns(pawns);
    }

    /// <summary>Simulation worker: a mined block that does not fit in the Hero backpack goes to the colony stockpile.</summary>
    private void DepositMinedOverflowToStockpile(MaterialId minedMaterial)
    {
        _constructionStockpile.Deposit(minedMaterial, 1);
        _lastMiningFeedback = $"Fractured {minedMaterial}! Backpack full -> colony stockpile ({_constructionStockpile.GetUnits(minedMaterial)} units)";
    }

    /// <summary>Command Chat: <c>/stockpile</c>, <c>/stockpile add &lt;material&gt; &lt;units&gt;</c>, <c>/stockpile kit &lt;blueprint id&gt;</c>.</summary>
    private void HandleStockpileCommand(string[] parts)
    {
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "list";
        switch (sub)
        {
            case "add" when parts.Length >= 4:
                if (!MaterialRegistry.TryGetIdByName(parts[2], out var material) && !Enum.TryParse(parts[2], ignoreCase: true, out material))
                {
                    _commandChat?.AddLogMessage($"[color=#ef5350]Unknown material '{parts[2]}'. Example: /stockpile add RockGranite 50[/color]");
                    break;
                }
                if (!int.TryParse(parts[3], out int units) || units <= 0)
                {
                    _commandChat?.AddLogMessage("[color=#ef5350]Units must be a whole number more than 0.[/color]");
                    break;
                }
                _pendingStockpileDeposits.Enqueue(new BlueprintMaterialRequirement(material, units));
                _commandChat?.AddLogMessage($"[color=#00e676]Stockpile: +{units} {material}.[/color]");
                break;

            case "kit" when parts.Length >= 3:
                if (BlueprintCatalog.Get(parts[2].ToLowerInvariant()) is not { } kitBlueprint)
                {
                    _commandChat?.AddLogMessage($"[color=#ef5350]Unknown blueprint '{parts[2]}'. Use /blueprint list.[/color]");
                    break;
                }
                int kitUnits = 0;
                foreach (var cell in BlueprintLayout.Resolve(kitBlueprint).Cells)
                {
                    if (cell.Action == BlueprintBuildAction.ClearToAir) continue;
                    _pendingStockpileDeposits.Enqueue(new BlueprintMaterialRequirement(cell.Material, 1));
                    kitUnits++;
                }
                _commandChat?.AddLogMessage($"[color=#00e676]Stockpile: +{kitUnits} units (materials for one {kitBlueprint.DisplayName}).[/color]");
                break;

            default:
                Span<BlueprintMaterialRequirement> lines = stackalloc BlueprintMaterialRequirement[32];
                int count = _constructionStockpile.CopyStock(lines);
                var pos = _constructionStockpile.Position;
                _commandChat?.AddLogMessage($"[color=#4fc3f7]📦 Colony stockpile[/color] at ({pos.X:F0}, {pos.Y:F0}, {pos.Z:F0}): {_constructionStockpile.TotalUnits} block units{(GameManager.IsCreativeMode ? " (Creative: materials are not necessary)" : string.Empty)}");
                for (int i = 0; i < count; i++)
                {
                    _commandChat?.AddLogMessage($"  [color=#b0bec5]{lines[i].Material}[/color]: {lines[i].Units}");
                }
                _commandChat?.AddLogMessage($"  {_builderCrewHudStatus}");
                _commandChat?.AddLogMessage("  Add stock: [b]/stockpile add <material> <units>[/b] or [b]/stockpile kit <blueprint id>[/b]");
                break;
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
                _commandChat?.AddLogMessage($"  {_builderCrewHudStatus}");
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
    /// <c>--capture-building-mode-proof</c> (Creative self-assembly) and <c>--capture-builder-crew-proof</c>
    /// (builders carry the blocks): selects a blueprint, shows the hologram, places it, and captures the
    /// hologram, the site in work, and the complete structure. Stages advance on construction progress, not on a
    /// fixed frame count, because the build runs on the simulation worker.
    /// </summary>
    private void ProcessMainWorldBuildingModeProofCapture()
    {
        _buildingProofFrames++;
        if (_buildingProofStartMs == 0) _buildingProofStartMs = Time.GetTicksMsec();
        // Wall-clock limit: 4 minutes for the self-assembly proof, 12 minutes for the builder crew proof.
        ulong limitMs = (_autoCaptureBuilderCrewProof ? 12UL : 4UL) * 60_000UL;
        if (Time.GetTicksMsec() - _buildingProofStartMs > limitMs)
        {
            GD.PrintErr($"[MainWorld] Building Mode proof capture timed out at stage {_buildingProofStage} (wallMs={Time.GetTicksMsec()}, paused={_isPaused}, simTick={_currentSimMicroTick}, queued={_pendingBlueprintPlacements.Count}, active={_constructionActiveSites}, progress={_constructionLeadSiteProgress:F2}, simFaulted={_simTask?.IsFaulted}, simError={_simTask?.Exception?.InnerException?.Message}) | {_builderCrewHudStatus}");
            SafeQuitAutomatedCapture("[MainWorld] Automated Commander Building Mode proof capture stopped (timeout). Quitting.");
            return;
        }

        var projector = _blueprintProjector;
        if (projector == null || _cameraController == null || _architectMenu == null) return;

        switch (_buildingProofStage)
        {
            case 0: // Let the world load and the first meshes upload.
                if (_buildingProofFrames < 60) return;
                if (_autoCaptureBuilderCrewProof && !_builderCrewReady) return; // the crew musters when the stockpile chunk is loaded

                var blueprint = BlueprintCatalog.Get(_autoCaptureBuilderCrewProof ? "dwarven_bunker_shelter" : "dwarven_vaulted_dining_hall")!;
                var layout = BlueprintLayout.Resolve(blueprint);
                if (_buildingProofSettleFrames == 0)
                {
                    // Crew proof: a site near the stockpile, so that the haul is in the camera view.
                    var stock = _constructionStockpile.Position;
                    Vector3 searchCenter = _autoCaptureBuilderCrewProof ? new Vector3(stock.X, stock.Y, stock.Z) : _shelterCenterPos;
                    if (!TryFindBlueprintSiteNear(layout, searchCenter, out _buildingProofOrigin))
                    {
                        GD.PrintErr("[MainWorld] Building Mode proof: no valid site near the shelter.");
                        SafeQuitAutomatedCapture("[MainWorld] Automated Commander Building Mode proof capture stopped (no site). Quitting.");
                        return;
                    }

                    var siteCenter = new Vector3(_buildingProofOrigin.X + layout.DimX * 0.5f, _buildingProofOrigin.Y + layout.DimY * 0.4f, _buildingProofOrigin.Z + layout.DimZ * 0.5f);
                    float span = Math.Max(layout.DimX, layout.DimZ);
                    _cameraController.SetCommanderOrbitView(siteCenter, distance: span * 2.4f);
                    // A low three-quarter view shows the walls and the door; the orbit view above sets the streaming centre.
                    if (_autoCaptureBuilderCrewProof)
                    {
                        // Look from the far side of the site back to the stockpile: the builders walk into the view.
                        var away = new Vector3(siteCenter.X - stock.X, 0f, siteCenter.Z - stock.Z).Normalized();
                        var side = new Vector3(-away.Z, 0f, away.X);
                        _cameraController.SetExplicitCameraView(siteCenter + (away * span * 1.7f) + (side * span * 1.1f) + new Vector3(0f, span * 1.2f, 0f), siteCenter - (away * span * 0.6f));
                    }
                    else
                    {
                        _cameraController.SetExplicitCameraView(siteCenter + new Vector3(span * 0.95f, span * 0.6f, span * 1.25f), siteCenter);
                    }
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
                if (!_autoCaptureBuilderCrewProof) SaveBuildingModeProofScreenshot("screenshot_1_blueprint_hologram.png");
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
                if (_autoCaptureBuilderCrewProof && !_buildingProofHaulShotSaved && _constructionCompletedSites == 0)
                {
                    // First shot: some blocks are in place and one builder or more carries a block.
                    if (_constructionLeadSiteProgress < 0.12f || (_builderCrewPresenter?.VisibleBlockCount ?? 0) == 0) return;
                    SaveBuildingModeProofScreenshot("screenshot_4_builders_haul_blocks.png");
                    _buildingProofHaulShotSaved = true;
                    return;
                }
                if (_constructionCompletedSites == 0 && _constructionLeadSiteProgress < 0.5f) return;
                if (_constructionCompletedSites == 0)
                {
                    SaveBuildingModeProofScreenshot(_autoCaptureBuilderCrewProof ? "screenshot_5_builders_at_work.png" : "screenshot_2_construction_in_work.png");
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
                SaveBuildingModeProofScreenshot(_autoCaptureBuilderCrewProof ? "screenshot_6_built_by_builders.png" : "screenshot_3_structure_complete.png");
                GD.Print($"[MainWorld] Building Mode proof: {_constructionHudStatus} | {_builderCrewHudStatus}");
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

    /// <summary>
    /// Simulation worker, 60 Hz: steps <see cref="ChoreBarnCouncilBoard"/>, processes queued UI commands,
    /// syncs companion somatic state from <see cref="PledgedCompanionRoster"/>, and publishes lock-free UI snapshots.
    /// </summary>
    private void StepChoreBarnAndCouncil(ulong microTick)
    {
        _choreBarnBoard ??= new ChoreBarnCouncilBoard(_colonyRegistry, _colonistLogistics);
        var board = _choreBarnBoard;
        var roster = _companionRoster;

        if (roster != null)
        {
            int count = Math.Min(ChoreBarnCouncilBoard.CompanionCount, roster.Count);
            for (int i = 0; i < count; i++)
            {
                var needs = roster.GetNeeds(i);
                float morale = Math.Clamp((needs.FoodSaturation + needs.RestEnergy + needs.JoyLevel) / 3.0f, 0.0f, 1.0f);
                float fatigue = Math.Clamp(1.0f - needs.RestEnergy, 0.0f, 1.0f);
                board.SyncCompanionSomatic((byte)i, morale, fatigue);
            }
        }

        bool stateChanged = false;
        while (_pendingChoreCouncilCommands.TryDequeue(out var cmd))
        {
            stateChanged = true;
            switch (cmd.Kind)
            {
                case ChoreCouncilCommandKind.AssignChore:
                    board.AssignCompanion(cmd.TargetId, cmd.CompanionSlot, microTick);
                    _designationOverlayDirty = true;
                    break;

                case ChoreCouncilCommandKind.UnassignChore:
                    board.UnassignCompanion(cmd.TargetId);
                    _designationOverlayDirty = true;
                    break;

                case ChoreCouncilCommandKind.PrioritizeChore:
                    board.PrioritizeChore(cmd.TargetId, cmd.IntArg);
                    break;

                case ChoreCouncilCommandKind.SetChoreStatus:
                    board.SetChoreStatus(cmd.TargetId, cmd.StatusArg, cmd.StatusArg == ChoreStatus.Done ? 1.0f : 0.5f, microTick);
                    _designationOverlayDirty = true;
                    break;

                case ChoreCouncilCommandKind.EnqueueDefaultChore:
                {
                    int bx = (int)MathF.Floor(_shelterCenterPos.X) + ((board.ActiveChoreCount % 7) - 3) * 2;
                    int bz = (int)MathF.Floor(_shelterCenterPos.Z) + ((board.ActiveChoreCount / 7) - 1) * 2;
                    int by = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(bx, bz) + 1 : 60;
                    var cat = ChoreBarnCouncilBoard.DefaultCategoryForSlot(cmd.CompanionSlot);
                    var job = cat switch
                    {
                        ChoreCategory.ConstructStructure => PawnJobKind.ConstructStructure,
                        ChoreCategory.HaulToStockpile => PawnJobKind.HaulToStockpile,
                        ChoreCategory.HarvestCrop => PawnJobKind.HarvestCrop,
                        _ => PawnJobKind.MineVoxel
                    };
                    var order = new ArchitectDesignationOrder(job, bx, by, bz, job == PawnJobKind.ConstructStructure ? MaterialId.RockGranite : MaterialId.None);
                    board.EnqueueChore(in order, cat, out _, cmd.CompanionSlot, microTick);
                    _designationOverlayDirty = true;
                    break;
                }

                case ChoreCouncilCommandKind.SummonCouncil:
                    board.SummonCouncil(microTick);
                    if (board.GetTelemetry().PendingDecisionCount == 0)
                    {
                        int sx = (int)MathF.Floor(_shelterCenterPos.X);
                        int sy = (int)MathF.Floor(_shelterCenterPos.Y);
                        int sz = (int)MathF.Floor(_shelterCenterPos.Z);
                        board.QueueDecision(CouncilDecisionKind.ReallocateFoodRations, 3, false, sx, sy, sz, microTick, out _);
                        board.QueueDecision(CouncilDecisionKind.ApproveMassExcavation, 1, true, sx + 8, sy - 4, sz - 6, microTick, out _);
                    }
                    _lastMiningFeedback = "Town Hall Council summoned: 7 companions taking seats for briefing.";
                    break;

                case ChoreCouncilCommandKind.SeatAllAndBrief:
                    board.SeatAllReadyCompanions(microTick);
                    break;

                case ChoreCouncilCommandKind.AdjournCouncil:
                    board.AdjournCouncil(microTick);
                    _lastMiningFeedback = "Town Hall Council adjourned.";
                    break;

                case ChoreCouncilCommandKind.ApproveDecision:
                    if (board.ApproveDecision(cmd.TargetId, microTick))
                    {
                        _lastMiningFeedback = $"Council Decision #{cmd.TargetId} APPROVED and executed by Commander.";
                        GD.Print($"[MainWorld] {_lastMiningFeedback}");
                    }
                    break;

                case ChoreCouncilCommandKind.RejectDecision:
                    if (board.RejectDecision(cmd.TargetId, microTick))
                    {
                        _lastMiningFeedback = $"Council Decision #{cmd.TargetId} REJECTED by Commander.";
                        GD.Print($"[MainWorld] {_lastMiningFeedback}");
                    }
                    break;

                case ChoreCouncilCommandKind.SeedProofScenario:
                {
                    int sx = (int)MathF.Floor(_shelterCenterPos.X);
                    int sz = (int)MathF.Floor(_shelterCenterPos.Z);
                    int sy = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(sx, sz) + 1 : 60;

                    var o0 = ArchitectDesignationOrder.CreateConstructStructure(sx + 2, sy, sz + 2, MaterialId.RockGranite);
                    var o1 = ArchitectDesignationOrder.CreateMineVoxel(sx + 4, sy - 1, sz - 2);
                    var o2 = ArchitectDesignationOrder.CreateHaulToStockpile(sx - 2, sy, sz + 3, MaterialId.RockLimestone);
                    var o3 = ArchitectDesignationOrder.CreateHarvestCrop(sx - 4, sy, sz - 3);
                    var o4 = ArchitectDesignationOrder.CreateSmoothRock(sx + 6, sy, sz + 1);

                    board.EnqueueChore(in o0, ChoreCategory.ConstructStructure, out _, 0, microTick);
                    board.EnqueueChore(in o1, ChoreCategory.MineVoxel, out uint mineId, 1, microTick);
                    board.EnqueueChore(in o2, ChoreCategory.HaulToStockpile, out _, 2, microTick);
                    board.EnqueueChore(in o3, ChoreCategory.HarvestCrop, out _, 3, microTick);
                    board.EnqueueChore(in o4, ChoreCategory.SmoothRock, out _, ChoreBarnCouncilBoard.UnassignedSlot, microTick);
                    board.SetChoreStatus(mineId, ChoreStatus.Working, 0.45f, microTick);

                    board.SeatAllReadyCompanions(microTick);
                    board.QueueDecision(CouncilDecisionKind.ApproveMassExcavation, 1, isDestructiveOrExternal: true, sx + 12, sy - 6, sz - 8, microTick, out _);
                    board.QueueDecision(CouncilDecisionKind.ReallocateFoodRations, 3, isDestructiveOrExternal: false, sx, sy, sz, microTick, out _);
                    _designationOverlayDirty = true;
                    break;
                }
            }
        }

        board.StepMicroTick(microTick);

        if (stateChanged || microTick % HudStatusIntervalTicks == 0)
        {
            int back = _choreCouncilFrontIndex ^ 1;
            int choreCount = board.CopyChores(_choreSnapshotBuffers[back]);
            board.CopyCompanionSlots(_companionSlotSnapshotBuffers[back]);
            int decCount = board.CopyDecisions(_decisionSnapshotBuffers[back]);
            _choreTelemetrySnapshots[back] = board.GetTelemetry();

            for (int i = 0; i < ChoreBarnCouncilBoard.CompanionCount; i++)
            {
                string nextName = roster != null && i < roster.Count ? roster.GetName(i) : $"Companion #{i + 1}";
                if (!string.Equals(_companionNameSnapshotBuffers[back][i], nextName, StringComparison.Ordinal))
                {
                    _companionNameSnapshotBuffers[back][i] = nextName;
                }
                _companionOathSnapshotBuffers[back][i] = roster != null && i < roster.Count
                    ? roster.GetOath(i)
                    : CompanionOathState.Pledged;
            }

            _choreSnapshotCount = choreCount;
            _decisionSnapshotCount = decCount;
            _choreCouncilFrontIndex = back;
            Interlocked.Increment(ref _choreCouncilStateVersion);
        }
    }

    private void SyncChoreCouncilHud()
    {
        if (_architectMenu == null || !_architectMenu.IsChoreCouncilOpen) return;
        int front = _choreCouncilFrontIndex;
        long version = Interlocked.Read(ref _choreCouncilStateVersion);
        _architectMenu.UpdateChoreCouncilState(
            version,
            in _choreTelemetrySnapshots[front],
            _companionSlotSnapshotBuffers[front],
            _companionNameSnapshotBuffers[front],
            _companionOathSnapshotBuffers[front],
            _choreSnapshotBuffers[front].AsSpan(0, Math.Min(_choreSnapshotCount, _choreSnapshotBuffers[front].Length)),
            _decisionSnapshotBuffers[front].AsSpan(0, Math.Min(_decisionSnapshotCount, _decisionSnapshotBuffers[front].Length)));
    }

    // --- DfStructuralIntegrityScanner Hologram Evaluation & Unified [V] Commander Dock ---

    private void UpdateBlueprintStructuralHologram()
    {
        if (_blueprintProjector?.ActiveBlueprint == null || _blueprintStructuralTag == null) return;
        var bp = _blueprintProjector.ActiveBlueprint;
        var origin = _blueprintProjector.CurrentOriginVoxel;
        int rot = _blueprintProjector.RotationSteps;
        if (!ReferenceEquals(bp, _cachedStructuralBlueprint) || origin != _cachedStructuralOrigin || rot != _cachedStructuralRot)
        {
            _cachedStructuralBlueprint = bp;
            _cachedStructuralOrigin = origin;
            _cachedStructuralRot = rot;
            _cachedStructuralReport = EvaluateBlueprintStructuralIntegrity(BlueprintLayout.Resolve(bp, rot), origin.X, origin.Y, origin.Z);
            _constructionStructuralStatus = _cachedStructuralReport.StatusText;
        }
        var (dimX, dimY, dimZ) = bp.GetRotatedDimensions(rot);
        _blueprintStructuralTag.Position = new Vector3(dimX * 0.5f, dimY + 4.0f, dimZ * 0.5f);
        _blueprintStructuralTag.Text = _cachedStructuralReport.StatusText;
        _blueprintStructuralTag.Modulate = _cachedStructuralReport.IsSupported ? new Color(0.35f, 0.95f, 0.72f) : new Color(1.0f, 0.42f, 0.32f);
        _blueprintStructuralTag.Visible = true;
    }

    private BlueprintStructuralReport EvaluateBlueprintStructuralIntegrity(BlueprintLayout layout, int originX, int originY, int originZ)
    {
        if (_voxelWorld == null) return new BlueprintStructuralReport(true, 0, 0, 4.0f, "DF Structural: world pending");
        var cells = layout.Cells;
        var solidSet = new System.Collections.Generic.HashSet<(int X, int Y, int Z)>(cells.Length);
        var supportedSet = new System.Collections.Generic.HashSet<(int X, int Y, int Z)>(cells.Length);
        for (int i = 0; i < cells.Length; i++)
            if (cells[i].Action == BlueprintBuildAction.PlaceSolid) solidSet.Add((originX + cells[i].RelX, originY + cells[i].RelY, originZ + cells[i].RelZ));
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i].Action != BlueprintBuildAction.PlaceSolid) continue;
            int wx = originX + cells[i].RelX, wy = originY + cells[i].RelY, wz = originZ + cells[i].RelZ;
            if (!solidSet.Contains((wx, wy - 1, wz)) && DfStructuralIntegrityScanner.IsColumnGrounded(_voxelWorld, wx, wy - 1, wz)) supportedSet.Add((wx, wy, wz));
        }
        bool progressed = true;
        while (progressed)
        {
            progressed = false;
            foreach (var pos in solidSet)
                if (!supportedSet.Contains(pos) && supportedSet.Contains((pos.X, pos.Y - 1, pos.Z))) { supportedSet.Add(pos); progressed = true; }
        }
        int unsupported = 0, maxOverhang = 0;
        float minSpanLimit = float.MaxValue;
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i].Action != BlueprintBuildAction.PlaceSolid) continue;
            int wx = originX + cells[i].RelX, wy = originY + cells[i].RelY, wz = originZ + cells[i].RelZ;
            if (supportedSet.Contains((wx, wy, wz))) continue;
            float maxSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(cells[i].Material);
            minSpanLimit = MathF.Min(minSpanLimit, maxSpan);
            int bestDist = int.MaxValue;
            foreach (var sup in supportedSet) bestDist = Math.Min(bestDist, Math.Abs(sup.X - wx) + Math.Abs(sup.Y - wy) + Math.Abs(sup.Z - wz));
            if (bestDist == int.MaxValue && DfStructuralIntegrityScanner.CheckStructuralIntegrity(_voxelWorld, wx, wy - 1, wz, out int wDist, out float wSpan, 8))
            {
                bestDist = wDist + 1;
                maxSpan = MathF.Min(maxSpan, wSpan);
            }
            maxOverhang = Math.Max(maxOverhang, bestDist == int.MaxValue ? 99 : bestDist);
            if (bestDist == int.MaxValue) { unsupported++; continue; }
            var tensor = MaterialRegistry.GetProperties(cells[i].Material).ToDfMaterialTensor();
            if (DfStructuralIntegrityScanner.EvaluateCeilingSupport(in tensor, wx, wy, wz, bestDist).TriggeredCollapse || bestDist > maxSpan) unsupported++;
        }
        float spanDisplay = minSpanLimit == float.MaxValue ? 3.5f : minSpanLimit;
        string text = unsupported == 0
            ? $"✔ DF Structural: SUPPORTED (max cantilever {maxOverhang}/{spanDisplay:F1}m)"
            : $"⚠ CANTILEVER WARNING: {unsupported} unsupported cell(s) (span {maxOverhang}m > {spanDisplay:F1}m — brace/pillar needed)";
        return new BlueprintStructuralReport(unsupported == 0, unsupported, maxOverhang, spanDisplay, text);
    }

    private void BuildUnifiedCommanderDock()
    {
        var panel = new PanelContainer { Name = "UnifiedCommanderDock", AnchorTop = 1.0f, AnchorBottom = 1.0f, OffsetLeft = 16, OffsetRight = 660, OffsetTop = -176, OffsetBottom = -16, Visible = false };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.07f, 0.08f, 0.10f, 0.90f), BorderColor = new Color(0.24f, 0.30f, 0.38f), BorderWidthTop = 1, BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8 });
        AddChild(panel);
        _unifiedCommanderPanel = panel;
        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 6);
        panel.AddChild(vbox);

        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(headerRow);
        _unifiedDomainButtons = new Button[3];
        string[] domainLabels = { "⛏ DF Fortress", "🌲 Elven Treehouse", "⛵ Crimson Sky" };
        for (int i = 0; i < 3; i++)
        {
            var dom = (CommanderDomain)i;
            _unifiedDomainButtons[i] = AddDockButton(headerRow, domainLabels[i], () => SetCommanderDomain(dom));
        }
        AddDockButton(headerRow, "🎯 Focus", FocusActiveCommanderDomain);
        _unifiedCommanderSliceLabel = new Label { Text = "Slice: Uncapped" };
        headerRow.AddChild(_unifiedCommanderSliceLabel);
        AddDockButton(headerRow, "Q -1m", () => StepUnifiedZSlice(-1.0f));
        AddDockButton(headerRow, "E +1m", () => StepUnifiedZSlice(1.0f));
        AddDockButton(headerRow, "Uncap", () => StepUnifiedZSlice(0.0f, uncap: true));

        _unifiedToolRow = new HBoxContainer();
        _unifiedToolRow.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(_unifiedToolRow);
        _unifiedCommanderDomainLabel = new Label { Text = "Unified [V] Commander ([Tab] Switch Domain)" };
        vbox.AddChild(_unifiedCommanderDomainLabel);
        _unifiedCommanderStatusLabel = new Label { Text = string.Empty, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        vbox.AddChild(_unifiedCommanderStatusLabel);
        SetCommanderDomain(CommanderDomain.DwarvenFortress);
    }

    private static Button AddDockButton(Control parent, string text, Action onPress)
    {
        var btn = new Button { Text = text };
        btn.Pressed += onPress;
        parent.AddChild(btn);
        return btn;
    }

    private void CycleCommanderDomain()
    {
        var next = (CommanderDomain)(((int)_activeCommanderDomain + 1) % 3);
        SetCommanderDomain(next);
        _lastMiningFeedback = $"[V] Commander Domain: {next} ([Tab] to cycle)";
    }

    private void SetCommanderDomain(CommanderDomain domain)
    {
        _activeCommanderDomain = domain;
        SetActiveUnifiedTool(UnifiedDesignationTool.None);
        if (_unifiedToolRow != null)
        {
            foreach (Node child in _unifiedToolRow.GetChildren()) child.QueueFree();
            if (domain == CommanderDomain.DwarvenFortress)
            {
                AddDockButton(_unifiedToolRow, "⛏ Dig Room 3x3", () => SetActiveUnifiedTool(UnifiedDesignationTool.DfRoomDig));
                AddDockButton(_unifiedToolRow, "🧱 Floor 3x3", () => SetActiveUnifiedTool(UnifiedDesignationTool.DfFloorBuild));
                AddDockButton(_unifiedToolRow, "🏛 Council", () => _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.SummonCouncil)));
            }
            else if (domain == CommanderDomain.ElvenTreehouse)
            {
                AddDockButton(_unifiedToolRow, "🌿 Designate Talan", () => SetActiveUnifiedTool(UnifiedDesignationTool.ElvenTalanDesignate));
                AddDockButton(_unifiedToolRow, "🎶 Song-Shape", () => SetActiveUnifiedTool(UnifiedDesignationTool.ElvenSongBuild));
                AddDockButton(_unifiedToolRow, "🌳 Tend Grove", () => SetActiveUnifiedTool(UnifiedDesignationTool.ElvenTendGrove));
                AddDockButton(_unifiedToolRow, "🍃 Forage Canopy", () => SetActiveUnifiedTool(UnifiedDesignationTool.ElvenForageCanopy));
            }
            else
            {
                AddDockButton(_unifiedToolRow, "⛵ Braced Deck", () => SetActiveUnifiedTool(UnifiedDesignationTool.SkyDeckBrace));
                AddDockButton(_unifiedToolRow, "🪢 Extend Tether", () => SetActiveUnifiedTool(UnifiedDesignationTool.SkyTetherExtend));
                AddDockButton(_unifiedToolRow, "⚓ Anchor/Sail", () => { _skyIslandAnchorTarget = !_skyIslandAnchorTarget; if (!_skyIslandAnchorTarget) _skyIslandSailTarget = 0.65f; });
            }
            AddDockButton(_unifiedToolRow, "✖ Clear", () => SetActiveUnifiedTool(UnifiedDesignationTool.None));
        }
        if (_unifiedDomainButtons != null)
            for (int i = 0; i < _unifiedDomainButtons.Length; i++)
                _unifiedDomainButtons[i].Modulate = (i == (int)domain) ? new Color(0.95f, 0.72f, 0.28f) : Colors.White;
    }

    private void SetActiveUnifiedTool(UnifiedDesignationTool tool)
    {
        _activeUnifiedTool = tool;
        if (tool != UnifiedDesignationTool.None && (_blueprintProjector?.HasActiveBlueprint ?? false)) _architectMenu?.ClearSelection();
        if (_unifiedCommanderDomainLabel != null)
            _unifiedCommanderDomainLabel.Text = tool == UnifiedDesignationTool.None
                ? $"Domain: {_activeCommanderDomain} | [Tab] Switch | Select a room/talan/deck tool"
                : $"Armed: [{tool}] on {_activeCommanderDomain} | Left-Click 3D/Z-Slice to dispatch, Right-Click to clear";
    }

    private void StepUnifiedZSlice(float delta, bool uncap = false)
    {
        if (uncap) _currentSliceY = VoxelSliceCapRenderer.SliceDisabledSentinel;
        else if (_currentSliceY >= 200.0f) _currentSliceY = MathF.Floor((_cameraController?.CommanderTarget ?? _shelterCenterPos).Y) + 2.0f;
        else _currentSliceY = Mathf.Clamp(MathF.Floor(_currentSliceY) + delta, -96.0f, 256.0f);
        _voxelPresentation?.SetSliceY(_currentSliceY);
        if (_voxelPresentation != null && _cameraController != null) _voxelPresentation.UpdateSliceCap(_currentSliceY, _cameraController.CommanderTarget);
        _lastMiningFeedback = _currentSliceY >= 200.0f ? "Z-Slice: Uncapped" : $"Z-Slice: Y = {_currentSliceY:F0}m";
    }

    private void FocusActiveCommanderDomain()
    {
        if (_cameraController == null) return;
        if (_activeCommanderDomain == CommanderDomain.DwarvenFortress)
            _cameraController.SetCommanderOrbitView(_shelterCenterPos, 28.0f);
        else if (_activeCommanderDomain == CommanderDomain.ElvenTreehouse && _elvenSettlement != null)
        {
            _cameraController.SetCommanderOrbitView(_elvenHeartTalanPos, 32.0f);
            _currentSliceY = MathF.Floor(_elvenHeartTalanPos.Y) + 3.0f;
            _voxelPresentation?.SetSliceY(_currentSliceY);
            _voxelPresentation?.UpdateSliceCap(_currentSliceY, _elvenHeartTalanPos);
        }
        else if (_activeCommanderDomain == CommanderDomain.CrimsonSkyIsland)
        {
            if (_skyIslandReplica == null) SpawnSkyIslandNearHero(out _);
            if (_skyIslandReplica == null) return;
            SVector3 p = SkyIslandBoardPointWorld();
            var target = new Vector3(p.X, p.Y, p.Z);
            _cameraController.SetCommanderOrbitView(target, 30.0f);
            _currentSliceY = MathF.Floor(p.Y) + 4.0f;
            _voxelPresentation?.SetSliceY(_currentSliceY);
            _voxelPresentation?.UpdateSliceCap(_currentSliceY, target);
        }
    }

    private bool TryDispatchUnifiedCommanderClick(Vector2 mousePos)
    {
        if (_cameraController?.Camera == null || _voxelWorld == null) return false;
        var cam = _cameraController.Camera;
        Vector3 rayOrigin = cam.ProjectRayOrigin(mousePos), rayNormal = cam.ProjectRayNormal(mousePos);
        var o = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
        var d = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);
        if (_activeUnifiedTool is UnifiedDesignationTool.SkyDeckBrace or UnifiedDesignationTool.SkyTetherExtend)
        {
            if (TryHandleSkyIslandCommanderClick(o, d, 200.0f, _activeUnifiedTool == UnifiedDesignationTool.SkyTetherExtend, out string skyMsg)) { _lastMiningFeedback = skyMsg; return true; }
            return false;
        }
        int wx, wy, wz;
        bool sliceActive = _currentSliceY < VoxelSliceCapRenderer.SliceDisabledSentinel;
        if (VoxelRaycast.Cast(_voxelWorld, o, d, 180.0f, out var hit) && (!sliceActive || hit.VoxelY <= (int)MathF.Floor(_currentSliceY))) { wx = hit.VoxelX; wy = hit.VoxelY; wz = hit.VoxelZ; }
        else if (sliceActive && MathF.Abs(rayNormal.Y) > 0.0001f)
        {
            float sy = MathF.Floor(_currentSliceY) - 1.0f, t = (sy - rayOrigin.Y) / rayNormal.Y;
            if (t <= 0.0f) return false;
            Vector3 pt = rayOrigin + rayNormal * t;
            wx = (int)MathF.Floor(pt.X); wy = (int)sy; wz = (int)MathF.Floor(pt.Z);
        }
        else return false;

        if (_activeUnifiedTool is UnifiedDesignationTool.DfRoomDig or UnifiedDesignationTool.DfFloorBuild)
        {
            bool isFloor = _activeUnifiedTool == UnifiedDesignationTool.DfFloorBuild;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var order = isFloor ? ArchitectDesignationOrder.CreateConstructStructure(wx + dx, wy + 1, wz + dz, MaterialId.RockGranite) : ArchitectDesignationOrder.CreateMineVoxel(wx + dx, wy, wz + dz);
                    _pendingArchitectOrders.Enqueue(order);
                    _colonyRegistry.AddDesignation(in order);
                }
            _designationOverlay?.Redraw();
            _lastMiningFeedback = $"DF {(isFloor ? "Room Floor" : "Room Dig")} designated (9 voxels at Y={wy})";
            return true;
        }
        int jobIdx = FindNearestElvenJob(wx, wy, wz);
        var marker = new ArchitectDesignationOrder(PawnJobKind.ConstructStructure, wx, wy, wz, MaterialId.WoodRedwood);
        _colonyRegistry.AddDesignation(in marker);
        _designationOverlayDirty = true;
        _pendingElvenCommanderOrders.Enqueue(new ElvenCommanderOrder(_activeUnifiedTool, wx, wy, wz, jobIdx));
        _elvenCommanderFocusY = wy;
        _activeElvenCommanderOrders++;
        _elvenCommanderSummary = $"{_activeUnifiedTool} @ ({wx},{wy},{wz})";
        _lastMiningFeedback = $"Elven Treehouse Order dispatched: {_activeUnifiedTool} at ({wx}, {wy}, {wz})";
        return true;
    }

    private int FindNearestElvenJob(int wx, int wy, int wz)
    {
        if (_elvenSettlement == null) return -1;
        var jobs = _elvenSettlement.Jobs;
        var nodes = _elvenSettlement.Nodes;
        float bestDistSq = float.MaxValue;
        int bestJob = -1;
        for (int j = 0; j < jobs.Length; j++)
        {
            if (jobs[j].IsDone || jobs[j].AnchorNode < 0) continue;
            var pos = nodes[jobs[j].AnchorNode].Position;
            float dx = pos.X - wx, dy = pos.Y - wy, dz = pos.Z - wz;
            float dSq = dx * dx + dy * dy + dz * dz;
            if (dSq < bestDistSq) { bestDistSq = dSq; bestJob = j; }
        }
        return bestJob;
    }

    private void ProcessElvenCommanderOrders()
    {
        while (_pendingElvenCommanderOrders.TryDequeue(out var order))
        {
            if (_elvenSettlement == null || _elvenEngine == null) continue;
            if (order.Tool is UnifiedDesignationTool.ElvenTalanDesignate or UnifiedDesignationTool.ElvenSongBuild)
            {
                int job = order.TargetJobIndex >= 0 ? order.TargetJobIndex : FindNearestElvenJob(order.WorldX, order.WorldY, order.WorldZ);
                if (job >= 0 && _elvenSettlement.AdvanceJob(job, 2.0f, _voxelWorld) > 0) _elvenRemeshPending = true;
            }
            else if (order.Tool == UnifiedDesignationTool.ElvenTendGrove)
            {
                _elvenEngine.ReportDisturbance(_voxelWorld, order.WorldX, order.WorldY, order.WorldZ);
            }
        }
    }

    private void UpdateUnifiedCommanderHud()
    {
        ElvenActivity? elvenCmdAct = _activeUnifiedTool switch
        {
            UnifiedDesignationTool.ElvenTalanDesignate or UnifiedDesignationTool.ElvenSongBuild => ElvenActivity.SongShape,
            UnifiedDesignationTool.ElvenTendGrove => ElvenActivity.Tend,
            UnifiedDesignationTool.ElvenForageCanopy => ElvenActivity.Forage,
            _ => null
        };
        _elvenPresenter?.ApplyCommanderDesignations(_activeElvenCommanderOrders, _elvenCommanderSummary, _elvenCommanderFocusY, elvenCmdAct);
        if (_unifiedCommanderPanel == null || _cameraController == null) return;
        bool show = _cameraController.Mode == CameraMode.CommanderOrbit && !(_creativeMenu?.IsOpen ?? false) && !_isPaused;
        _unifiedCommanderPanel.Visible = show;
        if (!show) return;
        ulong nowMs = Time.GetTicksMsec();
        if (nowMs - _unifiedHudLastUpdateMs < 200) return;
        _unifiedHudLastUpdateMs = nowMs;
        if (_unifiedCommanderSliceLabel != null)
            _unifiedCommanderSliceLabel.Text = _currentSliceY >= VoxelSliceCapRenderer.SliceDisabledSentinel ? "Slice: Uncapped" : $"Slice Y: {_currentSliceY:F0}m";
        if (_unifiedCommanderStatusLabel == null) return;
        if (_activeCommanderDomain == CommanderDomain.DwarvenFortress)
            _unifiedCommanderStatusLabel.Text = $"{_constructionHudStatus} | {_builderCrewHudStatus}";
        else if (_activeCommanderDomain == CommanderDomain.ElvenTreehouse)
        {
            int song = 0, tend = 0, forage = 0, rest = 0;
            if (_elvenPresenter != null) _elvenPresenter.GetLiveActivityBreakdown(out song, out tend, out forage, out rest, out _, out _);
            _unifiedCommanderStatusLabel.Text = $"Elves Live -> SongBuild: {song}, Tend: {tend}, Forage: {forage}, Rest: {rest} | {_elvenHudStatus}";
        }
        else _unifiedCommanderStatusLabel.Text = GetSkyIslandCommanderSummary();
    }
}
