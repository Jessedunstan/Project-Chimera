using System;
using System.IO;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Godot scene nodes are for the main thread only. The simulation worker and the narrative director thread
/// must not touch a node. These tests guard the paths that made "Caller thread can't call this function" errors.
/// </summary>
public class ThreadAffinityContractTests
{
    private static string GodotScriptPath(params string[] relative)
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Chimera.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", Path.Combine(relative));
    }

    private static string ReadGodotScript(params string[] relative) => File.ReadAllText(GodotScriptPath(relative));

    /// <summary>MainWorld is a partial class in many files: reads all of them.</summary>
    private static string ReadMainWorld() => MainWorldSource.ReadAll(GodotScriptPath("World", "MainWorld.cs"));

    /// <summary>The text of one method: from its signature to its closing brace (4-space indent).</summary>
    private static string MethodBody(string text, string signature)
    {
        text = text.Replace("\r\n", "\n");
        int at = text.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, $"'{signature}' not found.");
        int end = text.IndexOf("\n    }", at, StringComparison.Ordinal);
        Assert.True(end > at, $"End of '{signature}' not found.");
        return text.Substring(at, end - at);
    }

    [Fact]
    public void CommandChat_AddLogMessage_GoesToTheMainThread_WhenAnotherThreadCallsIt()
    {
        string chat = ReadGodotScript("UI", "MinecraftCommandChat.cs");
        string body = MethodBody(chat, "public void AddLogMessage(");
        Assert.Contains("CurrentManagedThreadId != _mainThreadId", body);
        Assert.Contains("CallDeferred()", body);
        // The guard is the first statement: nothing touches the history or the label before it.
        Assert.StartsWith("if (System.Environment.CurrentManagedThreadId != _mainThreadId)", FirstStatement(body));
        string banner = MethodBody(ReadMainWorld(), "void TriggerAlertBanner(");
        Assert.StartsWith("if (System.Environment.CurrentManagedThreadId != _mainThreadId)", FirstStatement(banner));
    }

    /// <summary>The first statement of a method body (the text after the opening brace).</summary>
    private static string FirstStatement(string body) => body.Substring(body.IndexOf('{') + 1).TrimStart();

    // Fields that hold Godot nodes or main-thread objects: the simulation worker must not touch them.
    private static readonly string[] MainThreadFields =
    {
        "_hudLabel", "_hudCanvas", "_cameraController", "_designationOverlay.", "_designationOverlay?.", "_heroArm",
        "_beaconManager", "_placementAudioPlayer", "_heroBackpack", "_alertBanner", "_colonistCarryPresenter", "GetViewport(", "GetTree(", "AddChild(",
    };

    [Theory]
    [InlineData("private void ReportColonistHaulResults(")]
    [InlineData("private void LogColonistJobTrace(")]
    [InlineData("private void ServicePendingDesignationCommands(")]
    [InlineData("private void ShowColonistHaulMessage(")]
    [InlineData("private void ServiceHaulHarvestProofOnWorker(")]
    [InlineData("private bool TryFindHaulProofCell(")]
    [InlineData("private void PublishColonistCarryState(")]
    public void WorkerEntryMethods_TouchNoNodeFields(string signature)
    {
        // These methods run on the simulation worker. The chat line goes through AddLogMessage (thread guard above).
        string body = MethodBody(ReadMainWorld(), signature);
        foreach (string field in MainThreadFields)
            Assert.DoesNotContain(field, body);
    }

    [Fact]
    public void AlertBanner_GoesToTheMainThread_AndTheStorytellerUsesIt()
    {
        string world = ReadMainWorld();
        string banner = MethodBody(world, "void TriggerAlertBanner(");
        Assert.Contains("CurrentManagedThreadId != _mainThreadId", banner);
        Assert.Contains("CallDeferred()", banner);

        // The storyteller incident comes from the simulation worker: it must use the banner method, not the Label.
        string directive = MethodBody(world, "void ApplyNarrativeDirective(");
        Assert.Contains("TriggerAlertBanner($\"📜 STORYTELLER INCIDENT", directive);
        Assert.DoesNotContain("_alertBanner.", directive);
    }

    [Fact]
    public void SimulationWorker_DoesNotRedrawTheDesignationOverlay()
    {
        string world = ReadMainWorld();
        string colonistStep = MethodBody(world, "void StepColonistMicroTick(");
        Assert.DoesNotContain("_designationOverlay?.Redraw()", colonistStep);
        Assert.Contains("_designationOverlayDirty = true;", colonistStep);
    }

    [Fact]
    public void ColonistLogistics_IsSteppedOnTheSimulationWorkerOnly_AndTheMainThreadReadsTheSnapshot()
    {
        // The worker steps the engine and projects it into the snapshot in the same tick.
        string worker = ReadGodotScript("World", "MainWorld.SimulationWorker.cs").Replace("\r\n", "\n");
        int step = worker.IndexOf("_colonistLogistics?.StepMicroTick(microTick);", StringComparison.Ordinal);
        int project = worker.IndexOf("_colonistLogistics?.ProjectRenderStates(", StringComparison.Ordinal);
        Assert.True(step >= 0 && project > step, "The simulation worker must step the logistics engine before it projects it.");

        // No other MainWorld file steps the engine or reads its colonist records (the main thread used to do both).
        string world = ReadMainWorld();
        Assert.Equal(1, CountOccurrences(world, "_colonistLogistics?.StepMicroTick(") + CountOccurrences(world, "_colonistLogistics.StepMicroTick("));
        Assert.Equal(0, CountOccurrences(world, "_colonistLogistics.GetColonist(") + CountOccurrences(world, "_colonistLogistics?.GetColonist("));
        Assert.DoesNotContain("_colonistLogistics", MethodBody(world, "public override void _PhysicsProcess("));
    }

    [Fact]
    public void CavernFloraEngine_IsUsedOnTheSimulationWorkerOnly_TheHeroSendsHarvestAndPlantRequests()
    {
        // The worker steps the flora engine. The Hero strike and the planting click run on the main thread:
        // they must send a request to the worker, not call the engine.
        string world = ReadMainWorld();
        Assert.DoesNotContain("_cavernFloraEngine.HarvestCrop(", MethodBody(world, "private void TryDeliverHeroMiningStrike("));
        Assert.DoesNotContain("_cavernFloraEngine.PlantCrop(", MethodBody(world, "private void TriggerCropPlantingInteraction("));

        string worker = ReadGodotScript("World", "MainWorld.SimulationWorker.cs").Replace("\r\n", "\n");
        int drain = worker.IndexOf("ServiceHeroFloraRequestsOnWorker();", StringComparison.Ordinal);
        int step = worker.IndexOf("_cavernFloraEngine.StepTick(", StringComparison.Ordinal);
        Assert.True(drain >= 0 && step > drain, "The simulation worker must serve the Hero flora requests before it steps the flora engine.");
        Assert.Contains("ApplyHeroFloraResults();", MethodBody(world, "public override void _Process("));
    }

    [Fact]
    public void SimBotHarnesses_UseTheMainThreadTick_NotTheWorkerTick()
    {
        // The main thread owns the SimBot harnesses (step in _PhysicsProcess; rig, overlay and commands read them).
        // The worker tick can repeat or jump between two physics frames: the 10-tick stuck watchdog then
        // runs two times in a row or not at all. The harnesses use a tick that the main thread counts.
        string physics = MethodBody(ReadMainWorld(), "public override void _PhysicsProcess(");
        Assert.DoesNotContain("StepMicroTick(_currentSimMicroTick, _voxelWorld)", physics);
        Assert.Contains("_simBotHarness.StepMicroTick(_simBotTick, _voxelWorld)", physics);
        Assert.Contains("_simBotTick++;", physics);
    }

    [Fact]
    public void ColonistDesignationCancel_RunsOnTheSimulationWorker()
    {
        // The worker steps the colonist job driver. A right-drag cancel on the main thread changed its queue and
        // its active job at the same time (race). The main thread sends the box; the worker cancels.
        string world = ReadMainWorld();
        // The worker applies cancels through DesignationCommandQueue.ApplyTo, in arrival order with the orders.
        Assert.Equal(0, CountOccurrences(world, ".CancelDesignationsInBox("));
        Assert.Contains("_pendingArchitectOrders.EnqueueCancel(", ReadGodotScript("World", "MainWorld.Input.Mouse.cs"));
        Assert.Contains("ServicePendingDesignationCommands();", ReadGodotScript("World", "MainWorld.SimulationWorker.cs"));
    }

    [Fact]
    public void HeroHarvest_TheWorkerChecksTheBackpackRoom_ThenHarvestsAndInsertsInOneStep()
    {
        // The worker also writes the backpack (mined drops): the harvest insert is on the worker too, so two writers
        // never pick the same free slot. With no room the crop stays on the plant (nothing is lost).
        string serve = MethodBody(ReadMainWorld(), "private void ServiceHeroFloraRequestsOnWorker(");
        int room = serve.IndexOf("_heroBackpack.IsFull", StringComparison.Ordinal);
        int harvest = serve.IndexOf("_cavernFloraEngine.HarvestCrop(", StringComparison.Ordinal);
        int insert = serve.IndexOf("_heroBackpack.TryInsertItem(", StringComparison.Ordinal);
        Assert.True(room >= 0 && room < harvest && harvest < insert, "Room check, then harvest, then insert, on the worker.");
        string apply = MethodBody(ReadMainWorld(), "private void ApplyHeroFloraResults(");
        Assert.DoesNotContain("_heroBackpack", apply);
        Assert.DoesNotContain("Dropped on ground", ReadGodotScript("World", "MainWorld.HeroFlora.cs"));
    }

    [Fact]
    public void ColonistCarriedBlock_IsPublishedByTheWorker_AndDrawnByTheMainThread()
    {
        string world = ReadMainWorld();
        Assert.Contains("PublishColonistCarryState();", MethodBody(world, "private void StepColonistMicroTick("));
        Assert.Contains("UpdateColonistCarryPresenter();", MethodBody(world, "private void UpdateBuildingMode("));
    }

    // Main-thread methods that changed the Hero backpack before the HeroInventoryCommandQueue seam.
    public static readonly TheoryData<string> MainThreadBackpackMethods = new()
    {
        "private void TriggerAlembicRetortInteraction(",
        "private void ContinueAlembicRetortLoad(",
        "private void TriggerAlembicVatInteraction(",
        "private void TryDeliverHeroMiningStrike(",
        "private void HandleBrewCommand(",
        "private bool TryHandleItemCommand(",
        "private void OpenContainerMenu(",
        "private void ApplyHeroInventoryResults(",
        "private float ComputeCarriedMalachorMassKg(",
    };

    private static readonly string[] ContainerWrites =
        { "TryInsertItem(", "TryInsertAt(", "TryExtractItem(", "TryTransferItem(", "TryExtractFirstOf(", "CopyFrom(" };

    [Theory]
    [MemberData(nameof(MainThreadBackpackMethods))]
    public void MainThreadMethods_DoNotWriteTheHeroBackpack_TheySendACommand(string signature)
    {
        // The worker writes the backpack (mined drops, harvests). Two writers would pick the same free slot.
        string body = MethodBody(ReadMainWorld(), signature);
        foreach (string write in ContainerWrites)
        {
            Assert.DoesNotContain("_heroBackpack." + write, body);
            Assert.DoesNotContain("_heroBackpack?." + write, body);
            Assert.DoesNotContain("_shelterStorageCrate." + write, body);
        }
    }

    [Fact]
    public void HeroBackpack_TheWorkerServicesTheCommandsAndPublishes_TheMainThreadReadsTheView()
    {
        string world = ReadMainWorld();
        string serve = MethodBody(world, "private void ServiceHeroInventoryOnWorker(");
        int service = serve.IndexOf("_heroInventoryCommands.Service(_heroBackpack)", StringComparison.Ordinal);
        int publish = serve.IndexOf("_heroBackpackPublished?.Publish(_heroBackpack)", StringComparison.Ordinal);
        Assert.True(service >= 0 && service < publish, "Service the commands, then publish, on the worker.");

        string step = MethodBody(world, "private void StartSimulationWorker(");
        int flora = step.IndexOf("ServiceHeroFloraRequestsOnWorker();", StringComparison.Ordinal);
        int inventory = flora < 0 ? -1 : step.IndexOf("ServiceHeroInventoryOnWorker();", flora, StringComparison.Ordinal);
        Assert.True(flora >= 0 && flora < inventory, "In the tick, the worker services the inventory after the harvest insert.");

        Assert.Contains("ApplyHeroInventoryResults();", MethodBody(world, "public override void _Process("));
        string malachor = MethodBody(world, "private float ComputeCarriedMalachorMassKg(");
        Assert.DoesNotMatch(@"_heroBackpack\b", malachor); // the live backpack; _heroBackpackView is the copy
        Assert.Contains("_heroBackpackView", malachor);
    }

    [Fact]
    public void ContainerStorageMenu_DrawsTheViews_AndNeverWritesAContainer()
    {
        string menu = ReadGodotScript("UI", "ContainerStorageMenu.cs");
        foreach (string write in ContainerWrites) Assert.DoesNotContain("." + write, menu);
        string refresh = MethodBody(menu, "public void RefreshSlots(");
        Assert.DoesNotContain("_heroBackpack", refresh);
        Assert.DoesNotContain("_activeContainer", refresh);
    }

    // Main-thread methods that wrote VoxelWorld directly before round 7; the worker is the only voxel writer.
    public static readonly TheoryData<string> MainThreadVoxelMethods = new()
    {
        "private bool TryHandleWaterBucketInput(",
        "private bool TryHandleMagmaCrucibleInput(",
        "private void TryDeliverHeroMiningStrike(",
        "public override void _PhysicsProcess(",
        "private void TriggerSluiceGateInteraction(",
    };

    [Theory]
    [MemberData(nameof(MainThreadVoxelMethods))]
    public void MainThreadMethods_DoNotWriteVoxels_TheySendAnExactWriteToTheWorker(string signature)
    {
        string body = MethodBody(ReadMainWorld(), signature);
        Assert.DoesNotContain("_voxelWorld.SetVoxel(", body);
        Assert.DoesNotContain("_voxelWorld.MineVoxel", body);
        Assert.DoesNotContain("_voxelWorld.PlaceVoxel(", body);
        Assert.DoesNotContain("_voxelWorld.PlaceOrSealVoxel(", body);
        Assert.DoesNotContain("ApplyFlumeVoxelUpdates(", body); // it writes voxels: the worker calls it
    }

    [Fact]
    public void ExactVoxelWrites_AreAppliedByTheWorker_WithCompareAndSet()
    {
        string worker = MethodBody(ReadMainWorld(), "private void StartSimulationWorker(");
        Assert.Contains("_voxelWorld.SetVoxelIfUnchanged(edit.X, edit.Y, edit.Z, edit.ExpectedVoxel, edit.ExactVoxel)", worker);
    }

    [Fact]
    public void HeroPlacement_OnTheWorker_MarksTheVoxelPlayerBuilt()
    {
        // A placed soil or flora roof counted as a natural den: the worker placed it with no PlayerBuilt mark.
        string worker = MethodBody(ReadMainWorld(), "private void StartSimulationWorker(");
        Assert.Contains("_voxelWorld.PlaceOrSealVoxel(edit.X, edit.Y, edit.Z, edit.Material, out bool displacedFluid, playerBuilt: true)", worker);
        Assert.Contains("bioluminescence: 80).WithPlayerBuilt()", worker); // the plump helmet rewrite keeps the mark
    }

    [Fact]
    public void PausedWorker_StillServicesTheBackpackCommands()
    {
        // Review A2: while paused the worker skipped the step, so every backpack action waited with no feedback.
        string worker = MethodBody(ReadMainWorld(), "private void StartSimulationWorker(");
        int paused = worker.IndexOf("if (_isPaused)", StringComparison.Ordinal);
        int service = worker.IndexOf("ServiceHeroInventoryOnWorker();", paused, StringComparison.Ordinal);
        int skip = worker.IndexOf("continue;", paused, StringComparison.Ordinal);
        Assert.True(paused >= 0 && service > paused && service < skip, "The paused branch services the backpack commands.");
    }

    [Fact]
    public void MainThread_AdvancesTheVoxelReaderEpoch_OnceEachFrame()
    {
        // Review F2: a removed chunk is reused only 2 reader epochs later; the main thread is the reader.
        string process = MethodBody(ReadMainWorld(), "public override void _Process(");
        Assert.Equal(1, CountOccurrences(process, "_voxelWorld?.AdvanceReaderEpoch();"));
    }

    [Theory]
    [InlineData("private void UpdatePossessionFrame(")]
    [InlineData("private bool PossessionCreatureVisible(")]
    [InlineData("private void ProcessMainWorldPossessionProofCapture(")]
    [InlineData("private void SteerPossessionProofAlongFoodRoute(")]
    public void Possession_MainThreadMethods_OnlyReadVoxels_AndReadNoWorkerOwnedState(string signature)
    {
        // The main thread is the voxel reader (reader epoch above): it may read voxels (camera clearance, line of sight)
        // but writes none. The food route search runs on the worker; the main thread reads the published view, not
        // the creature agents or bodies that the worker steps.
        string body = MethodBody(ReadMainWorld(), signature);
        foreach (string forbidden in new[] { "SetVoxel", "TrySetVoxel", "FindFood(", "FindRouteTo(", "_creatureAgents", "_whiteLizardBody", "_redLizardBody", "_cyanLizardBody", "PossessableBody(" })
            Assert.DoesNotContain(forbidden, body);
    }

    [Fact]
    public void Possession_TheFoodRouteSearch_RunsOnTheSimulationWorker()
    {
        string world = ReadMainWorld();
        Assert.Contains("FindFood(", MethodBody(world, "private bool StepPossessedBody("));
        Assert.Contains("FindFood(", MethodBody(world, "private void BeginPossessionOnWorker("));
        // Only those worker methods (and the worker survey at the start) search a route.
        Assert.Equal(2, CountOccurrences(world, ".FindFood("));
        Assert.Equal(2, CountOccurrences(world, ".FindRouteTo("));
        Assert.Contains("FindRouteTo(", MethodBody(world, "private void LogPossessionFoodSurvey("));
        Assert.Contains("FindRouteTo(", MethodBody(world, "private bool StepPossessedBody("));
        Assert.Contains("LogPossessionFoodSurvey(", MethodBody(world, "private void BeginPossessionOnWorker("));
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        for (int at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    [Fact]
    public void HeroPosition_ReadsTheAvatarNode_OnTheMainThreadOnly()
    {
        string camera = ReadGodotScript("Camera", "CameraController.cs");
        string getter = MethodBody(camera, "public Vector3 HeroPosition");
        Assert.Contains("CurrentManagedThreadId == _mainThreadId", getter);
    }
}
