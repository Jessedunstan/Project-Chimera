using System;
using System.Numerics;
using Xunit;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;

namespace Chimera.Tests.Micro;

/// <summary>The fate of the Hero: the state machine, the amulet mend, the healing touch, the spirit leash and the thief rule.</summary>
public class HeroFateTests
{
    private static readonly HeroFateSettings Settings = HeroFateSettings.FromBank(new ContinuousParameterBank());
    private static readonly FaithPowerSettings Faith = FaithPowerSettings.FromBank(new ContinuousParameterBank());

    private static HeroFateTickInput Dead(bool amulet = false, bool decapitated = false, HeroFateChoice choice = HeroFateChoice.None) =>
        HeroFateTickInput.Living with { BodyDead = true, AmuletWorn = amulet, Decapitated = decapitated, Choice = choice };

    /// <summary>Steps the machine n ticks with the same input; returns the last event that is not None.</summary>
    private static HeroFateEvent StepMany(ref HeroFateMachine m, in HeroFateTickInput input, int ticks)
    {
        var last = HeroFateEvent.None;
        for (int i = 0; i < ticks; i++)
        {
            var e = m.Step(in Settings, in input);
            if (e != HeroFateEvent.None) last = e;
        }
        return last;
    }

    private static HeroFateMachine InEncounter()
    {
        var m = HeroFateMachine.CreateAlive();
        Assert.Equal(HeroFateEvent.MortalWound, m.Step(in Settings, Dead()));
        Assert.Equal(HeroFateEvent.EncounterBegins, StepMany(ref m, Dead(), Settings.DyingTicks));
        Assert.Equal(HeroFateState.Encounter, m.State);
        return m;
    }

    [Fact]
    public void Defaults_AreSliderValues_OnAndWithLimits()
    {
        Assert.True(Settings.Enabled);
        Assert.Equal(8 * 60, Settings.DyingTicks);
        Assert.Equal(120 * 60, Settings.ChoiceTicks);
        Assert.Equal(10 * 60, Settings.RecoveryTicks);
        Assert.True(Settings.SpiritLeashMeters > 0.0f && Settings.TouchReachMeters > 0.0f);
    }

    [Fact]
    public void AliveHero_StaysAlive_WhileTheBodyLives()
    {
        var m = HeroFateMachine.CreateAlive();
        Assert.Equal(HeroFateEvent.None, StepMany(ref m, HeroFateTickInput.Living, 600));
        Assert.Equal(HeroFateState.Alive, m.State);
    }

    [Fact]
    public void MortalWound_LiesDyingForTheSliderTime_ThenTheEncounterBegins()
    {
        var m = HeroFateMachine.CreateAlive();
        Assert.Equal(HeroFateEvent.MortalWound, m.Step(in Settings, Dead()));
        Assert.Equal(HeroFateState.Dying, m.State);
        Assert.True(m.BodyLiesDown);
        Assert.Equal(HeroFateEvent.None, StepMany(ref m, Dead(), Settings.DyingTicks - 1));
        Assert.Equal(HeroFateState.Dying, m.State);
        Assert.Equal(HeroFateEvent.EncounterBegins, m.Step(in Settings, Dead()));
        Assert.Equal(HeroFateState.Encounter, m.State);
    }

    [Fact]
    public void DecapitatedHero_GetsNoOffer_AndDiesForGood()
    {
        var m = HeroFateMachine.CreateAlive();
        Assert.Equal(HeroFateEvent.TrueDeath, m.Step(in Settings, Dead(decapitated: true)));
        Assert.Equal(HeroFateState.TrueDeath, m.State);
        Assert.Equal(HeroTrueDeathCause.Decapitated, m.Cause);
        Assert.Equal(1, m.TrueDeathCount);
        Assert.Equal(HeroFateEvent.None, StepMany(ref m, Dead(decapitated: true), Settings.ChoiceTicks * 2));

        // Decapitation while lying dying or in the encounter also ends the offer.
        var dying = HeroFateMachine.CreateAlive();
        dying.Step(in Settings, Dead());
        Assert.Equal(HeroFateEvent.TrueDeath, dying.Step(in Settings, Dead(decapitated: true)));
        var meeting = InEncounter();
        Assert.Equal(HeroFateEvent.TrueDeath, meeting.Step(in Settings, Dead(decapitated: true, choice: HeroFateChoice.Amulet)));
        Assert.Equal(HeroTrueDeathCause.Decapitated, meeting.Cause);

        // Even a worn amulet cannot undo it.
        var worn = HeroFateMachine.CreateAlive();
        Assert.Equal(HeroFateEvent.TrueDeath, worn.Step(in Settings, Dead(amulet: true, decapitated: true)));
    }

    [Fact]
    public void Encounter_WaitsForTheChoice_ThenTheTimeLimitEndsIt()
    {
        var m = InEncounter();
        Assert.Equal(HeroFateEvent.None, StepMany(ref m, Dead(), Settings.ChoiceTicks - 1));
        Assert.Equal(HeroFateState.Encounter, m.State);
        Assert.Equal(HeroFateEvent.TrueDeath, m.Step(in Settings, Dead()));
        Assert.Equal(HeroTrueDeathCause.ChoiceTimedOut, m.Cause);
    }

    [Fact]
    public void AmuletChoice_RecoversForTheSliderTime_ThenWakes()
    {
        var m = InEncounter();
        Assert.Equal(HeroFateEvent.AmuletChosen, m.Step(in Settings, Dead(choice: HeroFateChoice.Amulet)));
        Assert.Equal(HeroFateState.Recovering, m.State);
        Assert.Equal(HeroFatePath.Amulet, m.Path);
        Assert.Equal(Settings.RecoveryTicks, m.RecoveryTicksTotal);
        var mended = HeroFateTickInput.Living with { AmuletWorn = true };
        Assert.Equal(HeroFateEvent.None, StepMany(ref m, mended, Settings.RecoveryTicks - 1));
        Assert.True(m.BodyLiesDown);
        Assert.Equal(HeroFateEvent.Woke, m.Step(in Settings, mended));
        Assert.Equal(HeroFateState.Alive, m.State);
        Assert.True(m.CanUseHealingGift);
    }

    [Fact]
    public void WornAmulet_MendsALaterMortalWound_WithNoNewEncounter_AndALongerRecovery()
    {
        var m = InEncounter();
        m.Step(in Settings, Dead(choice: HeroFateChoice.Amulet));
        StepMany(ref m, HeroFateTickInput.Living with { AmuletWorn = true }, Settings.RecoveryTicks);
        Assert.Equal(HeroFateState.Alive, m.State);

        Assert.Equal(HeroFateEvent.MortalWound, m.Step(in Settings, Dead(amulet: true)));
        Assert.Equal(HeroFateEvent.AmuletMends, StepMany(ref m, Dead(amulet: true), Settings.DyingTicks));
        Assert.Equal(HeroFateState.Recovering, m.State);
        Assert.Equal(2, m.MendCount);
        int expected = (int)MathF.Round(Settings.RecoveryTicks * (1.0f + Settings.RecoveryGrowth));
        Assert.Equal(expected, m.RecoveryTicksTotal);
        Assert.True(m.RecoveryTicksTotal > Settings.RecoveryTicks);
    }

    [Fact]
    public void AmuletPath_DeathWithoutTheAmulet_IsFinal()
    {
        var m = InEncounter();
        m.Step(in Settings, Dead(choice: HeroFateChoice.Amulet));
        StepMany(ref m, HeroFateTickInput.Living with { AmuletWorn = true }, Settings.RecoveryTicks);
        Assert.Equal(HeroFateEvent.TrueDeath, m.Step(in Settings, Dead(amulet: false)));
        Assert.Equal(HeroTrueDeathCause.AmuletNotWorn, m.Cause);
    }

    [Fact]
    public void AmuletTakenWhileRecovering_IsFinal()
    {
        var m = InEncounter();
        m.Step(in Settings, Dead(choice: HeroFateChoice.Amulet));
        Assert.Equal(HeroFateEvent.TrueDeath, m.Step(in Settings, HeroFateTickInput.Living with { AmuletWorn = false }));
        Assert.Equal(HeroTrueDeathCause.AmuletNotWorn, m.Cause);
    }

    [Fact]
    public void FoundAmulet_MendsAHeroWithNoPathYet()
    {
        // A new Hero life wears an amulet that it found: a mortal wound mends with no encounter.
        var m = HeroFateMachine.CreateAlive();
        m.Step(in Settings, Dead(amulet: true));
        Assert.Equal(HeroFateEvent.AmuletMends, StepMany(ref m, Dead(amulet: true), Settings.DyingTicks));
    }

    [Fact]
    public void LetGo_IsFinal_AndANewLifeStartsWithNoPath()
    {
        var m = InEncounter();
        Assert.Equal(HeroFateEvent.TrueDeath, m.Step(in Settings, Dead(choice: HeroFateChoice.LetGo)));
        Assert.Equal(HeroTrueDeathCause.LetGo, m.Cause);
        m.BeginNewLife();
        Assert.Equal(HeroFateState.Alive, m.State);
        Assert.Equal(HeroFatePath.None, m.Path);
        Assert.Equal(1, m.TrueDeathCount); // the count of true deaths stays for the backup offer
    }

    [Fact]
    public void BodyThatLivesAgainWhileDying_IsAliveWithNoEncounter()
    {
        var m = HeroFateMachine.CreateAlive();
        m.Step(in Settings, Dead());
        Assert.Equal(HeroFateEvent.Revived, m.Step(in Settings, HeroFateTickInput.Living));
        Assert.Equal(HeroFateState.Alive, m.State);
        var e = InEncounter();
        Assert.Equal(HeroFateEvent.Revived, e.Step(in Settings, HeroFateTickInput.Living));
        Assert.Equal(HeroFatePath.None, e.Path);
    }

    [Fact]
    public void Spirit_CanLetGo_ButNotFromAnAttachedHost()
    {
        var m = InEncounter();
        m.Step(in Settings, Dead(choice: HeroFateChoice.Spirit));
        Assert.Equal(HeroFateEvent.TrueDeath, m.Step(in Settings, Dead(choice: HeroFateChoice.LetGo)));
        Assert.Equal(HeroTrueDeathCause.LetGo, m.Cause);
    }

    [Fact]
    public void AmuletMend_WorksOnABodyWithNoTissueModel()
    {
        var health = PawnHealthSet.CreateFresh();
        health.InflictDamage(PawnBodyPartIndex.Heart, 1000.0f);
        Assert.True(health.IsDead);
        HeroFateRules.ApplyAmuletMend(ref health, null, in Settings);
        Assert.False(health.IsDead);
        Assert.Equal(Settings.MendPartFloor, health.GetPartEfficiency(PawnBodyPartIndex.Heart), 3);
    }

    [Fact]
    public void FateOff_EveryDeathIsFinal_TheOldRespawnRule()
    {
        var off = new HeroFateSettings(false, 8, 120, 10, 1, 0.25f, 0.5f, 2, 20, 0.6f, 2, 2.5f, 40, 0);
        var m = HeroFateMachine.CreateAlive();
        Assert.Equal(HeroFateEvent.TrueDeath, m.Step(in off, Dead()));
        Assert.Equal(HeroTrueDeathCause.FateDisabled, m.Cause);
    }

    [Fact]
    public void SpiritPath_EntersAndLeavesAHost_AndALostHostThrowsTheSpiritOut()
    {
        var m = InEncounter();
        Assert.Equal(HeroFateEvent.SpiritChosen, m.Step(in Settings, Dead(choice: HeroFateChoice.Spirit)));
        Assert.Equal(HeroFateState.Spirit, m.State);
        Assert.True(m.IsSpiritForm);
        Assert.False(m.CanUseHealingGift); // a spirit has no hand to touch with

        Assert.Equal(HeroFateEvent.EnteredHost, m.Step(in Settings, Dead() with { EnterHost = 3 }));
        Assert.Equal(HeroFateState.Possessing, m.State);
        Assert.Equal(3, m.HostIndex);
        Assert.True(m.CanUseHealingGift);
        Assert.Equal(HeroFateEvent.LeftHost, m.Step(in Settings, Dead() with { LeaveHost = true }));
        Assert.Equal(HeroFateState.Spirit, m.State);
        Assert.Equal(-1, m.HostIndex);

        m.Step(in Settings, Dead() with { EnterHost = 1 });
        Assert.Equal(HeroFateEvent.HostLost, m.Step(in Settings, Dead() with { HostAlive = false }));
        Assert.Equal(HeroFateState.Spirit, m.State);
    }

    [Fact]
    public void Host_AttachesAfterTheSliderTime_ThenTheSpiritCannotLeave()
    {
        var attach = new HeroFateSettings(true, 1, 10, 1, 1, 0.25f, 0.5f, 2, 20, 0.6f, 2, 2.5f, 40, hostAttachSeconds: 2);
        var m = HeroFateMachine.CreateAlive();
        m.Step(in attach, Dead());
        for (int i = 0; i < attach.DyingTicks; i++) m.Step(in attach, Dead());
        m.Step(in attach, Dead(choice: HeroFateChoice.Spirit));
        m.Step(in attach, Dead() with { EnterHost = 0 });
        var e = HeroFateEvent.None;
        for (int i = 0; i < attach.HostAttachTicks && e == HeroFateEvent.None; i++) e = m.Step(in attach, Dead());
        Assert.Equal(HeroFateEvent.HostAttached, e);
        Assert.Equal(HeroFateEvent.None, m.Step(in attach, Dead() with { LeaveHost = true }));
        Assert.Equal(HeroFateState.Possessing, m.State);
    }

    [Fact]
    public void Machine_DoesNotMove_WithoutATick_SoPauseHoldsEveryState()
    {
        // The game pauses by not stepping the worker: the machine has no clock of its own.
        var m = InEncounter();
        int ticks = m.TicksInState;
        var copy = m;
        Assert.Equal(copy.State, m.State);
        Assert.Equal(ticks, m.TicksInState);
        Assert.Equal(HeroFateEvent.None, m.Step(in Settings, Dead()));
        Assert.Equal(ticks + 1, m.TicksInState);
    }

    private static (PawnHealthSet Health, HumanoidCombatAnatomy Anatomy) HeartDestroyed()
    {
        var anatomy = new HumanoidCombatAnatomy();
        var health = PawnHealthSet.CreateFresh();
        anatomy.GetPart(PawnBodyPartIndex.Torso).CurrentBleedRateMlPerTick = 3.0f;
        health.BloodLoss = 0.7f;
        health.InflictDamage(PawnBodyPartIndex.Heart, 1000.0f);
        Assert.True(health.IsDead);
        return (health, anatomy);
    }

    [Fact]
    public void AmuletMend_BringsTheBodyToTheEdgeOfLife_NotAFullHeal()
    {
        var (health, anatomy) = HeartDestroyed();
        HeroFateRules.ApplyAmuletMend(ref health, anatomy, in Settings);

        Assert.False(health.IsDead);
        Assert.Equal(Settings.MendPartFloor, health.GetPartEfficiency(PawnBodyPartIndex.Heart), 3);
        Assert.Equal(Settings.MendBloodLossCeiling, health.BloodLoss, 3);
        Assert.Equal(0.0f, anatomy.ActiveBleedMlPerTick);
        // The body stays alive in the capacity step (it is not killed again at once).
        health.CalculateCapacities(out float consciousness, out _, out _, out _, out _, out _, out _, out _);
        Assert.False(health.IsDead);
        Assert.True(consciousness > 0.0f);

        // The wounds then close through the normal wound model.
        var combat = AnatomicalCombatSettings.Default;
        float heart = health.GetPartEfficiency(PawnBodyPartIndex.Heart);
        for (int i = 0; i < 600; i++) AnatomicalCombatResolver.StepHealing(anatomy, in combat, ref health);
        Assert.True(health.GetPartEfficiency(PawnBodyPartIndex.Heart) > heart);
        Assert.True(health.GetPartEfficiency(PawnBodyPartIndex.Heart) < 1.0f);
    }

    [Fact]
    public void AmuletMend_DoesNotGrowASeveredLimbBack()
    {
        var anatomy = new HumanoidCombatAnatomy();
        var health = PawnHealthSet.CreateFresh();
        anatomy.GetPart(PawnBodyPartIndex.LeftArm).IsAmputated = true;
        health.AmputatePart(PawnBodyPartIndex.LeftArm);
        health.InflictDamage(PawnBodyPartIndex.Heart, 1000.0f);
        HeroFateRules.ApplyAmuletMend(ref health, anatomy, in Settings);
        Assert.Equal(0.0f, health.GetPartEfficiency(PawnBodyPartIndex.LeftArm));
        Assert.Equal(0.0f, health.GetPartEfficiency(PawnBodyPartIndex.LeftHand));
        Assert.True(health.GetPartEfficiency(PawnBodyPartIndex.Heart) > 0.0f);
    }

    [Fact]
    public void IsDecapitated_ReadsTheSeveredNeckOrHead()
    {
        var anatomy = new HumanoidCombatAnatomy();
        var health = PawnHealthSet.CreateFresh();
        Assert.False(HeroFateRules.IsDecapitated(anatomy, in health));
        health.InflictDamage(PawnBodyPartIndex.Head, 1000.0f); // crushed, not cut off
        Assert.False(HeroFateRules.IsDecapitated(anatomy, in health));

        var cut = new HumanoidCombatAnatomy();
        var cutHealth = PawnHealthSet.CreateFresh();
        cut.GetPart(PawnBodyPartIndex.Neck).IsAmputated = true;
        cutHealth.AmputatePart(PawnBodyPartIndex.Neck);
        Assert.True(cutHealth.IsDead);
        Assert.True(HeroFateRules.IsDecapitated(cut, in cutHealth));
    }

    [Fact]
    public void HealingTouch_SpendsFaithPower_HealsAndCoolsDown()
    {
        var anatomy = new HumanoidCombatAnatomy();
        var target = PawnHealthSet.CreateFresh();
        target.InflictDamage(PawnBodyPartIndex.Torso, 20.0f);
        anatomy.GetPart(PawnBodyPartIndex.Torso).CurrentBleedRateMlPerTick = 2.0f;
        float before = target.GetPartEfficiency(PawnBodyPartIndex.Torso);
        var reservoir = new FaithPowerReservoir { Meme = FaithMemeKind.EarthForge, Power = Settings.HealCost * 3 };
        int cooldown = 0;

        var result = HeroFateRules.TryHealingTouch(true, ref cooldown, Settings.TouchReachMeters, ref reservoir, in Settings, in Faith, ref target, anatomy, out float healed);
        Assert.Equal(HealingTouchResult.Healed, result);
        Assert.True(healed > 0.0f);
        Assert.True(target.GetPartEfficiency(PawnBodyPartIndex.Torso) > before);
        Assert.Equal(0.0f, anatomy.ActiveBleedMlPerTick);
        Assert.Equal(Settings.HealCost * 2, reservoir.Power, 3);
        Assert.Equal(Settings.HealCooldownTicks, cooldown);

        Assert.Equal(HealingTouchResult.CoolingDown, HeroFateRules.TryHealingTouch(true, ref cooldown, 0, ref reservoir, in Settings, in Faith, ref target, anatomy, out _));
        for (int i = 0; i < Settings.HealCooldownTicks; i++) HeroFateRules.StepCooldown(ref cooldown);
        Assert.Equal(0, cooldown);
    }

    [Fact]
    public void HealingTouch_RefusesWithNoGift_OutOfReach_AndWithNoPower_AndChangesNothing()
    {
        var target = PawnHealthSet.CreateFresh();
        target.InflictDamage(PawnBodyPartIndex.Torso, 20.0f);
        float before = target.GetPartEfficiency(PawnBodyPartIndex.Torso);
        var reservoir = new FaithPowerReservoir { Power = Settings.HealCost * 3 };
        int cooldown = 0;
        Assert.Equal(HealingTouchResult.NoGift, HeroFateRules.TryHealingTouch(false, ref cooldown, 0, ref reservoir, in Settings, in Faith, ref target, null, out _));
        Assert.Equal(HealingTouchResult.OutOfReach, HeroFateRules.TryHealingTouch(true, ref cooldown, Settings.TouchReachMeters + 0.1f, ref reservoir, in Settings, in Faith, ref target, null, out _));
        var empty = new FaithPowerReservoir { Power = Settings.HealCost * 0.5 };
        Assert.Equal(HealingTouchResult.NotEnoughPower, HeroFateRules.TryHealingTouch(true, ref cooldown, 0, ref empty, in Settings, in Faith, ref target, null, out _));
        Assert.Equal(before, target.GetPartEfficiency(PawnBodyPartIndex.Torso));
        Assert.Equal(Settings.HealCost * 3, reservoir.Power, 3);
        Assert.Equal(0, cooldown);
    }

    [Fact]
    public void Spirit_FloatsAtTheSliderSpeed_AndStaysOnTheLeash()
    {
        var anchor = new Vector3(10, 50, 10);
        var p = HeroFateRules.StepSpirit(anchor, Vector3.UnitY, anchor, in Settings);
        Assert.Equal(Settings.SpiritSpeedMs / 60.0f, p.Y - anchor.Y, 4);
        for (int i = 0; i < 60 * 600; i++) p = HeroFateRules.StepSpirit(p, Vector3.UnitX, anchor, in Settings);
        Assert.Equal(Settings.SpiritLeashMeters, Vector3.Distance(p, anchor), 3);
    }

    [Fact]
    public void Amulet_IsAWorldItem_DroppedPickedUpByContactAndTakenByAThief()
    {
        var amulet = new FateAmulet();
        Assert.False(amulet.Exists);
        amulet.GiveToHero();
        Assert.True(amulet.WornByHero);
        amulet.PutOnGround(new Vector3(5, 10, 5));
        Assert.False(amulet.TryHeroPickUp(new Vector3(5 + Settings.TouchReachMeters + 1, 10, 5), Settings.TouchReachMeters));
        Assert.True(amulet.TryHeroPickUp(new Vector3(5.5f, 10, 5), Settings.TouchReachMeters));
        amulet.GiveToPerson(4);
        Assert.Equal(AmuletHolder.Person, amulet.Holder);
        Assert.Equal(4, amulet.PersonIndex);
    }

    [Fact]
    public void ThiefRule_GreedFirst_ThenDislike_NeverAFriend()
    {
        Assert.Equal(-1, FateAmulet.ChooseThief(new[] { new AmuletWitness(0, 3, false, 10), new AmuletWitness(1, 1, false, 0) }));
        Assert.Equal(2, FateAmulet.ChooseThief(new[] { new AmuletWitness(0, 1, false, -5), new AmuletWitness(2, 9, true, 30) }));
        Assert.Equal(1, FateAmulet.ChooseThief(new[] { new AmuletWitness(0, 8, false, -5), new AmuletWitness(1, 2, false, -1) }));
        Assert.Equal(5, FateAmulet.ChooseThief(new[] { new AmuletWitness(4, 6, true, 0), new AmuletWitness(5, 2, true, 0) }));
    }

    [Fact]
    public void ThiefApproach_WalksUntilWithinPickupReach_BeforePickingUpAmulet()
    {
        var amulet = new FateAmulet();
        amulet.PutOnGround(new Vector3(12.0f, 5.0f, 0.0f));
        var thiefPos = new Vector3(0.0f, 5.0f, 0.0f);
        const float reach = FateAmulet.DefaultThiefPickupReachMeters;
        Assert.Equal(2.0f, reach);

        // At 12 m away, direct pickup is refused and the amulet stays on the ground.
        Assert.False(amulet.TryPersonPickUp(3, thiefPos, reach));
        Assert.Equal(AmuletHolder.Ground, amulet.Holder);

        // Stepping 1 m per tick approaches without picking up until distance <= 2.0 m.
        int steps = 0;
        while (!amulet.StepThiefApproach(3, ref thiefPos, maxStepMeters: 1.0f, pickupReachMeters: reach))
        {
            steps++;
            Assert.Equal(AmuletHolder.Ground, amulet.Holder);
            Assert.True(Vector3.Distance(thiefPos, amulet.GroundPosition) > reach);
            Assert.True(steps < 20);
        }

        Assert.Equal(9, steps); // 12 -> 11 -> ... -> 2 m on step 10 (9 false iterations)
        Assert.Equal(AmuletHolder.Person, amulet.Holder);
        Assert.Equal(3, amulet.PersonIndex);
        Assert.True(Vector3.Distance(thiefPos, amulet.GroundPosition) <= reach);

        // Invalid index or non-Ground holder never picks up.
        var worn = new FateAmulet();
        worn.GiveToHero();
        Assert.False(worn.StepThiefApproach(1, ref thiefPos, 1.0f, reach));
        Assert.False(amulet.TryPersonPickUp(-1, amulet.GroundPosition, reach));
    }

    [Fact]
    public void AmuletArchetype_IsRegistered_AsAWearable()
    {
        var def = Chimera.Core.Macro.Items.SimItemArchetypeRegistry.GetDefinition(Chimera.Core.Macro.Items.SimItemArchetypeId.EmberHeartAmulet);
        Assert.Equal(Chimera.Core.Macro.Items.SimItemArchetypeId.EmberHeartAmulet, def.ArchetypeId);
        Assert.Equal("ember_heart_amulet", Chimera.Core.Macro.Items.SimItemArchetypeRegistry.GetCanonicalKey(Chimera.Core.Macro.Items.SimItemArchetypeId.EmberHeartAmulet));
        Assert.True((def.Capabilities & Chimera.Core.Macro.Items.SimItemCapabilityFlags.WearableApparel) != 0);
    }
}
