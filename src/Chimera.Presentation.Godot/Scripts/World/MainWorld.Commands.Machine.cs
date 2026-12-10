using Godot;
using Chimera.Core.Macro.Minecarts;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: minecarts, gears, power, hoists and vertical shafts.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for minecarts, gears, power, hoists and vertical shafts. Returns true when the verb was one of them.</summary>
    private bool TryHandleMachineCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/rail":
            case "rail":
            case "/roller":
            case "roller":
                if (_activeRailCartIndex >= 0 && _activeRailCartIndex < _railPhysicsEngine.CartCount)
                {
                    ref var cart = ref _railPhysicsEngine.GetCart(_activeRailCartIndex);
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]🚂 Minecart Rail Dynamics:[/color] Cart #{cart.CartId} | Pos: ({cart.Position.X:F1},{cart.Position.Y:F1},{cart.Position.Z:F1}) | Speed: [b]{cart.Speed:F2} m/s[/b] | Mass: [b]{cart.TotalMassKg:F0} kg[/b] | OnRail: {cart.IsOnRail == 1} | Derail Risk: {cart.DerailmentRisk * 100:F0}%");
                    TriggerAlertBanner($"🚂 Minecart Speed: {cart.Speed:F1} m/s ({cart.TotalMassKg:F0} kg)", 3.5f, new Color(0.9f, 0.8f, 0.2f));
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]🚂 Minecart Rail Dynamics:[/color] Rail Network active with {_railPhysicsEngine.CartCount} carts (Critical Derail Speed: {MinecartRailPhysicsEngine.CriticalDerailmentSpeed:F1} m/s).");
                }
                break;

            case "/clutch":
            case "clutch":
            case "/gear":
            case "gear":
                TriggerToggleGearClutch();
                break;

            case "/power":
            case "power":
                if (_mechanicalPresenter != null)
                {
                    _commandChat?.AddLogMessage($"[color=#ffd700]⚙ DF Mechanical Power Grid:[/color] {_mechanicalPresenter.PowerGrid.TotalPowerGenerated} Power Generated / {_mechanicalPresenter.PowerGrid.TotalPowerLoad} Load | Operational: {_mechanicalPresenter.PowerGrid.IsGridOperational} | Clutch: {(!_mechanicalPresenter.IsClutchDisengaged ? "Engaged" : "Disengaged")}");
                }
                break;

            case "/cart":
            case "cart":
            case "/ride":
            case "ride":
            case "/minecart":
            case "minecart":
                TriggerToggleMinecartRide();
                break;

            case "/hoist":
            case "hoist":
            case "/winch":
            case "winch":
                ToggleCableHoistWinch();
                break;

            case "/shaft":
            case "shaft":
            case "/chute":
            case "chute":
            case "/elevator":
            case "elevator":
                _verticalShaftRouter.FindOptimalVerticalRoute(64, -64, 80.0f, out var shaftPlan);
                _commandChat?.AddLogMessage($"[color=#8d6e63]🪜 Vertical Shaft Navigation:[/color] Registered Shafts: {_verticalShaftRouter.ShaftCount} | Route 64 -> -64: {shaftPlan.HopCount} hops in {shaftPlan.TotalDurationSeconds:F1}s ({shaftPlan.TotalEnergyCostJoules / 1000f:F1} kJ). 0-Alloc Routing Active.");
                TriggerAlertBanner($"🪜 Vertical Shafts: {_verticalShaftRouter.ShaftCount} shafts | 64->-64 in {shaftPlan.TotalDurationSeconds:F1}s", 3.0f, new Color(0.7f, 0.4f, 0.9f));
                break;

            default:
                return false;
        }

        return true;
    }
}
