using Godot;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command line slider overrides: <c>--slider=&lt;SliderIdName&gt;=&lt;value&gt;</c> (repeatable, any position).
/// Read at the start of <c>_Ready</c>, before the simulation worker starts. The overrides go into one bank; the chunk
/// streaming settings (sliders 701-707), the market economy settings (sliders 1030-1049), the fate, host and auto-save settings (sliders 1090-1109 and 1017) and the block look (sliders 1110-1116) are read from it. Other settings still read their slider defaults.
/// </summary>
public partial class MainWorld
{
    private readonly ContinuousParameterBank _commandLineSliderBank = new();

    private void ApplyCommandLineSliderOverrides()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (string arg in allArgs)
        {
            if (!SliderOverrideArgument.IsSliderArgument(arg)) continue;
            if (!SliderOverrideArgument.TryParse(arg, out SliderId id, out float value, out string error))
            {
                GD.PrintErr($"[MainWorld] Slider override ignored: {error}");
                continue;
            }

            _commandLineSliderBank.SetSliderValue(id, value);
            bool readHere = (id >= SliderId.StreamingChunkLoadsPerTick && id <= SliderId.StreamingGenerationThreads)
                || (id >= SliderId.MarketProductionValuePerPerson && id <= SliderId.MarketCoastPostPopulationShare)
                || (id >= SliderId.AfterlifeEnabled && id <= SliderId.AutoSaveTrappedSeconds) || id == SliderId.AfterlifeHostKnockoutConsciousness
                || (id >= SliderId.VoxelLookFaceVariation && id <= SliderId.VoxelLookDetailRange);
            if (readHere) GD.Print($"[MainWorld] Slider override applied: {id} = {value}.");
            else GD.PrintErr($"[MainWorld] Slider override {id} = {value} is set, but only the chunk streaming sliders 701-707, the market sliders 1030-1049, the fate sliders 1090-1109 and 1017 and the block look sliders 1110-1116 read the command line bank. It has no effect.");
        }

        _streamingSettings = ChunkStreamingSettings.FromBank(_commandLineSliderBank);
    }
}
