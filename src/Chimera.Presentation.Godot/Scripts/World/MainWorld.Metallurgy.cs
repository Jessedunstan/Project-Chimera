using System;
using Chimera.Core.Macro.Metallurgy;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat &amp; Forge Crucible bridge for DfMetallurgyEngine + DfSmeltingCrucible.
/// </summary>
public partial class MainWorld
{
    private bool TryHandleSmeltCommand(string verb, string[] parts)
    {
        if (verb != "/smelt" && verb != "/alloy")
            return false;

        if (parts.Length < 2 || parts[1].Equals("status", StringComparison.OrdinalIgnoreCase))
        {
            ReportCrucibleStatus();
            return true;
        }

        if (parts[1].Equals("list", StringComparison.OrdinalIgnoreCase))
        {
            _commandChat?.AddLogMessage("[color=#ffb74d]🔥 DF Alloy Crucible Recipes:[/color] copper, iron, bronze, bismuthbronze, brass, electrum, pigiron, steel, rosegold, sterlingsilver.");
            return true;
        }

        if (!DfMetallurgyEngine.TryParseAlloy(parts[1], out DfAlloyType alloy))
        {
            _commandChat?.AddLogMessage($"[color=#ef5350]⚠ Unknown alloy '{parts[1]}'.[/color] Try: /smelt list");
            return true;
        }

        if (_blastFurnaceStation.TryChargeAlloyCrucible(alloy))
        {
            var c = _blastFurnaceStation.AlloyCrucible;
            string fluxMsg = c.RequiresFlux ? $"Flux required (purity {c.FluxPurity:P0})" : "No flux required";
            _commandChat?.AddLogMessage($"[color=#ff7043]🔥 Charged Alloy Crucible:[/color] [b]{c.TargetAlloy}[/b] (Gate: {c.RequiredTemperatureUrist:F0}°U | Yield: {c.OutputBarYield} bars | {fluxMsg}). Pump bellows to heat!");
        }
        else
        {
            ReportCrucibleStatus();
        }
        return true;
    }

    private void ReportCrucibleStatus()
    {
        var c = _blastFurnaceStation.AlloyCrucible;
        if (!c.IsActive && !c.IsCompleted)
        {
            _commandChat?.AddLogMessage("[color=#90caf9]ℹ Alloy Crucible is idle.[/color] Use `/smelt bronze` (or `/smelt list`) to charge an alloy.");
            return;
        }

        string state = c.IsCompleted
            ? $"[color=#66bb6a]COMPLETE ({c.OutputBarYield}x {DfMetallurgyEngine.GetOutputMaterial(c.TargetAlloy)} in molds)[/color]"
            : c.InsufficientHeat
                ? $"[color=#ef5350]NEEDS HEAT ({c.CurrentTemperatureUrist:F0}°U / {c.RequiredTemperatureUrist:F0}°U)[/color]"
                : $"[color=#ffa726]SMELTING {c.ReactionProgress:P0}[/color]";
        _commandChat?.AddLogMessage($"[color=#ffb74d]🔥 Crucible #{c.CrucibleId} [{c.TargetAlloy}]:[/color] {state}");
    }
}
