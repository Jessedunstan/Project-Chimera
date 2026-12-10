using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// In-game self-test: <c>--self-test</c>. After the chunk stream-in settles (bounded wait), it runs a table of runtime
/// checks on the live objects (not on source text). It logs one line for each check
/// (<c>[SelfTest] PASS name</c> or <c>[SelfTest] FAIL name: reason</c>), a summary line, and quits with exit code 0 when
/// all checks pass, or 1. Each check is the runtime form of a source-scan wiring test of ContractsAndArchitectureTests.
/// </summary>
public partial class MainWorld
{
    private const ulong SelfTestStreamTimeoutMs = 240000; // bounded wait for the chunk stream-in to settle
    private const ulong SelfTestTotalTimeoutMs = 480000;  // the whole self-test stops after this real time
    private const int SelfTestStableFrames = 120;         // frames with a constant chunk count before the checks start
    private const ulong SelfTestTickWindowMs = 2000;      // window for the worker tick count
    private const uint SelfTestMinTicksInWindow = 30;     // half of 60 Hz over the window: the machine can be loaded
    private const ulong SelfTestReplyWaitMs = 750;        // wait for the reply lines of one chat command
    private const ulong SelfTestPauseSettleMs = 300;      // a tick that runs when the pause starts can still finish
    private const ulong SelfTestPauseWindowMs = 1000;     // window in which a paused worker must not tick
    private const int SelfTestMinChunkNodes = 9;          // at least the 3 x 3 columns around the Hero have meshes
    private const float SelfTestColonistMaxDistanceM = 300.0f; // the colonist stays near the colony

    private static readonly string[] SelfTestCommands = { "/wounds", "/faith", "/stockpile" };

    private bool _autoSelfTest;
    private int _selfTestStep = -1;
    private int _selfTestStableFrames;
    private int _selfTestLastLoadedChunks = -1;
    private ulong _selfTestStartMs;
    private ulong _selfTestStepStartMs;
    private uint _selfTestTickMark;
    private int _selfTestLogMark;
    private int _selfTestCommandIndex;
    private int _selfTestPassed;
    private int _selfTestFailed;

    /// <summary>The shelter waterworks cells, from the one layout function of the builder.</summary>
    private VoxelShelterBuilder.ShelterWaterworksLayout ShelterWaterworks =>
        VoxelShelterBuilder.ComputeWaterworksLayout((int)_shelterCenterPos.X, (int)_shelterCenterPos.Y, (int)_shelterCenterPos.Z);

    private void SelfTestReport(string name, bool pass, string detail)
    {
        if (pass)
        {
            _selfTestPassed++;
            GD.Print($"[SelfTest] PASS {name}: {detail}");
        }
        else
        {
            _selfTestFailed++;
            GD.Print($"[SelfTest] FAIL {name}: {detail}");
        }
    }

    private void ProcessMainWorldSelfTest()
    {
        const int done = 99;
        if (_selfTestStep >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_selfTestStep < 0)
        {
            _selfTestStartMs = now;
            _selfTestStepStartMs = now;
            _selfTestStep = 0;
            return;
        }

        if (now - _selfTestStartMs > SelfTestTotalTimeoutMs)
        {
            SelfTestReport("self_test_time", false, $"step {_selfTestStep} did not end in {SelfTestTotalTimeoutMs / 1000} s");
            FinishSelfTest();
            return;
        }

        switch (_selfTestStep)
        {
            case 0:
            {
                bool timedOut = now - _selfTestStepStartMs > SelfTestStreamTimeoutMs;
                if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _selfTestLastLoadedChunks))
                {
                    _selfTestLastLoadedChunks = _loadedChunkCount;
                    _selfTestStableFrames = 0;
                    return;
                }
                if (!timedOut && ++_selfTestStableFrames < SelfTestStableFrames) return;
                GD.Print($"[SelfTest] Stream-in {(timedOut ? "did NOT settle" : "settled")} after {(now - _selfTestStepStartMs) / 1000.0:F1} s: {_loadedChunkCount} chunks loaded, {_pendingChunkLoadCount} pending.");

                CheckHeroGroundAndHeadroom();
                CheckChunkMeshesAroundHero();
                CheckShelterWaterworksVoxels();
                CheckColonistJobState();

                _selfTestTickMark = _currentSimMicroTick;
                _selfTestStepStartMs = now;
                _selfTestStep = 1;
                return;
            }
            case 1:
            {
                if (now - _selfTestStepStartMs < SelfTestTickWindowMs) return;
                uint ticks = _currentSimMicroTick - _selfTestTickMark;
                SelfTestReport("sim_worker_ticks", ticks >= SelfTestMinTicksInWindow,
                    $"{ticks} worker ticks in {(now - _selfTestStepStartMs) / 1000.0:F1} s (need {SelfTestMinTicksInWindow}; paused {_isPaused})");
                _selfTestCommandIndex = 0;
                _selfTestStep = 2;
                return;
            }
            case 2:
                // Command Chat round trip through the real dispatcher (ExecuteDirectly -> OnCommandExecuted -> HandleChatCommand).
                _selfTestLogMark = _commandChat.LogMessageCount;
                _commandChat.ExecuteDirectly(SelfTestCommands[_selfTestCommandIndex]);
                _selfTestStepStartMs = now;
                _selfTestStep = 3;
                return;
            case 3:
            {
                if (now - _selfTestStepStartMs < SelfTestReplyWaitMs) return;
                string cmd = SelfTestCommands[_selfTestCommandIndex];
                int lines = _commandChat.LogMessageCount - _selfTestLogMark;
                // One line is the echo of the command itself; a working command adds at least one reply line.
                SelfTestReport($"chat_command {cmd}", lines >= 2, $"{lines} log lines (echo + {lines - 1} reply)");
                _selfTestCommandIndex++;
                _selfTestStep = _selfTestCommandIndex < SelfTestCommands.Length ? 2 : 4;
                return;
            }
            case 4:
                _isPaused = true;
                _selfTestStepStartMs = now;
                _selfTestStep = 5;
                return;
            case 5:
                if (now - _selfTestStepStartMs < SelfTestPauseSettleMs) return;
                _selfTestTickMark = _currentSimMicroTick;
                _selfTestStepStartMs = now;
                _selfTestStep = 6;
                return;
            case 6:
            {
                if (now - _selfTestStepStartMs < SelfTestPauseWindowMs) return;
                uint pausedTicks = _currentSimMicroTick - _selfTestTickMark;
                SelfTestReport("pause_stops_ticks", pausedTicks == 0, $"{pausedTicks} worker ticks in {SelfTestPauseWindowMs} ms while paused");
                _isPaused = false;
                _selfTestTickMark = _currentSimMicroTick;
                _selfTestStepStartMs = now;
                _selfTestStep = 7;
                return;
            }
            case 7:
            {
                if (now - _selfTestStepStartMs < SelfTestTickWindowMs) return;
                uint resumedTicks = _currentSimMicroTick - _selfTestTickMark;
                SelfTestReport("resume_restarts_ticks", resumedTicks >= SelfTestMinTicksInWindow,
                    $"{resumedTicks} worker ticks in {SelfTestTickWindowMs} ms after resume (need {SelfTestMinTicksInWindow})");
                FinishSelfTest();
                return;
            }
        }
    }

    private void FinishSelfTest()
    {
        _selfTestStep = 99;
        int exitCode = _selfTestFailed == 0 && _selfTestPassed > 0 ? 0 : 1;
        SafeQuitAutomatedCapture(
            $"[SelfTest] SUMMARY {(exitCode == 0 ? "PASS" : "FAIL")}: {_selfTestPassed} passed, {_selfTestFailed} failed, {(Time.GetTicksMsec() - _selfTestStartMs) / 1000.0:F1} s. Exit code {exitCode}.");
        // The shared quit asks for exit code 0; a later Quit call sets the exit code of the same quit.
        if (exitCode != 0) GetTree().Quit(exitCode);
    }

    /// <summary>The Hero stands on a solid voxel and has 2 free voxels of head room (Law IV spawn rule).</summary>
    private void CheckHeroGroundAndHeadroom()
    {
        Vector3 feet = _cameraController.HeroPosition;
        int x = Mathf.FloorToInt(feet.X);
        int z = Mathf.FloorToInt(feet.Z);
        int groundY = Mathf.FloorToInt(feet.Y - 0.25f);
        Chimera.Core.Voxels.Voxel ground = _voxelWorld.GetVoxel(x, groundY, z);
        Chimera.Core.Voxels.Voxel body = _voxelWorld.GetVoxel(x, groundY + 1, z);
        Chimera.Core.Voxels.Voxel head = _voxelWorld.GetVoxel(x, groundY + 2, z);
        bool pass = ground.IsSolid && !body.IsSolid && !head.IsSolid;
        SelfTestReport("hero_ground_headroom", pass,
            $"feet {feet}, ground cell y {groundY} = {ground.Material} (solid {ground.IsSolid}), above = {body.Material}, {head.Material}");
    }

    /// <summary>The streamer loaded chunks and the presentation has chunk mesh nodes around the Hero.</summary>
    private void CheckChunkMeshesAroundHero()
    {
        int nodes = _voxelPresentation.ActiveChunkNodeCount;
        bool pass = _loadedChunkCount > 0 && nodes >= SelfTestMinChunkNodes;
        SelfTestReport("chunk_meshes_around_hero", pass, $"{_loadedChunkCount} chunks loaded, {nodes} chunk mesh nodes (need {SelfTestMinChunkNodes})");
    }

    /// <summary>The shelter waterworks exist as real voxels at the cells that the builder layout gives.</summary>
    private void CheckShelterWaterworksVoxels()
    {
        VoxelShelterBuilder.ShelterWaterworksLayout w = ShelterWaterworks;
        int y = w.SurfaceY;
        (string Part, int X, int Y, int Z, MaterialId Expected)[] cells =
        {
            ("sluice gate blade", w.SluiceGateX, y + 1, w.SluiceGateZ, MaterialId.MetalBronze),
            ("sluice siphon hood", w.SluiceGateX, y + 2, w.SluiceGateZ, MaterialId.RockGranite),
            ("dam north pier", w.DamX, y + 1, w.DamZ - 1, MaterialId.RockGranite),
            ("dam south pier", w.DamX, y + 1, w.DamZ + 1, MaterialId.RockGranite),
            ("waterwheel hub", w.WaterwheelX, y + 2, w.WaterwheelZ, MaterialId.MetalBronze),
            ("farm silt bed", w.FarmX - 1, y, w.FarmZ - 1, MaterialId.SoilSilt),
        };
        int good = 0;
        string firstBad = "";
        foreach (var c in cells)
        {
            MaterialId actual = _voxelWorld.GetVoxel(c.X, c.Y, c.Z).Material;
            if (actual == c.Expected) good++;
            else if (firstBad.Length == 0) firstBad = $"; {c.Part} at ({c.X}, {c.Y}, {c.Z}) is {actual}, expected {c.Expected}";
        }
        SelfTestReport("shelter_waterworks_voxels", good == cells.Length, $"{good} of {cells.Length} key cells correct{firstBad}");
    }

    /// <summary>The colonist exists near the colony and its job driver has a job state.</summary>
    private void CheckColonistJobState()
    {
        if (_colonistJobDriver == null || _creatureAgents == null || _creatureAgents.Length <= TalkingColonistSlot)
        {
            SelfTestReport("colonist_job_state", false, "no colonist job driver or no colonist agent");
            return;
        }
        System.Numerics.Vector3 p = _creatureAgents[TalkingColonistSlot].Position;
        float distance = new Vector3(p.X, p.Y, p.Z).DistanceTo(_shelterCenterPos);
        bool pass = float.IsFinite(distance) && distance <= SelfTestColonistMaxDistanceM;
        SelfTestReport("colonist_job_state", pass, $"job {_colonistJobDriver.CurrentJob}, at {p}, {distance:F1} m from the shelter");
    }
}
