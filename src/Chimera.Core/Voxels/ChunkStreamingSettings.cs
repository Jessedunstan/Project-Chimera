using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Voxels;

/// <summary>
/// Slider values for chunk streaming and the teleport prewarm (sliders 701 to 706). Read once from a <see cref="ContinuousParameterBank"/>.
/// </summary>
public readonly struct ChunkStreamingSettings
{
    /// <summary>Maximum chunks that the simulation worker generates in one streaming tick.</summary>
    public readonly int ChunkLoadsPerTick;

    /// <summary>Maximum chunks that the simulation worker unloads in one streaming tick.</summary>
    public readonly int ChunkUnloadsPerTick;

    /// <summary>Chunks above and below the surface band that load with the band.</summary>
    public readonly int SurfaceBandMarginChunks;

    /// <summary>Load priority cost for each squared chunk of vertical distance outside the surface band.</summary>
    public readonly int OffBandVerticalWeight;

    /// <summary>Chunk radius around the teleport destination that loads before the Hero moves (the collision chunks).</summary>
    public readonly int TeleportPrewarmRadiusChunks;

    /// <summary>Longest time that the main thread waits for the teleport prewarm in one frame. After it, the Hero waits in place.</summary>
    public readonly int TeleportPrewarmMaxFrameWaitMs;

    /// <summary>
    /// Chunk generation threads. 1 (the slider default) is the single-thread path of the simulation worker; no pool
    /// threads start. 0 on the slider is the opt-in auto value. More than 1 runs the pure per-chunk
    /// generation on a <see cref="ChunkGenerationPool"/>; the simulation worker still inserts the chunks in the streamer order.
    /// </summary>
    public readonly int GenerationThreads;

    /// <summary>Most generation threads that the slider value 0 (from the processor count) gives.</summary>
    public const int MaxAutoGenerationThreads = 4;

    public ChunkStreamingSettings(int chunkLoadsPerTick, int chunkUnloadsPerTick, int surfaceBandMarginChunks, int offBandVerticalWeight,
        int teleportPrewarmRadiusChunks, int teleportPrewarmMaxFrameWaitMs, int generationThreads = 1)
    {
        GenerationThreads = Math.Max(1, generationThreads);
        ChunkLoadsPerTick = chunkLoadsPerTick;
        ChunkUnloadsPerTick = chunkUnloadsPerTick;
        SurfaceBandMarginChunks = surfaceBandMarginChunks;
        OffBandVerticalWeight = offBandVerticalWeight;
        TeleportPrewarmRadiusChunks = teleportPrewarmRadiusChunks;
        TeleportPrewarmMaxFrameWaitMs = teleportPrewarmMaxFrameWaitMs;
    }

    public static ChunkStreamingSettings FromBank(ContinuousParameterBank bank) => new(
        (int)bank.GetSliderValue(SliderId.StreamingChunkLoadsPerTick),
        (int)bank.GetSliderValue(SliderId.StreamingChunkUnloadsPerTick),
        (int)bank.GetSliderValue(SliderId.StreamingSurfaceBandMargin),
        (int)bank.GetSliderValue(SliderId.StreamingOffBandVerticalWeight),
        (int)bank.GetSliderValue(SliderId.TeleportPrewarmRadiusChunks),
        (int)bank.GetSliderValue(SliderId.TeleportPrewarmMaxFrameWaitMs),
        ResolveGenerationThreads((int)bank.GetSliderValue(SliderId.StreamingGenerationThreads), Environment.ProcessorCount));

    /// <summary>
    /// Slider value 0 means: half of the processors (the simulation worker, the main thread and the renderer need the
    /// rest), at least 1 and at most <see cref="MaxAutoGenerationThreads"/>. Any other value is used as given (at least 1).
    /// </summary>
    public static int ResolveGenerationThreads(int sliderValue, int processorCount) =>
        sliderValue > 0 ? sliderValue : Math.Clamp(processorCount / 2, 1, MaxAutoGenerationThreads);

    /// <summary>The settings from the registered slider defaults.</summary>
    public static ChunkStreamingSettings Default { get; } = FromBank(new ContinuousParameterBank());
}
