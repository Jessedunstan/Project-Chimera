using System;
using System.Diagnostics;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame profiler for capture runs. With <c>--log-frame-sections</c>, the log shows the mean and the worst
/// wall time of each top-level section of <c>_Process</c> and <c>_PhysicsProcess</c> for each 10 s window.
/// The time of a section is summed over one frame (physics can step more than once in a frame).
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
        MeshHandoff,
        StreamingDiagnostics,
        PawnRendersAndSpeech,
        HeroInputIntent,
        MinecartRiding,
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

    private bool _logFrameSections;
    private readonly long[] _frameSectionTicksThisFrame = new long[(int)FrameSection.Count];
    private readonly long[] _frameSectionTicksSum = new long[(int)FrameSection.Count];
    private readonly long[] _frameSectionTicksWorst = new long[(int)FrameSection.Count];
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

    private static long MsToTicks(double ms) => (long)(ms * Stopwatch.Frequency / 1000.0);

    /// <summary>Adds the time since <paramref name="start"/> to a section and returns the current timestamp for the next section.</summary>
    private long MarkFrameSection(FrameSection section, long start)
    {
        if (!_logFrameSections) return 0;
        long now = Stopwatch.GetTimestamp();
        _frameSectionTicksThisFrame[(int)section] += now - start;
        return now;
    }

    /// <summary>Main thread, start of <c>_Process</c>: closes the previous frame and adds it to the window.</summary>
    private long BeginFrameSections()
    {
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

            for (int i = 0; i < (int)FrameSection.Count; i++)
            {
                _frameSectionTicksSum[i] += frame[i];
                if (frame[i] > _frameSectionTicksWorst[i]) _frameSectionTicksWorst[i] = frame[i];
            }
            _frameSectionFrames++;
            _physicsStepsSum += _physicsStepsThisFrame;
            _physicsStepsWorst = Math.Max(_physicsStepsWorst, _physicsStepsThisFrame);
            int meshes = _voxelPresentation?.ProfiledMeshesApplied ?? 0;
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

        if (_frameSectionWindowStart == 0) _frameSectionWindowStart = now;
        double seconds = (now - _frameSectionWindowStart) / (double)Stopwatch.Frequency;
        if (seconds >= FrameSectionLogWindowSeconds && _frameSectionFrames > 0) LogFrameSections(now, seconds);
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
        return Stopwatch.GetTimestamp();
    }

    private void LogFrameSections(long now, double seconds)
    {
        double msPerTick = 1000.0 / Stopwatch.Frequency;
        int frames = _frameSectionFrames;
        var text = new System.Text.StringBuilder();
        text.Append($"[MainWorld] Frame sections in {seconds:F0} s: {frames} frames ({frames / seconds:F1} fps), load queue {_pendingChunkLoadCount}, physics steps/frame mean {(double)_physicsStepsSum / frames:F2} worst {_physicsStepsWorst}, meshes applied/frame mean {(double)_meshesAppliedSum / frames:F2} worst {_meshesAppliedWorst}, draw calls mean {_drawCallsSum / frames} worst {_drawCallsWorst}, primitives mean {_primitivesSum / frames}. mean/worst ms:");
        for (int i = 0; i < (int)FrameSection.Count; i++)
        {
            double mean = _frameSectionTicksSum[i] * msPerTick / frames;
            double worst = _frameSectionTicksWorst[i] * msPerTick;
            if (mean < 0.05 && worst < 1.0) continue; // the log shows only sections that cost time
            text.Append($" {(FrameSection)i}={mean:F2}/{worst:F1}");
        }
        GD.Print(text.ToString());

        Array.Clear(_frameSectionTicksSum);
        Array.Clear(_frameSectionTicksWorst);
        _frameSectionFrames = 0;
        _physicsStepsSum = 0;
        _physicsStepsWorst = 0;
        _meshesAppliedSum = 0;
        _meshesAppliedWorst = 0;
        _drawCallsSum = 0;
        _drawCallsWorst = 0;
        _primitivesSum = 0;
        _frameSectionWindowStart = now;
    }
}
