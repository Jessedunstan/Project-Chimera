using Chimera.Core.MathEngine;

namespace Chimera.Core.Voxels;

/// <summary>
/// Slider values for chunk streaming (sliders 701 to 704). Read once from a <see cref="ContinuousParameterBank"/>.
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

    public ChunkStreamingSettings(int chunkLoadsPerTick, int chunkUnloadsPerTick, int surfaceBandMarginChunks, int offBandVerticalWeight)
    {
        ChunkLoadsPerTick = chunkLoadsPerTick;
        ChunkUnloadsPerTick = chunkUnloadsPerTick;
        SurfaceBandMarginChunks = surfaceBandMarginChunks;
        OffBandVerticalWeight = offBandVerticalWeight;
    }

    public static ChunkStreamingSettings FromBank(ContinuousParameterBank bank) => new(
        (int)bank.GetSliderValue(SliderId.StreamingChunkLoadsPerTick),
        (int)bank.GetSliderValue(SliderId.StreamingChunkUnloadsPerTick),
        (int)bank.GetSliderValue(SliderId.StreamingSurfaceBandMargin),
        (int)bank.GetSliderValue(SliderId.StreamingOffBandVerticalWeight));

    /// <summary>The settings from the registered slider defaults.</summary>
    public static ChunkStreamingSettings Default { get; } = FromBank(new ContinuousParameterBank());
}
