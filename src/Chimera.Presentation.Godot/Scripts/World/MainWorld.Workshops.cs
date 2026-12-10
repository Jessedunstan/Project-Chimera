using Chimera.Core.Macro.Brewing;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Micro.Mental;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Brewing and artifact workshops, and the mood command.
/// </summary>
public partial class MainWorld
{
    private void StepBrewingAndArtifactWorkshops(ulong microTick)
    {
        const float dt = 1.0f / 60.0f;
        _heroSecondsSinceLastDrink += dt;

        // Couple fermentation vats to real Alembic / ambient cavern temperature
        float tempUrist = _alembicStation.TemperatureUrist > 9000f
            ? _alembicStation.TemperatureUrist
            : DfBrewingEngine.OptimalFermentTempUrist;

        for (int i = 0; i < _dfBrewingVats.Length; i++)
        {
            _dfBrewingVats[i].CurrentTemperatureUrist = tempUrist;
            DfBrewingEngine.StepVat(ref _dfBrewingVats[i], dt);
        }

        int prevCount = _craftedArtifactCount;
        DfArtifactWorkshopEngine.Step(_strangeMoods, _craftedArtifacts, ref _craftedArtifactCount, microTick);
        if (_craftedArtifactCount > prevCount)
        {
            ref readonly var art = ref _craftedArtifacts[_craftedArtifactCount - 1];
            var artItem = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.CraftedArtifact, quality: SimItemQuality.Artifact);
            _heroBackpack?.TryInsertItem(ref artItem, out _);
            DwarvenTradeDepotStation.DepositItem(ref _tradeDepotState, (ushort)TradeCommodityKind.MasterworkArtifact, 1, art.TotalValue, 3.2f);
            _lastMiningFeedback = $"STRANGE MOOD ARTIFACT! Forged '{art.Name}' (Value: {art.TotalValue:F0}☼, Material #{art.PrimaryMaterialId})";
        }

        for (int m = 0; m < _strangeMoods.Length; m++)
        {
            ref var mood = ref _strangeMoods[m];
            if (mood.InsanityResult != DfInsanityType.None && _colonistMental != null && !_colonistMental.IsInMentalBreak)
            {
                var tier = mood.InsanityResult == DfInsanityType.Berserk ? StagedBreakTier.Extreme : StagedBreakTier.Major;
                _colonistMental.TriggerMentalBreak(tier, (long)microTick, in _colonistProfile);
                if (_creatureAgents.Length > 4)
                {
                    _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(_creatureAgents[4].EntityId, $"😵 \"{mood.InsanityResult}! The artifact demands drove me mad!\"", "Insult", 4.0f));
                }
            }
        }
    }

    private void HandleBrewCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "draw")
        {
            int drawnTotal = 0;
            for (int i = 0; i < _dfBrewingVats.Length; i++)
            {
                if (_dfBrewingVats[i].IsCompleted)
                {
                    if (!_heroInventoryCommands.HasRoomFor(_dfBrewingVats[i].OutputDrinkUnits))
                    {
                        ShowHeroInventoryBusy(); // the vat keeps its drinks
                        break;
                    }
                    var arch = DfBrewingEngine.MapBeverageToArchetype(_dfBrewingVats[i].BeverageType);
                    for (int u = 0; u < _dfBrewingVats[i].OutputDrinkUnits; u++)
                    {
                        var item = SimItemOwnershipEngine.CreateInstance(arch, quality: SimItemQuality.Standard);
                        _heroInventoryCommands.EnqueueInsert(InventoryTagBrewDraw, in item); // the worker owns the backpack
                    }
                    drawnTotal += _dfBrewingVats[i].OutputDrinkUnits;
                    _dfBrewingVats[i] = DfBrewingEngine.CreateVat((uint)(i + 1), _dfBrewingVats[i].BeverageType, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
                }
            }
            _commandChat?.AddLogMessage($"[color=#ffd700]🍺 /brew draw:[/color] Bottled {drawnTotal} dwarven drinks into backpack!");
            return;
        }
        if (sub is "wine" or "beer" or "ale" or "rum")
        {
            var bev = sub switch
            {
                "wine" => DfBeverageType.DwarvenWine,
                "beer" => DfBeverageType.DwarvenBeer,
                "rum" => DfBeverageType.DwarvenRum,
                _ => DfBeverageType.DwarvenAle
            };
            int idx = (int)bev % _dfBrewingVats.Length;
            _dfBrewingVats[idx] = DfBrewingEngine.CreateVat((uint)(idx + 1), bev, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
            _commandChat?.AddLogMessage($"[color=#ffd700]🍺 /brew {sub}:[/color] Started fermenting {bev} in Vat #{idx + 1}.");
            return;
        }

        for (int i = 0; i < _dfBrewingVats.Length; i++)
        {
            ref readonly var v = ref _dfBrewingVats[i];
            _commandChat?.AddLogMessage($"[color=#ffd54f]Vat #{v.VatId}:[/color] {v.BeverageType} | Progress: {v.FermentationProgress * 100f:F0}% | Done: {v.IsCompleted} | Temp: {v.CurrentTemperatureUrist:F0}°U");
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /brew <wine|beer|ale|rum|draw>[/color]");
    }

    private void HandleMoodCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "trigger")
        {
            _strangeMoods[0] = new DfStrangeMoodState(
                crafterEntityId: (uint)(_creatureAgents.Length > 4 ? _creatureAgents[4].EntityId : 201u),
                moodType: DfStrangeMoodType.Fey,
                demandsRequired: DfCraftingDemandFlags.MetalBars | DfCraftingDemandFlags.CutGems,
                startMicroTick: _currentSimMicroTick,
                timeoutTicks: 18000);
            _commandChat?.AddLogMessage("[color=#ce93d8]✨ /mood trigger:[/color] Artisan entered a [b]Fey Strange Mood[/b]! Demands: MetalBars + CutGems.");
            return;
        }
        if (sub == "fulfill")
        {
            _strangeMoods[0].DemandsSatisfied = _strangeMoods[0].DemandsRequired;
            _commandChat?.AddLogMessage("[color=#ffd700]✨ /mood fulfill:[/color] Workshop demands satisfied! Artifact forging imminent.");
            return;
        }

        ref readonly var m = ref _strangeMoods[0];
        _commandChat?.AddLogMessage($"[color=#ce93d8]Strange Mood:[/color] {m.MoodType} | Demands: {m.DemandsSatisfied}/{m.DemandsRequired} | Completed: {m.IsCompleted} | Artifacts Forged: {_craftedArtifactCount}");
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /mood <trigger|fulfill|status>[/color]");
    }
}
