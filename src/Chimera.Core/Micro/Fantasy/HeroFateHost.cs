using System;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Society;

namespace Chimera.Core.Micro.Fantasy;

/// <summary>The body that the player has now: the body that a strike on the player reaches.</summary>
public enum PlayerBodyKind : byte
{
    /// <summary>The Hero's own body (alive, dying, recovering, or dead for good).</summary>
    Hero = 0,
    /// <summary>The companion that the spirit controls (the host).</summary>
    Host = 1,
    /// <summary>A free spirit has no body: a strike hurts nobody.</summary>
    None = 2
}

/// <summary>Host parameters from the slider bank (no fixed values in the rules).</summary>
public readonly struct HeroHostSettings
{
    /// <summary>A host whose consciousness is below this value is knocked out: the spirit cannot hold it.</summary>
    public float KnockoutConsciousness { get; }

    public HeroHostSettings(float knockoutConsciousness) => KnockoutConsciousness = Math.Clamp(knockoutConsciousness, 0.0f, 1.0f);

    public static HeroHostSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new HeroHostSettings(bank.GetSliderValue(SliderId.AfterlifeHostKnockoutConsciousness));
    }
}

/// <summary>
/// The host body of the spirit path. A spirit in a companion uses the companion's own body: a strike on the player
/// cuts the companion's tissue model and lowers the companion's health (the dead Hero body is not touched), the tools
/// work with the companion's hands, and the wounds stay on the companion when the spirit leaves. A host that dies or is
/// knocked out cannot hold the spirit (the machine then throws the spirit out: <see cref="HeroFateEvent.HostLost"/>).
/// Pure functions, no allocation.
/// </summary>
public static class HeroHostRules
{
    /// <summary>The body that the player has in this fate state. A host needs a roster entry; a free spirit has no body.</summary>
    public static PlayerBodyKind PlayerBody(in HeroFateMachine fate, PledgedCompanionRoster? roster)
    {
        if (fate.State == HeroFateState.Possessing && roster != null && (uint)fate.HostIndex < (uint)roster.Count) return PlayerBodyKind.Host;
        return fate.IsSpiritForm ? PlayerBodyKind.None : PlayerBodyKind.Hero;
    }

    /// <summary>
    /// The health set of the player's body (<paramref name="body"/> from <see cref="PlayerBody"/>). For
    /// <see cref="PlayerBodyKind.None"/> it is the Hero body: the caller must not hurt it.
    /// </summary>
    public static ref PawnHealthSet BodyHealth(PlayerBodyKind body, int host, ref PawnHealthSet heroHealth, PledgedCompanionRoster? roster)
    {
        if (body == PlayerBodyKind.Host && roster != null) return ref roster.GetHealth(host);
        return ref heroHealth;
    }

    /// <summary>The tissue model of the player's body (see <see cref="BodyHealth"/>).</summary>
    public static HumanoidCombatAnatomy BodyAnatomy(PlayerBodyKind body, int host, HumanoidCombatAnatomy heroAnatomy, PledgedCompanionRoster? roster) =>
        body == PlayerBodyKind.Host && roster != null ? roster.GetCombatAnatomy(host) : heroAnatomy;

    /// <summary>
    /// A contact strike that reaches the player: the anatomical strike (<see cref="AnatomicalCombatResolver.ResolveStrike"/>)
    /// on the body that the player has. Returns that body. A free spirit is not struck (<paramref name="report"/> is default).
    /// </summary>
    public static PlayerBodyKind ResolveStrikeOnPlayer(
        in HeroFateMachine fate, in StrikerGeometry striker, ulong strikeSeed, in AnatomicalCombatSettings combat,
        HumanoidCombatAnatomy heroAnatomy, ref PawnHealthSet heroHealth, PledgedCompanionRoster? roster, bool pinned,
        out AnatomicalStrikeReport report)
    {
        PlayerBodyKind body = PlayerBody(in fate, roster);
        report = default;
        if (body == PlayerBodyKind.None) return body;
        report = AnatomicalCombatResolver.ResolveStrike(in striker, strikeSeed, in combat,
            BodyAnatomy(body, fate.HostIndex, heroAnatomy, roster), ref BodyHealth(body, fate.HostIndex, ref heroHealth, roster), pinned);
        return body;
    }

    /// <summary>True when the body can hold a spirit: alive, and conscious at or above the slider knock-out value.</summary>
    public static bool CanHoldSpirit(in PawnHealthSet health, in HeroHostSettings settings)
    {
        if (health.IsDead) return false;
        PawnHealthSet copy = health; // CalculateCapacities writes IsDead: the body itself does not change here
        copy.CalculateCapacities(out float consciousness, out _, out _, out _, out _, out _, out _, out _);
        return !copy.IsDead && consciousness >= settings.KnockoutConsciousness;
    }

    /// <summary>
    /// True when the player can use tools (dig, place, strike, the hotbar): in the Hero's own living body, or in a host.
    /// A dying, recovering or dead Hero and a free spirit (no hands) cannot.
    /// </summary>
    public static bool CanUseTools(HeroFateState state, bool heroBodyDead) => state switch
    {
        HeroFateState.Alive => !heroBodyDead,
        HeroFateState.Possessing => true,
        _ => false
    };

    /// <summary>
    /// One 60 Hz tick of the wounds of every companion, with the wound model of the Hero: open wounds bleed and clot,
    /// the blood loss can kill, and closed wounds heal (<see cref="AnatomicalCombatResolver.StepBleeding"/>,
    /// <see cref="AnatomicalCombatResolver.StepHealing"/>).
    /// </summary>
    public static void StepCompanionWounds(PledgedCompanionRoster roster, in AnatomicalCombatSettings combat)
    {
        ArgumentNullException.ThrowIfNull(roster);
        for (int i = 0; i < roster.Count; i++)
        {
            ref PawnHealthSet health = ref roster.GetHealth(i);
            HumanoidCombatAnatomy anatomy = roster.GetCombatAnatomy(i);
            AnatomicalCombatResolver.StepBleeding(anatomy, in combat, ref health);
            health.CalculateCapacities(out _, out _, out _, out _, out _, out _, out _, out _); // blood loss can kill: IsDead
            AnatomicalCombatResolver.StepHealing(anatomy, in combat, ref health);
        }
    }
}
