using System;
using System.Diagnostics;
using Chimera.Core.Navigation;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame profiler for capture runs. With <c>--log-frame-sections</c>, the log shows the mean and the worst
/// wall time of each top-level section of <c>_Process</c> and <c>_PhysicsProcess</c> for each 10 s window.
/// The time of a section is summed over one frame (physics can step more than once in a frame).
/// Each window also logs the frames over one and two 60 Hz ticks, the main thread allocation (total and by section),
/// the GC counts, and the per-section split of the slowest frame.
/// The steady state does not allocate: the counters are fixed arrays. Only the 10 s log line allocates.
/// </summary>
public partial class MainWorld
{
    private enum FrameSection
    {
        StreamingCenter,
        WaypointBeacons,
        DetonateSync,
        CavernAtmosphere,
        CloudAtmosphere,
        SnapshotPresenters,
        SimBotRigs,
        SporeLight,
        ForestAndMounts,
        GraduatedPresenters,
        ProvingAndGodSites,
        OverworldGrass,
        VisualParity,
        RadialUploads,
        RadialEcologyTrees,
        RadialFarLod,
        RadialPlanetoidsGrass,
        PhaseEAndWorldRenderers,
        MeshHandoff,
        StreamingDiagnostics,
        PawnRendersAndSpeech,
        HeroInputIntent,
        MinecartRiding,
        ApparatusBatch1,
        ApparatusBatch2,
        ApparatusBatch3,
        ApparatusBatch4,
        GlitchPatrol,
        HeroFluidAndCaveIn,
        CutawayAndSlice,
        WeatherParticles,
        HazardLighting,
        DiluvianCrush,
        HazardAlertBanner,
        MusicAndRumble,
        CrosshairAndArchitectMenu,
        PlacementAndBuilding,
        HudHealthAndStriker,
        HudLabels,
        HudCompass,
        HudMiniMap,
        ProofCaptures,
        PhysicsHero,
        PhysicsStations,
        PhysicsReverb,
        PhysicsGeyser,
        PhysicsThermal,
        PhysicsUniversal,
        PhysicsSeismic,
        PhysicsSpineAndAcoustics,
        PhysicsDrainageAndBiology,
        PhysicsCreaturesAndBots,
        VoxelPresentationProcess, // VoxelWorldPresentation._Process: queued mesh uploads, pawn sync, rigs
        OutsideProcess, // the time between frames that is not in a measured section: render (RenderCpu is part of it), engine, other nodes
        RenderCpu, // engine: CPU render time of the main viewport plus the frame setup, previous frame
        WholeFrame,
        Count // buffer capacity of the counters
    }

    private const double FrameSectionLogWindowSeconds = 10.0; // log window of the profiler
    private const int WindowFrameSampleCapacity = 4096;
    private const int RunFrameSampleCapacity = 16384;

    private bool _logFrameSections;
    private readonly long[] _frameSectionTicksThisFrame = new long[(int)FrameSection.Count];
    private readonly long[] _frameSectionTicksSum = new long[(int)FrameSection.Count];
    private readonly long[] _frameSectionTicksWorst = new long[(int)FrameSection.Count];
    private readonly float[] _windowFrameMsRing = new float[WindowFrameSampleCapacity];
    private readonly float[] _windowFrameMsScratch = new float[WindowFrameSampleCapacity];
    private int _windowFrameSampleCount;
    private readonly float[] _runFrameMsRing = new float[RunFrameSampleCapacity];
    private readonly float[] _runFrameMsScratch = new float[RunFrameSampleCapacity];
    private int _runFrameSampleCount;
    private double _runWholeFrameMsSum;
    private float _runWholeFrameMsWorst;
    private int _runTotalFrames;
    private int _runFramesOverBudget;
    private int _runFramesOverDoubleBudget;
    private long _runStartTimestamp;
    private long _runAllocStart;
    private int _runGen0Start;
    private int _runGen2Start;
    private bool _frameProfilerShutdownLogged;
    private int _frameSectionFrames;
    private int _physicsStepsThisFrame;
    private int _physicsStepsWorst;
    private int _physicsStepsSum;
    private int _meshesAppliedSum;
    private int _meshesAppliedWorst;
    private long _frameSectionLastProcessEnd;
    private long _frameSectionLastProcessStart;
    private long _frameSectionWindowStart;
    private long _drawCallsSum;
    private long _primitivesSum;
    private int _drawCallsWorst;
    private bool _renderTimeMeasureOn;
    private readonly long[] _slowestFrameTicks = new long[(int)FrameSection.Count]; // the per-section split of the slowest frame of the window
    private int _slowestFrameMeshes;
    private int _framesOverBudget; // frames over one 60 Hz tick
    private int _framesOverDoubleBudget; // frames over two 60 Hz ticks
    private long _windowAllocatedBytesStart; // main thread allocated bytes at the window start
    private readonly long[] _frameSectionBytesSum = new long[(int)FrameSection.Count]; // main thread bytes allocated in each section in the window
    private long _frameSectionLastAllocated;
    private int _windowGen0Start;
    private int _windowGen2Start;

    // Always-on lightweight "Software for One" telemetry (0B steady-state GC)
    private long _sfoLastFrameStart;
    private double _sfoLastFrameMs;
    private long _sfoAllocWindowStart;
    private long _sfoAllocWindowBytes;
    private long _sfoMainAllocBytesPerSec;
    private int _sfoLastGen0;
    private int _sfoLastGen2;
    private int _sfoGen0DeltaPerSec;
    private int _sfoGen2DeltaPerSec;
    private double _sfoLastWorkerTickMs;
    private long _sfoLastWorkerTickAllocBytes;
    private long _sfoWorkerAllocStart;

    private static long MsToTicks(double ms) => (long)(ms * Stopwatch.Frequency / 1000.0);

    /// <summary>Adds the time since <paramref name="start"/> to a section and returns the current timestamp for the next section.</summary>
    private long MarkFrameSection(FrameSection section, long start)
    {
        if (!_logFrameSections) return 0;
        long now = Stopwatch.GetTimestamp();
        _frameSectionTicksThisFrame[(int)section] += now - start;
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        _frameSectionBytesSum[(int)section] += allocated - _frameSectionLastAllocated;
        _frameSectionLastAllocated = allocated;
        return now;
    }

    /// <summary>Main thread, start of <c>_Process</c>: closes the previous frame and adds it to the window.</summary>
    private long BeginFrameSections()
    {
        long sfoNow = Stopwatch.GetTimestamp();
        if (_sfoLastFrameStart != 0)
        {
            _sfoLastFrameMs = (sfoNow - _sfoLastFrameStart) * 1000.0 / Stopwatch.Frequency;
        }
        _sfoLastFrameStart = sfoNow;
        if (_sfoAllocWindowStart == 0)
        {
            _sfoAllocWindowStart = sfoNow;
            _sfoAllocWindowBytes = GC.GetAllocatedBytesForCurrentThread();
            _sfoLastGen0 = GC.CollectionCount(0);
            _sfoLastGen2 = GC.CollectionCount(2);
        }
        else if ((sfoNow - _sfoAllocWindowStart) >= Stopwatch.Frequency)
        {
            long curBytes = GC.GetAllocatedBytesForCurrentThread();
            int curGen0 = GC.CollectionCount(0);
            int curGen2 = GC.CollectionCount(2);
            _sfoMainAllocBytesPerSec = Math.Max(0, curBytes - _sfoAllocWindowBytes);
            _sfoGen0DeltaPerSec = Math.Max(0, curGen0 - _sfoLastGen0);
            _sfoGen2DeltaPerSec = Math.Max(0, curGen2 - _sfoLastGen2);
            _sfoAllocWindowStart = sfoNow;
            _sfoAllocWindowBytes = curBytes;
            _sfoLastGen0 = curGen0;
            _sfoLastGen2 = curGen2;
        }

        if (!_logFrameSections) return 0;
        long now = Stopwatch.GetTimestamp();
        if (_frameSectionLastProcessEnd != 0)
        {
            long[] frame = _frameSectionTicksThisFrame;
            long presentation = _voxelPresentation?.ProfiledProcessTicks ?? 0;
            frame[(int)FrameSection.VoxelPresentationProcess] = presentation;
            long physics = 0;
            for (int i = (int)FrameSection.PhysicsHero; i <= (int)FrameSection.PhysicsCreaturesAndBots; i++) physics += frame[i];
            long between = now - _frameSectionLastProcessEnd;
            frame[(int)FrameSection.OutsideProcess] = Math.Max(0, between - physics - presentation);
            frame[(int)FrameSection.WholeFrame] = now - _frameSectionLastProcessStart;
            Rid viewport = GetViewport().GetViewportRid();
            frame[(int)FrameSection.RenderCpu] = MsToTicks(RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport) + RenderingServer.GetFrameSetupTimeCpu());
            int drawCalls = (int)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
            _drawCallsSum += drawCalls;
            _drawCallsWorst = Math.Max(_drawCallsWorst, drawCalls);
            _primitivesSum += (long)Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);

            int meshes = _voxelPresentation?.ProfiledMeshesApplied ?? 0;
            long whole = frame[(int)FrameSection.WholeFrame];
            float wholeMs = (float)(whole * (1000.0 / Stopwatch.Frequency));
            _windowFrameMsRing[_windowFrameSampleCount % WindowFrameSampleCapacity] = wholeMs;
            _windowFrameSampleCount++;
            _runFrameMsRing[_runFrameSampleCount % RunFrameSampleCapacity] = wholeMs;
            _runFrameSampleCount++;
            _runTotalFrames++;
            _runWholeFrameMsSum += wholeMs;
            if (wholeMs > _runWholeFrameMsWorst) _runWholeFrameMsWorst = wholeMs;
            if (whole > _slowestFrameTicks[(int)FrameSection.WholeFrame])
            {
                Array.Copy(frame, _slowestFrameTicks, frame.Length);
                _slowestFrameMeshes = meshes;
            }
            double tickMs = 1000.0 / Math.Max(1, Engine.PhysicsTicksPerSecond);
            if (whole > MsToTicks(tickMs))
            {
                _framesOverBudget++;
                _runFramesOverBudget++;
            }
            if (whole > MsToTicks(2 * tickMs))
            {
                _framesOverDoubleBudget++;
                _runFramesOverDoubleBudget++;
            }
            for (int i = 0; i < (int)FrameSection.Count; i++)
            {
                _frameSectionTicksSum[i] += frame[i];
                if (frame[i] > _frameSectionTicksWorst[i]) _frameSectionTicksWorst[i] = frame[i];
            }
            _frameSectionFrames++;
            _physicsStepsSum += _physicsStepsThisFrame;
            _physicsStepsWorst = Math.Max(_physicsStepsWorst, _physicsStepsThisFrame);
            _meshesAppliedSum += meshes;
            _meshesAppliedWorst = Math.Max(_meshesAppliedWorst, meshes);
        }
        Array.Clear(_frameSectionTicksThisFrame);
        if (!_renderTimeMeasureOn)
        {
            RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
            _renderTimeMeasureOn = true;
        }
        _frameSectionLastProcessStart = now;
        _physicsStepsThisFrame = 0;
        if (_voxelPresentation != null)
        {
            _voxelPresentation.ProfiledProcessTicks = 0;
            _voxelPresentation.ProfiledMeshesApplied = 0;
        }

        if (_frameSectionWindowStart == 0)
        {
            _frameSectionWindowStart = now;
            ResetFrameWindowAllocationCounters();
            if (_runStartTimestamp == 0)
            {
                _runStartTimestamp = now;
                _runAllocStart = _windowAllocatedBytesStart;
                _runGen0Start = _windowGen0Start;
                _runGen2Start = _windowGen2Start;
            }
        }
        double seconds = (now - _frameSectionWindowStart) / (double)Stopwatch.Frequency;
        if (seconds >= FrameSectionLogWindowSeconds && _frameSectionFrames > 0) LogFrameSections(now, seconds);
        _frameSectionLastAllocated = GC.GetAllocatedBytesForCurrentThread();
        return now;
    }

    /// <summary>Main thread, end of <c>_Process</c>: records the end of the frame update.</summary>
    private void EndFrameSections()
    {
        if (_logFrameSections) _frameSectionLastProcessEnd = Stopwatch.GetTimestamp();
    }

    /// <summary>Main thread, start of <c>_PhysicsProcess</c>: counts the physics steps of this frame.</summary>
    private long BeginPhysicsSections()
    {
        if (!_logFrameSections) return 0;
        _physicsStepsThisFrame++;
        _frameSectionLastAllocated = GC.GetAllocatedBytesForCurrentThread();
        return Stopwatch.GetTimestamp();
    }

    public override void _Notification(int what)
    {
        base._Notification(what);
        if (what == NotificationExitTree)
        {
            LogFrameProfilerShutdownSummary();
        }
    }

    private static void ComputeP95P99FromRing(float[] ring, int totalSamples, float[] scratch, out float p95Ms, out float p99Ms)
    {
        int count = Math.Min(totalSamples, ring.Length);
        if (count <= 0)
        {
            p95Ms = 0f;
            p99Ms = 0f;
            return;
        }
        Array.Copy(ring, 0, scratch, 0, count);
        Array.Sort(scratch, 0, count);
        int idx95 = Math.Clamp((int)Math.Ceiling(0.95 * count) - 1, 0, count - 1);
        int idx99 = Math.Clamp((int)Math.Ceiling(0.99 * count) - 1, 0, count - 1);
        p95Ms = scratch[idx95];
        p99Ms = scratch[idx99];
    }

    private void AppendBotDistances(System.Text.StringBuilder text)
    {
        double simBotDist = _simBotHarness != null ? _simBotHarness.BuildReport().TotalDistanceMeters : 0.0;
        double squadDist = 0.0;
        for (int i = 0; i < _simBotSquadHarnesses.Count; i++)
        {
            squadDist += _simBotSquadHarnesses[i].BuildReport().TotalDistanceMeters;
        }

        double glitchPatrolDist = 0.0;
        int glitchBots = 0;
        if (_glitchPatrolEngine != null && _glitchPatrolEngine.IsInitialized)
        {
            GlitchPatrolSnapshotFrame snap = _glitchPatrolEngine.LatestSnapshot;
            glitchBots = Math.Clamp(snap.ActiveBotCount, 0, snap.Bots.Length);
            for (int i = 0; i < glitchBots; i++)
            {
                glitchPatrolDist += snap.Bots[i].TotalDistanceMeters;
            }
        }

        text.Append($" TotalDistanceMeters: simBot={simBotDist:F2}m");
        if (_simBotSquadHarnesses.Count > 0)
        {
            text.Append($" simBotSquad={squadDist:F2}m (bots={_simBotSquadHarnesses.Count})");
        }
        text.Append($" glitchPatrol={glitchPatrolDist:F2}m (bots={glitchBots}).");
    }

    private void LogFrameProfilerShutdownSummary()
    {
        if (!_logFrameSections || _frameProfilerShutdownLogged) return;
        _frameProfilerShutdownLogged = true;

        long now = Stopwatch.GetTimestamp();
        if (_frameSectionFrames > 0 && _frameSectionWindowStart != 0)
        {
            double partialSeconds = Math.Max(0.001, (now - _frameSectionWindowStart) / (double)Stopwatch.Frequency);
            LogFrameSections(now, partialSeconds);
        }

        if (_runTotalFrames <= 0) return;

        double totalSeconds = _runStartTimestamp != 0
            ? Math.Max(0.001, (now - _runStartTimestamp) / (double)Stopwatch.Frequency)
            : 0.001;
        ComputeP95P99FromRing(_runFrameMsRing, _runFrameSampleCount, _runFrameMsScratch, out float runP95, out float runP99);
        double runMean = _runWholeFrameMsSum / _runTotalFrames;
        double tickMs = 1000.0 / Math.Max(1, Engine.PhysicsTicksPerSecond);
        long runAllocated = Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - _runAllocStart);
        int runGen0 = Math.Max(0, GC.CollectionCount(0) - _runGen0Start);
        int runGen2 = Math.Max(0, GC.CollectionCount(2) - _runGen2Start);

        var summary = new System.Text.StringBuilder();
        summary.Append($"[MainWorld] Frame profiler summary in {totalSeconds:F1} s: {_runTotalFrames} frames ({_runTotalFrames / totalSeconds:F1} fps), frameMs mean {runMean:F2} p95 {runP95:F2} p99 {runP99:F2} worst {_runWholeFrameMsWorst:F1}");
        if (_runFrameSampleCount > RunFrameSampleCapacity)
        {
            summary.Append($" (percentiles over last {RunFrameSampleCapacity} frames)");
        }
        summary.Append($", frames over {tickMs:F2} ms {_runFramesOverBudget}, over {2 * tickMs:F2} ms {_runFramesOverDoubleBudget}; main thread allocated {runAllocated / _runTotalFrames} B/frame; GC gen0 {runGen0} gen2 {runGen2}.");
        AppendBotDistances(summary);
        GD.Print(summary.ToString());
    }

    private void LogFrameSections(long now, double seconds)
    {
        double msPerTick = 1000.0 / Stopwatch.Frequency;
        int frames = _frameSectionFrames;
        ComputeP95P99FromRing(_windowFrameMsRing, _windowFrameSampleCount, _windowFrameMsScratch, out float windowP95, out float windowP99);
        double wholeMeanMs = _frameSectionTicksSum[(int)FrameSection.WholeFrame] * msPerTick / frames;
        double wholeWorstMs = _frameSectionTicksWorst[(int)FrameSection.WholeFrame] * msPerTick;
        double tickMs = 1000.0 / Math.Max(1, Engine.PhysicsTicksPerSecond);

        var text = new System.Text.StringBuilder();
        text.Append($"[MainWorld] Frame sections in {seconds:F0} s: {frames} frames ({frames / seconds:F1} fps), frameMs mean {wholeMeanMs:F2} p95 {windowP95:F2} p99 {windowP99:F2} worst {wholeWorstMs:F1}, load queue {_pendingChunkLoadCount}, physics steps/frame mean {(double)_physicsStepsSum / frames:F2} worst {_physicsStepsWorst}, meshes applied/frame mean {(double)_meshesAppliedSum / frames:F2} worst {_meshesAppliedWorst}, draw calls mean {_drawCallsSum / frames} worst {_drawCallsWorst}, primitives mean {_primitivesSum / frames}. mean/worst ms:");
        for (int i = 0; i < (int)FrameSection.Count; i++)
        {
            double mean = _frameSectionTicksSum[i] * msPerTick / frames;
            double worst = _frameSectionTicksWorst[i] * msPerTick;
            if (mean < 0.05 && worst < 1.0) continue; // the log shows only sections that cost time
            text.Append($" {(FrameSection)i}={mean:F2}/{worst:F1}");
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - _windowAllocatedBytesStart;
        text.Append($". Frames over {tickMs:F2} ms {_framesOverBudget}, over {2 * tickMs:F2} ms {_framesOverDoubleBudget}; main thread allocated {allocated / frames} B/frame; GC gen0 {GC.CollectionCount(0) - _windowGen0Start} gen2 {GC.CollectionCount(2) - _windowGen2Start}.");
        text.Append(" Allocated B/frame by section:");
        for (int i = 0; i < (int)FrameSection.Count; i++)
        {
            long bytesPerFrame = _frameSectionBytesSum[i] / frames;
            if (bytesPerFrame >= 64) text.Append($" {(FrameSection)i}={bytesPerFrame}");
        }
        text.Append('.');
        text.Append($" Slowest frame {_slowestFrameTicks[(int)FrameSection.WholeFrame] * msPerTick:F1} ms (meshes applied {_slowestFrameMeshes}):");
        for (int i = 0; i < (int)FrameSection.Count; i++)
        {
            double ms = _slowestFrameTicks[i] * msPerTick;
            if (ms >= 0.5) text.Append($" {(FrameSection)i}={ms:F1}");
        }
        text.Append('.');
        AppendBotDistances(text);
        GD.Print(text.ToString());

        Array.Clear(_slowestFrameTicks);
        Array.Clear(_frameSectionBytesSum);
        _slowestFrameMeshes = 0;
        _framesOverBudget = 0;
        _framesOverDoubleBudget = 0;
        ResetFrameWindowAllocationCounters();
        Array.Clear(_frameSectionTicksSum);
        Array.Clear(_frameSectionTicksWorst);
        _frameSectionFrames = 0;
        _windowFrameSampleCount = 0;
        _physicsStepsSum = 0;
        _physicsStepsWorst = 0;
        _meshesAppliedSum = 0;
        _meshesAppliedWorst = 0;
        _drawCallsSum = 0;
        _drawCallsWorst = 0;
        _primitivesSum = 0;
        _frameSectionWindowStart = now;
    }

    private void ResetFrameWindowAllocationCounters()
    {
        _windowAllocatedBytesStart = GC.GetAllocatedBytesForCurrentThread();
        _windowGen0Start = GC.CollectionCount(0);
        _windowGen2Start = GC.CollectionCount(2);
    }

    // --- Simulation worker sections (same --log-frame-sections arg); the worker writes and logs these, no other thread ---

    private enum WorkerSection
    {
        Streaming,
        Edits,
        Ecology,
        DesignationsAndBlueprints,
        Companions,
        Elves,
        Castle,
        Crab,
        SkyIsland,
        Colonists,
        TroglodytesFaithFoodTrade,
        FloraAndRequests,
        TurfAndFogOfWar,
        Hydrology,
        SunkenSea,
        WeatherAndNarrative,
        Detonate,
        Remesh,
        EvolutionAndPawns,
        GraduatedCoreSims,
        PhaseEAndProving,
        WorldDimensionsAndRelays,
        SnapshotCopyAndPublish,
        WholeTick,
        Count // buffer capacity of the counters
    }

    private const int WorkerLogWindowTicks = 600; // 10 s of 60 Hz worker ticks

    private readonly long[] _workerSectionTicksSum = new long[(int)WorkerSection.Count];
    private readonly long[] _workerSectionTicksWorst = new long[(int)WorkerSection.Count];
    private int _workerProfiledTicks;
    private long _workerTickAllocatedStart; // the worker can change thread between ticks (await), not inside one tick
    private long _workerAllocatedSum;

    /// <summary>Simulation worker: adds the time since <paramref name="start"/> to a worker section and returns the current timestamp.</summary>
    private long MarkWorkerSection(WorkerSection section, long start)
    {
        if (!_logFrameSections) return 0;
        long now = Stopwatch.GetTimestamp();
        long ticks = now - start;
        _workerSectionTicksSum[(int)section] += ticks;
        if (ticks > _workerSectionTicksWorst[(int)section]) _workerSectionTicksWorst[(int)section] = ticks;
        return now;
    }

    /// <summary>Simulation worker, start of a tick: returns the tick start timestamp, or 0 when the profiler is off.</summary>
    private long BeginWorkerTick()
    {
        _sfoWorkerAllocStart = GC.GetAllocatedBytesForCurrentThread();
        long sfoTickStart = Stopwatch.GetTimestamp();
        if (!_logFrameSections) return sfoTickStart;
        _workerTickAllocatedStart = _sfoWorkerAllocStart;
        return sfoTickStart;
    }

    /// <summary>Simulation worker, end of a tick: adds the whole tick and logs the window every <see cref="WorkerLogWindowTicks"/> ticks.</summary>
    private void EndWorkerTick(long tickStart)
    {
        long sfoEnd = Stopwatch.GetTimestamp();
        _sfoLastWorkerTickMs = (sfoEnd - tickStart) * 1000.0 / Stopwatch.Frequency;
        _sfoLastWorkerTickAllocBytes = Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - _sfoWorkerAllocStart);
        if (!_logFrameSections) return;
        MarkWorkerSection(WorkerSection.WholeTick, tickStart);
        _workerAllocatedSum += GC.GetAllocatedBytesForCurrentThread() - _workerTickAllocatedStart;
        if (++_workerProfiledTicks < WorkerLogWindowTicks) return;

        double msPerTick = 1000.0 / Stopwatch.Frequency;
        var text = new System.Text.StringBuilder();
        text.Append($"[MainWorld] Worker sections in {_workerProfiledTicks} ticks, allocated {_workerAllocatedSum / _workerProfiledTicks} B/tick, mean/worst ms:");
        for (int i = 0; i < (int)WorkerSection.Count; i++)
        {
            double mean = _workerSectionTicksSum[i] * msPerTick / _workerProfiledTicks;
            double worst = _workerSectionTicksWorst[i] * msPerTick;
            if (mean < 0.02 && worst < 1.0) continue; // the log shows only sections that cost time
            text.Append($" {(WorkerSection)i}={mean:F2}/{worst:F1}");
        }
        GD.Print(text.ToString());
        Array.Clear(_workerSectionTicksSum);
        Array.Clear(_workerSectionTicksWorst);
        _workerProfiledTicks = 0;
        _workerAllocatedSum = 0;
    }
}
