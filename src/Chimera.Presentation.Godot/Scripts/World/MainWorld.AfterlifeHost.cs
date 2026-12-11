using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Society;
using Chimera.Narrative;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The host body of the spirit path (<see cref="HeroHostRules"/>): a strike that reaches the player hurts the body that
/// the player has now (the Hero, the host companion, or nobody for a free spirit). The host's own health sets the work
/// speed of the tools. A host that dies or is knocked out throws the spirit out. /fate host [name] shows a host body.
/// The simulation worker owns every health set; the main thread reads the copies from the end of the last tick.
/// </summary>
public partial class MainWorld
{
    private HeroHostSettings _hostSettings; // slider 1017 (SetupHeroFate)

    // Simulation worker -> main thread: a copy of the health set of each companion after each tick.
    private readonly PublishedValue<PawnHealthSet>[] _companionHealthView = CreateCompanionHealthSlots();

    private static PublishedValue<PawnHealthSet>[] CreateCompanionHealthSlots()
    {
        var slots = new PublishedValue<PawnHealthSet>[PledgedCompanionRoster.MaxCompanions];
        for (int i = 0; i < slots.Length; i++) slots[i] = new PublishedValue<PawnHealthSet>();
        return slots;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Simulation worker
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Simulation worker: the body that a strike on the player reaches now.</summary>
    private PlayerBodyKind PlayerBodyOnWorker() => HeroHostRules.PlayerBody(in _fate, _companionRoster);

    /// <summary>Simulation worker: the health set of the player's body (the Hero body for <see cref="PlayerBodyKind.None"/>: do not hurt it).</summary>
    private ref PawnHealthSet PlayerBodyHealthOnWorker(PlayerBodyKind body) => ref HeroHostRules.BodyHealth(body, _fate.HostIndex, ref _heroHealth, _companionRoster);

    private string PlayerBodyName(PlayerBodyKind body) => body == PlayerBodyKind.Host ? _companionRoster!.GetName(_fate.HostIndex) : "Hero";

    /// <summary>Simulation worker: a contact strike on the player (a beast, a thrall, a falling tree) on the body that the player has.</summary>
    private PlayerBodyKind StrikePlayerBody(in StrikerGeometry striker, ulong seed, bool pinned, out AnatomicalStrikeReport report) =>
        HeroHostRules.ResolveStrikeOnPlayer(in _fate, in striker, seed, in _combatSettings, _heroCombatAnatomy, ref _heroHealth, _companionRoster, pinned, out report);

    /// <summary>Simulation worker, each tick before the fate step: the wounds of the companions bleed, clot and heal.</summary>
    private void StepCompanionBodies()
    {
        if (_companionRoster != null) HeroHostRules.StepCompanionWounds(_companionRoster, in _combatSettings);
    }

    /// <summary>Simulation worker, each tick after the fate step: the companion health sets for the main thread.</summary>
    private void PublishCompanionHealthViews()
    {
        var roster = _companionRoster;
        if (roster == null) return;
        for (int i = 0; i < roster.Count && i < _companionHealthView.Length; i++) _companionHealthView[i].Publish(in roster.GetHealth(i));
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Main thread
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Main thread: the health set of the body that the player controls (the host in a host, else the Hero).</summary>
    private PawnHealthSet ControlledBodyHealthView()
    {
        var fate = ReadFateView();
        if (fate.State == HeroFateState.Possessing && (uint)fate.HostIndex < (uint)_companionHealthView.Length && _companionHealthView[fate.HostIndex].TryRead(out var host)) return host;
        return HeroHealthView();
    }

    /// <summary>Main thread: /fate host [name]: the body of the host (or of a named companion), from the last worker tick.</summary>
    private string BuildHostStatusText(string? name)
    {
        var fate = ReadFateView();
        var roster = _companionRoster;
        bool named = name != null && !name.Equals("status", System.StringComparison.OrdinalIgnoreCase);
        int i = roster == null ? -1 : named ? roster.FindByName(name!) : fate.State == HeroFateState.Possessing ? fate.HostIndex : -1;
        if (i < 0 || !_companionHealthView[i].TryRead(out var h))
        {
            return named ? $"👻 No companion is called '{name}'." : "👻 You are not in a host. /fate host <name> shows the body of a companion.";
        }
        PawnHealthSet c = h;
        c.CalculateCapacities(out float consciousness, out float moving, out float manipulation, out _, out _, out _, out _, out _);
        string state = h.IsDead ? "DEAD" : HeroHostRules.CanHoldSpirit(in h, in _hostSettings) ? "can hold a spirit" : "KNOCKED OUT";
        var text = new System.Text.StringBuilder();
        text.Append($"👻 {(fate.State == HeroFateState.Possessing && fate.HostIndex == i ? "Your host" : "Companion")} {roster!.GetName(i)}: {state}, health {h.GetOverallHealthFraction():P0}, blood {1.0f - h.BloodLoss:P0}, pain {h.Pain:P0}, ");
        text.Append($"consciousness {consciousness:P0} (knocked out below {_hostSettings.KnockoutConsciousness:P0}), moving {moving:P0}, manipulation {manipulation:P0}. Wounds:");
        int wounds = 0;
        for (int p = 0; p < PawnBodyPartRegistry.TotalParts; p++)
        {
            var part = (PawnBodyPartIndex)p;
            float efficiency = h.GetPartEfficiency(part);
            if (efficiency >= 1.0f) continue;
            sbyte parent = PawnBodyPartRegistry.GetPart(part).ParentIndex;
            if (parent >= 0 && h.GetPartEfficiency((PawnBodyPartIndex)parent) <= 0.0f) continue; // lost with its parent part
            text.Append($" {part} {efficiency:P0};");
            wounds++;
        }
        if (wounds == 0) text.Append(" none.");
        return text.ToString();
    }
}
