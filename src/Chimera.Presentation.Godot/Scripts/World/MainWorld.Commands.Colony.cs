namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: colonist logistics, blueprints, stockpiles and elves.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for colonist logistics, blueprints, stockpiles and elves. Returns true when the verb was one of them.</summary>
    private bool TryHandleColonyCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/logistics":
            case "logistics":
                if (_colonistLogistics != null && TryGetLeadColonistSnapshot(out var lead))
                {
                    _commandChat?.AddLogMessage($"[color=#00e676]📦 DF Colonist Logistics (256 Active):[/color] Reserved Bins: {_colonistLogistics.StockpilePool.CountReserved()}/{_colonistLogistics.StockpilePool.Capacity} | Lead Action: {(Chimera.Core.Logistics.ColonistUtilityAction)lead.ActiveAction} | Speed: {lead.EffectiveWalkSpeedMps:F2} m/s | Carry: {lead.CarriedMassKg:F1}kg");
                }
                break;

            case "/blueprint":
            case "/build":
                HandleBlueprintCommand(parts);
                break;

            case "/stockpile":
            case "/crew":
                HandleStockpileCommand(parts);
                break;

            case "/elves":
            case "/elf":
                HandleElvesCommand(parts);
                break;

            default:
                return false;
        }

        return true;
    }
}
