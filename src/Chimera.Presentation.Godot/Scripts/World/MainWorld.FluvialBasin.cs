using System;
using Chimera.Core.Macro.Hydrology;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Regional D8 drainage basin and stream-power incision bridge for DfFluvialBasinEngine.
/// </summary>
public partial class MainWorld
{
    private DfFluvialBasinEngine? _fluvialBasin;
    private int _fluvialOriginX;
    private int _fluvialOriginZ;
    private const int FluvialCellStepMeters = 8;

    private void InitializeFluvialBasin(int originX, int originZ, int gridSize = 32)
    {
        _fluvialOriginX = originX;
        _fluvialOriginZ = originZ;

        var basin = new DfFluvialBasinEngine(gridSize, gridSize);
        for (int z = 0; z < gridSize; z++)
        {
            for (int x = 0; x < gridSize; x++)
            {
                int wx = originX + x * FluvialCellStepMeters;
                int wz = originZ + z * FluvialCellStepMeters;
                basin.GetCell(x, z).Elevation = _stratigraphy.GetSurfaceElevation(wx, wz);
            }
        }

        basin.ComputeDrainageBasins(basinThresholdSliderVal: 0.5f);
        basin.StepErosion(erosionSliderVal: 0.5f, dtYears: 500.0f);
        _fluvialBasin = basin;
    }

    private bool TryHandleFluvialCommand(string verb, string[] parts)
    {
        if (verb != "/basin" && verb != "/fluvial") return false;
        if (_fluvialBasin == null) return true;

        int riverCells = 0;
        float maxFlow = 0f;
        float maxDepth = 0f;
        for (int z = 0; z < _fluvialBasin.Length; z++)
        {
            for (int x = 0; x < _fluvialBasin.Width; x++)
            {
                ref readonly var c = ref _fluvialBasin.GetCell(x, z);
                if (c.IsRiver) riverCells++;
                if (c.FlowAccumulation > maxFlow) maxFlow = c.FlowAccumulation;
                if (c.ChannelDepth > maxDepth) maxDepth = c.ChannelDepth;
            }
        }

        var hero = _cameraController?.HeroPosition ?? global::Godot.Vector3.Zero;
        int hx = Math.Clamp(((int)hero.X - _fluvialOriginX) / FluvialCellStepMeters, 0, _fluvialBasin.Width - 1);
        int hz = Math.Clamp(((int)hero.Z - _fluvialOriginZ) / FluvialCellStepMeters, 0, _fluvialBasin.Length - 1);
        ref readonly var local = ref _fluvialBasin.GetCell(hx, hz);

        _commandChat?.AddLogMessage($"[color=#4dd0e1]🌊 Fluvial Drainage Basin ({_fluvialBasin.Width}x{_fluvialBasin.Length} @ {FluvialCellStepMeters}m):[/color] River cells: {riverCells} | Max flow: {maxFlow:F1} | Max canyon incision: {maxDepth:F2}m | Hero cell: flow={local.FlowAccumulation:F1}, depth={local.ChannelDepth:F2}m, river={local.IsRiver}");
        return true;
    }
}
