using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.History;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Trade and diplomacy.
/// </summary>
public partial class MainWorld
{
    private void StepTradeAndDiplomacyWorker(ulong microTick)
    {
        DwarvenTradeDepotStation.StepSimulation(ref _tradeDepotState, 1.0f / 60.0f);

        if (_treesFelledCount > _lastEvaluatedTreesFelled)
        {
            DfTradeAndDiplomacyEngine.AccumulateIncrementalLoggingFriction(
                ref _elvenDiplomaticFriction,
                DfEntityEthicProfile.CreateElvenEthics(),
                _lastEvaluatedTreesFelled,
                _treesFelledCount,
                allowedTreeQuota: 20);
            _lastEvaluatedTreesFelled = _treesFelledCount;
        }

        if (_elvenEngine != null)
        {
            DrainElvenCaravanOutcomes(_elvenEngine);
            if (_tradeDepotState.ActiveSeason == DfCaravanSeason.SpringElves)
            {
                DfTradeAndDiplomacyEngine.SyncElvenGroveCaravan(_elvenEngine, ref _activeCaravan, ref _activeTradeAgreement, ref _elvenDiplomaticFriction);
            }
        }

        if (_tradeDepotState.ActiveSeason == DfCaravanSeason.SpringElves)
        {
            DwarvenTradeDepotStation.SyncWithDiplomacy(ref _tradeDepotState, in _activeCaravan, in _activeTradeAgreement, _elvenDiplomaticFriction);
        }

        if (!_isAtWarWithElves && DfTradeAndDiplomacyEngine.IsStateOfWar(_elvenDiplomaticFriction))
        {
            _isAtWarWithElves = true;
            _historicalLedger?.RecordEvent(HistoricalEventType.WarDeclared, 100 + (long)(microTick / 600), 1, 2, (int)_tradeDepotState.AnchorPosition.X, (int)_tradeDepotState.AnchorPosition.Y, (int)_tradeDepotState.AnchorPosition.Z, "Elven Retreat".AsSpan());
            _lastMiningFeedback = $"WAR DECLARED! Elven logging/trade friction reached {_elvenDiplomaticFriction:F0}/100!";
        }
    }

    private void HandleTradeCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "elven")
        {
            if (_isAtWarWithElves)
            {
                _commandChat?.AddLogMessage("[color=#ff5252]⚔ STATE OF WAR:[/color] Elven Retreat refuses all caravans while at war!");
                return;
            }
            if (_elvenEngine != null && _elvenEngine.Population <= 0)
            {
                _commandChat?.AddLogMessage("[color=#ff5252]🌿 Elven Grove:[/color] No living elves remain in the grove to dispatch a caravan.");
                return;
            }
            DwarvenTradeDepotStation.ArriveCaravan(ref _tradeDepotState, DfCaravanSeason.SpringElves);
            _activeCaravan = new DfCaravanRecord(2, DfCaravanSeason.SpringElves, 3500.0f) { DiplomaticFriction = _elvenDiplomaticFriction };
            _activeMerchantEthics = _elvenEngine?.Culture.Ethics ?? DfEntityEthicProfile.CreateElvenEthics();
            _commandChat?.AddLogMessage($"[color=#81c784]🌿 Elven Caravan Arrived:[/color] NatureSanctity = {_activeMerchantEthics.NatureSanctity:F2} (Wood goods strictly taboo! Grove friction: {_elvenDiplomaticFriction:F1}).");
            return;
        }
        if (sub == "dwarf")
        {
            DwarvenTradeDepotStation.ArriveCaravan(ref _tradeDepotState, DfCaravanSeason.AutumnDwarves);
            _activeCaravan = new DfCaravanRecord(3, DfCaravanSeason.AutumnDwarves, 6000.0f);
            _activeMerchantEthics = DfEntityEthicProfile.CreateDwarvenEthics();
            _commandChat?.AddLogMessage("[color=#ffd54f]⚒ Dwarven Caravan Arrived:[/color] Prizes Ale, Steel & Gems.");
            return;
        }
        if (sub == "human")
        {
            DwarvenTradeDepotStation.ArriveCaravan(ref _tradeDepotState, DfCaravanSeason.WinterHumans);
            _activeCaravan = new DfCaravanRecord(4, DfCaravanSeason.WinterHumans, 5000.0f);
            _activeMerchantEthics = DfEntityEthicProfile.CreateHumanEthics();
            _commandChat?.AddLogMessage("[color=#90caf9]🏰 Human Caravan Arrived:[/color] Pragmatic trade terms active.");
            return;
        }
        if (sub == "offer" || sub == "barter")
        {
            TriggerTradeDepotInteraction(offeredOnPurpose: true);
            return;
        }

        _commandChat?.AddLogMessage($"[color=#ffd54f]⚖ Trade & Diplomacy:[/color] {_tradeDepotState.ActiveSeason} [{_tradeDepotState.CaravanStatus}] | Depot: {_tradeDepotState.TotalDepotValue:F0}☼ | Trees Felled: {_treesFelledCount} | Elven Friction: {_elvenDiplomaticFriction:F1}/100 {(_isAtWarWithElves ? "[WAR]" : "")}");
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /trade <elven|dwarf|human|offer|status>[/color]");
    }
}
