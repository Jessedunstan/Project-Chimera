namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: the drawbridge, siege engines and trade.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for the drawbridge, siege engines and trade. Returns true when the verb was one of them.</summary>
    private bool TryHandleSiegeCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/bridge":
            case "/drawbridge":
                HandleBridgeCommand(parts);
                break;

            case "/siege":
            case "/catapult":
            case "/ballista":
                HandleSiegeCommand(parts);
                break;

            case "/trade":
                HandleTradeCommand(parts);
                break;

            case "/diplomacy":
                TryHandleDiplomacyCommand(verb, parts);
                break;

            case "/market":
                HandleMarketCommand(parts);
                break;

            default:
                return false;
        }

        return true;
    }
}
