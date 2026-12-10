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

    public ChunkStreamingSettings(int chunkLoadsPerTick, int chunkUnloadsPerTick, int surfaceBandMarginChunks, int offBandVerticalWeight,
        int teleportPrewarmRadiusChunks, int teleportPrewarmMaxFrameWaitMs)
    {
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
        (int)bank.GetSliderValue(SliderId.TeleportPrewarmMaxFrameWaitMs));

    /// <summary>The settings from the registered slider defaults.</summary>
    public static ChunkStreamingSettings Default { get; } = FromBank(new ContinuousParameterBank());
}
