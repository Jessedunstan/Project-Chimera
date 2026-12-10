using Chimera.Core.Macro.Items;
using Chimera.Staging.ProceduralMagicSliders;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: brewing, strange moods, Malachor V shards and spells.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for brewing, strange moods, Malachor V shards and spells. Returns true when the verb was one of them.</summary>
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

            case "/malachor":
                if (_heroBackpack != null)
                {
                    for (int m = 0; m < 4; m++)
                    {
                        var shard = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.MalachorVShard, quality: SimItemQuality.Standard);
                        _heroBackpack.TryInsertItem(ref shard, out _);
                    }
                }
                _commandChat?.AddLogMessage($"[color=#e0f7fa]💎 Malachor V:[/color] Carried Malachor V mass = [b]{ComputeCarriedMalachorMassKg():F1} kg[/b] (magnetic buoyancy active in AabbVoxelCollider).");
                break;

            default:
                return false;
        }

        return true;
    }
}
