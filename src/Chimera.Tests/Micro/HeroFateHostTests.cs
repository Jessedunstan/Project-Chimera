using System;
using Xunit;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Society;

namespace Chimera.Tests.Micro;

/// <summary>
/// The host body of the spirit path (<see cref="HeroHostRules"/>): a strike on the player hurts the host's own body,
/// not the dead Hero body; a host that dies or is knocked out throws the spirit out; tool permission by fate state;
/// the wounds stay on the companion; no allocation in the tick; the same inputs give the same result.
/// </summary>
public class HeroFateHostTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;
    private static readonly string[] Names = { "Urist", "Bomrek", "Kadol", "Litast", "Domas", "Zuglar", "Ingiz", "Morul", "Fikod", "Sodel", "Tobul", "Atir" };
    private static readonly HeroFateSettings Fate = HeroFateSettings.FromBank(new ContinuousParameterBank());
    private static readonly HeroHostSettings Host = HeroHostSettings.FromBank(new ContinuousParameterBank());
    private static readonly AnatomicalCombatSettings Combat = AnatomicalCombatSettings.Default;
    private static readonly DfBeastDescriptor Beast = DfBeastGenerator.GenerateBeast(seed: 0xB3A57001u, threatMultiplier: 1.35f);
    private static readonly StrikerGeometry BeastStriker = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in Beast, in Combat);

    private static PledgedCompanionRoster NewRoster() => new(TestSeed, Names, PledgedCompanionSettings.Default);

    /// <summary>A Hero whose body is dead and whose spirit is free (the spirit path).</summary>
    private static HeroFateMachine FreeSpirit(ref PawnHealthSet heroHealth)
    {
        heroHealth.InflictDamage(PawnBodyPartIndex.Heart, PawnBodyPartRegistry.GetPart(PawnBodyPartIndex.Heart).MaxHp);
        var dead = HeroFateTickInput.Living with { BodyDead = true };
        var m = HeroFateMachine.CreateAlive();
        m.Step(in Fate, in dead);
        for (int i = 0; i < Fate.DyingTicks; i++) m.Step(in Fate, in dead);
        Assert.Equal(HeroFateEvent.SpiritChosen, m.Step(in Fate, dead with { Choice = HeroFateChoice.Spirit }));
        return m;
    }

    private static HeroFateMachine InHost(ref PawnHealthSet heroHealth, int host)
    {
        var m = FreeSpirit(ref heroHealth);
        Assert.Equal(HeroFateEvent.EnteredHost, m.Step(in Fate, HeroFateTickInput.Living with { BodyDead = true, EnterHost = host }));
        return m;
    }

    private static ulong SeedOnTorso(in PawnHealthSet health)
    {
        for (ulong seed = 0; seed < 4096; seed++)
        {
            if (AnatomicalCombatResolver.SelectStrikeZone(seed, in health) == PawnBodyPartIndex.Torso) return seed;
        }
        throw new InvalidOperationException("No strike seed hits the torso.");
    }

    private static bool SameBody(in PawnHealthSet a, in PawnHealthSet b)
    {
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            if (a.GetPartEfficiency((PawnBodyPartIndex)i) != b.GetPartEfficiency((PawnBodyPartIndex)i)) return false;
        }
        return a.BloodLoss == b.BloodLoss && a.Pain == b.Pain && a.IsDead == b.IsDead;
    }

    [Fact]
    public void Settings_KnockoutIsTheSliderValue_AndIsClamped()
    {
        Assert.Equal(0.25f, Host.KnockoutConsciousness);
        Assert.Equal(1.0f, new HeroHostSettings(3.0f).KnockoutConsciousness);
        Assert.Equal(0.0f, new HeroHostSettings(-1.0f).KnockoutConsciousness);
    }

    [Fact]
    public void PlayerBody_FollowsTheFateState()
    {
        var roster = NewRoster();
        var heroHealth = PawnHealthSet.CreateFresh();
        Assert.Equal(PlayerBodyKind.Hero, HeroHostRules.PlayerBody(HeroFateMachine.CreateAlive(), roster));
        var spirit = FreeSpirit(ref heroHealth);
        Assert.Equal(PlayerBodyKind.None, HeroHostRules.PlayerBody(in spirit, roster));
        var possessing = InHost(ref heroHealth, 2);
        Assert.Equal(PlayerBodyKind.Host, HeroHostRules.PlayerBody(in possessing, roster));
        Assert.Equal(PlayerBodyKind.None, HeroHostRules.PlayerBody(in possessing, null)); // no companion data: no body
        Assert.Equal(PlayerBodyKind.Hero, HeroHostRules.PlayerBody(new HeroFateMachine { State = HeroFateState.Dying, HostIndex = -1 }, roster));
        Assert.Equal(PlayerBodyKind.Hero, HeroHostRules.PlayerBody(new HeroFateMachine { State = HeroFateState.TrueDeath, HostIndex = -1 }, roster));
    }

    [Fact]
    public void StrikeInAHost_HurtsTheHostBody_AndNotTheDeadHeroBody()
    {
        var roster = NewRoster();
        var heroHealth = PawnHealthSet.CreateFresh();
        var fate = InHost(ref heroHealth, 2);
        PawnHealthSet heroBefore = heroHealth;
        PawnHealthSet otherBefore = roster.GetHealth(1);
        float torsoBefore = roster.GetHealth(2).GetPartEfficiency(PawnBodyPartIndex.Torso);

        ulong seed = SeedOnTorso(in roster.GetHealth(2));
        PlayerBodyKind body = HeroHostRules.ResolveStrikeOnPlayer(in fate, in BeastStriker, seed, in Combat, new HumanoidCombatAnatomy(), ref heroHealth, roster, pinned: true, out var report);

        Assert.Equal(PlayerBodyKind.Host, body);
        Assert.Equal(PawnBodyPartIndex.Torso, report.Part);
        Assert.True(report.DamageApplied > 0.0f);
        Assert.True(roster.GetHealth(2).GetPartEfficiency(PawnBodyPartIndex.Torso) < torsoBefore, "The host torso must lose health.");
        Assert.True(roster.GetCombatAnatomy(2).GetPart(PawnBodyPartIndex.Torso).AccumulatedDamage > 0.0f, "The host tissue model must take the cut.");
        Assert.True(SameBody(in heroBefore, in heroHealth), "The dead Hero body must not change.");
        Assert.True(SameBody(in otherBefore, in roster.GetHealth(1)), "Another companion must not change.");
    }

    [Fact]
    public void StrikeOnAFreeSpirit_HurtsNobody_AndOnTheLivingHero_HurtsTheHero()
    {
        var roster = NewRoster();
        var heroHealth = PawnHealthSet.CreateFresh();
        var spirit = FreeSpirit(ref heroHealth);
        PawnHealthSet heroBefore = heroHealth;
        Assert.Equal(PlayerBodyKind.None, HeroHostRules.ResolveStrikeOnPlayer(in spirit, in BeastStriker, 7, in Combat, new HumanoidCombatAnatomy(), ref heroHealth, roster, true, out var none));
        Assert.Equal(default(AnatomicalStrikeReport), none);
        Assert.True(SameBody(in heroBefore, in heroHealth));
        for (int i = 0; i < roster.Count; i++) Assert.True(SameBody(PawnHealthSet.CreateFresh(), in roster.GetHealth(i)));

        var living = PawnHealthSet.CreateFresh();
        ulong seed = SeedOnTorso(in living);
        Assert.Equal(PlayerBodyKind.Hero, HeroHostRules.ResolveStrikeOnPlayer(HeroFateMachine.CreateAlive(), in BeastStriker, seed, in Combat, new HumanoidCombatAnatomy(), ref living, roster, true, out var hit));
        Assert.True(hit.DamageApplied > 0.0f && living.GetPartEfficiency(PawnBodyPartIndex.Torso) < 1.0f);
    }

    [Fact]
    public void HostKilledByStrikes_ThrowsTheSpiritOut_AndTheFreeSpiritCanTakeAnotherHost()
    {
        var roster = NewRoster();
        var heroHealth = PawnHealthSet.CreateFresh();
        var fate = InHost(ref heroHealth, 0);
        PawnHealthSet heroBefore = heroHealth;
        HeroFateEvent e = HeroFateEvent.None;
        int strikes = 0;
        for (int tick = 0; tick < 60 * 600 && e != HeroFateEvent.HostLost; tick++)
        {
            if (tick % 30 == 0 && !roster.GetHealth(0).IsDead)
            {
                HeroHostRules.ResolveStrikeOnPlayer(in fate, in BeastStriker, (ulong)strikes++, in Combat, new HumanoidCombatAnatomy(), ref heroHealth, roster, true, out _);
            }
            HeroHostRules.StepCompanionWounds(roster, in Combat);
            var input = HeroFateTickInput.Living with { BodyDead = true, HostAlive = HeroHostRules.CanHoldSpirit(in roster.GetHealth(0), in Host) };
            e = fate.Step(in Fate, in input);
        }

        Assert.Equal(HeroFateEvent.HostLost, e);
        Assert.Equal(HeroFateState.Spirit, fate.State);
        Assert.Equal(-1, fate.HostIndex);
        Assert.False(HeroHostRules.CanHoldSpirit(in roster.GetHealth(0), in Host));
        Assert.True(SameBody(in heroBefore, in heroHealth), "The strikes on the host must not reach the dead Hero body.");
        Assert.True(HeroHostRules.CanHoldSpirit(in roster.GetHealth(1), in Host));
        Assert.Equal(HeroFateEvent.EnteredHost, fate.Step(in Fate, HeroFateTickInput.Living with { BodyDead = true, EnterHost = 1 }));
        Assert.Equal(1, fate.HostIndex);
    }

    [Fact]
    public void KnockedOutHost_CannotHoldTheSpirit_ButIsNotDead_AndTheCheckDoesNotChangeTheBody()
    {
        var health = PawnHealthSet.CreateFresh();
        Assert.True(HeroHostRules.CanHoldSpirit(in health, in Host));
        health.BloodLoss = 0.7f; // consciousness 1 - 1.2 x 0.7 = 0.16: below the slider value 0.25, above death
        PawnHealthSet before = health;
        Assert.False(HeroHostRules.CanHoldSpirit(in health, in Host));
        Assert.False(health.IsDead);
        Assert.True(SameBody(in before, in health));
        Assert.True(HeroHostRules.CanHoldSpirit(in health, new HeroHostSettings(0.1f))); // the slider decides
        health.IsDead = true;
        Assert.False(HeroHostRules.CanHoldSpirit(in health, new HeroHostSettings(0.0f)));
    }

    [Fact]
    public void Tools_OnlyInALivingHeroBody_OrInAHost()
    {
        Assert.True(HeroHostRules.CanUseTools(HeroFateState.Alive, heroBodyDead: false));
        Assert.False(HeroHostRules.CanUseTools(HeroFateState.Alive, heroBodyDead: true));
        Assert.False(HeroHostRules.CanUseTools(HeroFateState.Dying, heroBodyDead: true));
        Assert.False(HeroHostRules.CanUseTools(HeroFateState.Encounter, heroBodyDead: true));
        Assert.False(HeroHostRules.CanUseTools(HeroFateState.Recovering, heroBodyDead: false));
        Assert.False(HeroHostRules.CanUseTools(HeroFateState.Spirit, heroBodyDead: true));
        Assert.True(HeroHostRules.CanUseTools(HeroFateState.Possessing, heroBodyDead: true));
        Assert.False(HeroHostRules.CanUseTools(HeroFateState.TrueDeath, heroBodyDead: true));
    }

    [Fact]
    public void LeftHost_KeepsItsWounds_WhichBleedAndHealWithTheWoundModel()
    {
        var roster = NewRoster();
        var heroHealth = PawnHealthSet.CreateFresh();
        var fate = InHost(ref heroHealth, 3);
        HeroHostRules.ResolveStrikeOnPlayer(in fate, in BeastStriker, SeedOnTorso(in roster.GetHealth(3)), in Combat, new HumanoidCombatAnatomy(), ref heroHealth, roster, true, out var report);
        Assert.True(roster.GetCombatAnatomy(3).ActiveBleedMlPerTick > 0.0f, $"The cut must bleed ({report.DeepestLayer}).");
        float torso = roster.GetHealth(3).GetPartEfficiency(PawnBodyPartIndex.Torso);

        Assert.Equal(HeroFateEvent.LeftHost, fate.Step(in Fate, HeroFateTickInput.Living with { BodyDead = true, LeaveHost = true }));
        Assert.Equal(torso, roster.GetHealth(3).GetPartEfficiency(PawnBodyPartIndex.Torso)); // leaving does not heal

        float bloodLoss = roster.GetHealth(3).BloodLoss;
        for (int t = 0; t < 60; t++) HeroHostRules.StepCompanionWounds(roster, in Combat);
        Assert.True(roster.GetHealth(3).BloodLoss > bloodLoss, "An open wound bleeds after the spirit leaves.");
        Assert.True(roster.GetHealth(3).GetPartEfficiency(PawnBodyPartIndex.Torso) < 1.0f, "The wound stays on the companion.");
        Assert.True(SameBody(PawnHealthSet.CreateFresh(), in roster.GetHealth(0)), "An unhurt companion stays unhurt.");
    }

    [Fact]
    public void HostKilledInTheSpiritPath_NoLongerWorksForTheBuilderCrew()
    {
        var roster = NewRoster();
        int worker = -1;
        for (int i = 0; i < roster.Count && worker < 0; i++) if (roster.IsBuilderWorking(i)) worker = i;
        Assert.True(worker >= 0, "A pledged companion works at the start.");
        roster.GetHealth(worker).InflictDamage(PawnBodyPartIndex.Heart, PawnBodyPartRegistry.GetPart(PawnBodyPartIndex.Heart).MaxHp);
        Assert.True(roster.GetHealth(worker).IsDead);
        Assert.False(roster.IsBuilderWorking(worker)); // the crew does not move a dead body to work
    }

    [Fact]
    public void SameInputs_GiveTheSameHostBody()
    {
        PawnHealthSet Run(out AnatomicalStrikeReport last)
        {
            var roster = NewRoster();
            var heroHealth = PawnHealthSet.CreateFresh();
            var fate = InHost(ref heroHealth, 1);
            last = default;
            for (int s = 0; s < 6; s++)
            {
                HeroHostRules.ResolveStrikeOnPlayer(in fate, in BeastStriker, (ulong)(s * 31), in Combat, new HumanoidCombatAnatomy(), ref heroHealth, roster, false, out last);
                for (int t = 0; t < 20; t++) HeroHostRules.StepCompanionWounds(roster, in Combat);
            }
            return roster.GetHealth(1);
        }

        PawnHealthSet a = Run(out var reportA);
        PawnHealthSet b = Run(out var reportB);
        Assert.Equal(reportA, reportB);
        Assert.True(SameBody(in a, in b));
    }

    [Fact]
    public void HostTick_AllocatesNothing()
    {
        var roster = NewRoster();
        var heroHealth = PawnHealthSet.CreateFresh();
        var heroAnatomy = new HumanoidCombatAnatomy();
        var fate = InHost(ref heroHealth, 0);

        void Tick(int t)
        {
            if (t % 60 == 0) HeroHostRules.ResolveStrikeOnPlayer(in fate, in BeastStriker, (ulong)t, in Combat, heroAnatomy, ref heroHealth, roster, false, out _);
            HeroHostRules.StepCompanionWounds(roster, in Combat);
            var input = HeroFateTickInput.Living with { BodyDead = true, HostAlive = HeroHostRules.CanHoldSpirit(in roster.GetHealth(0), in Host) };
            fate.Step(in Fate, in input);
            _ = HeroHostRules.CanUseTools(fate.State, heroHealth.IsDead);
        }

        for (int t = 0; t < 120; t++) Tick(t); // warm-up
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 120; t < 720; t++) Tick(t);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }
}
