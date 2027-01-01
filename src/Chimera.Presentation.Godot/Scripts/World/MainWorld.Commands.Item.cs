using Chimera.Core.Macro.Items;
using Chimera.Staging.ProceduralMagicSliders;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: brewing, strange moods, Shattered Spires shards, spells and rune enchanting.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for brewing, strange moods, Shattered Spires shards, spells and rune enchanting. Returns true when the verb was one of them.</summary>
    private bool TryHandleItemCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/brew":
            case "/brewing":
                HandleBrewCommand(parts);
                break;

            case "/mood":
            case "/artifact":
                HandleMoodCommand(parts);
                break;

            case "/myth":
            case "/pantheon":
                HandleMythCommand(parts);
                break;

            case "/research":
            case "/workshop":
                HandleResearchCommand(parts);
                break;

            case "/spellpower":
            case "spellpower":
            case "/spells":
            case "spells":
                if (_arcaneHotbarController != null)
                {
                    ref readonly var sp = ref _arcaneHotbarController.ActiveSpellTensor;
                    var pwr = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in sp, _spellMasteryRecord.HydromancyMastery);
                    string name = ProceduralSpellTensorEngine.GenerateProceduralSpellName(in sp);
                    _commandChat?.AddLogMessage($"[color=#ba68c8]🔮 Procedural Magic Sliders:[/color] \"{name}\" | Thermodynamic Power: {pwr.ThermodynamicPowerWatts / 1000f:F1} kW | Draw: {pwr.InstantaneousManaPerSec:F2} mana/s | Hazard: {pwr.Hazard}");
                }
                break;

            case "/enchant":
                HandleEnchantCommand(parts);
                break;

            case "/smelt":
            case "/alloy":
                TryHandleSmeltCommand(verb, parts);
                break;

            case "/spires":
                // The worker inserts the shards; the mass message shows when the last result arrives (MainWorld.HeroInventory.cs).
                const int MalachorShardsGiven = 4; // shards that the debug command gives
                if (!_heroInventoryCommands.HasRoomFor(MalachorShardsGiven))
                {
                    ShowHeroInventoryBusy();
                    break;
                }
                for (int m = 0; m < MalachorShardsGiven; m++)
                {
                    var shard = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.ShatteredSpireShard, quality: SimItemQuality.Standard);
                    _heroInventoryCommands.EnqueueInsert(m == MalachorShardsGiven - 1 ? InventoryTagMalachorLastShard : InventoryTagMalachorShard, in shard);
                }
                break;

            default:
                return false;
        }

        return true;
    }
}
