using System;
using Xunit;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Tests.Micro;

public class FaithPowerReservoirTests
{
    private static readonly FaithPowerSettings Settings = FaithPowerSettings.FromBank(new ContinuousParameterBank());
    private const ulong TicksPerMinute = 60UL * 60UL;

    private static FaithCongregationSample Congregation(int believers, int praying, float devotion = 0.8f)
    {
        var sample = new FaithCongregationSample();
        var profile = new PawnFaithProfile { Meme = FaithMemeKind.EarthForge, Devotion = devotion };
        for (int i = 0; i < believers; i++)
        {
            sample.AddBeliever(in profile, FaithMemeKind.EarthForge, isPraying: i < praying);
        }
        return sample;
    }

    private static double PowerAfter(in FaithCongregationSample congregation, ulong ticks)
    {
        var reservoir = new FaithPowerReservoir { Meme = FaithMemeKind.EarthForge };
        for (ulong t = 0; t < ticks; t++)
        {
            FaithPowerEngine.Step(ref reservoir, in Settings, in congregation, 1);
        }
        return reservoir.Power;
    }

    [Fact]
    public void Step_PowerChange_EqualsTotalInflowMinusTotalOutflow()
    {
        var reservoir = new FaithPowerReservoir { Meme = FaithMemeKind.EarthForge, Power = 12.5 };
        double start = reservoir.Power;
        var mixed = Congregation(believers: 3, praying: 1);
        var idle = Congregation(believers: 3, praying: 0);

        for (ulong t = 0; t < TicksPerMinute * 5; t++)
        {
            var sample = (t / 600) % 2 == 0 ? mixed : idle;
            FaithPowerEngine.Step(ref reservoir, in Settings, in sample, 1);
            if (t == 1000) FaithPowerEngine.OfferSacrifice(ref reservoir, in Settings, valueCoins: 30.0f, massKg: 2.0f);
            if (t == 9000) Assert.True(FaithPowerEngine.TryInvokeBlessing(ref reservoir, in Settings, out _, out _));
        }

        Assert.True(reservoir.TotalSacrificeInflow > 0.0 && reservoir.TotalSpent > 0.0 && reservoir.TotalDecay > 0.0);
        Assert.Equal(reservoir.TotalInflow - reservoir.TotalOutflow, reservoir.Power - start, 9);
    }

    [Fact]
    public void Step_MoreBelievers_GivesMorePower()
    {
        double previous = 0.0;
        for (int believers = 1; believers <= 6; believers++)
        {
            double power = PowerAfter(Congregation(believers, praying: 0), TicksPerMinute);
            Assert.True(power > previous, $"{believers} believers: {power} is not more than {previous}");
            previous = power;
        }
    }

    [Fact]
    public void Step_MorePrayer_GivesMorePower()
    {
        double previous = 0.0;
        for (int praying = 0; praying <= 4; praying++)
        {
            double power = PowerAfter(Congregation(believers: 4, praying), TicksPerMinute);
            Assert.True(power > previous, $"{praying} praying: {power} is not more than {previous}");
            previous = power;
        }
    }

    [Fact]
    public void Step_HigherDevotion_GivesMorePower()
    {
        double low = PowerAfter(Congregation(believers: 2, praying: 1, devotion: 0.3f), TicksPerMinute);
        double high = PowerAfter(Congregation(believers: 2, praying: 1, devotion: 0.9f), TicksPerMinute);
        Assert.True(high > low);
    }

    [Fact]
    public void Step_NoBelievers_DecaysToZero()
    {
        var reservoir = new FaithPowerReservoir { Meme = FaithMemeKind.EarthForge, Power = 100.0 };
        var nobody = new FaithCongregationSample();
        ulong halfLifeTicks = (ulong)(Settings.DecayHalfLifeSeconds * 60.0f);

        FaithPowerEngine.Step(ref reservoir, in Settings, in nobody, halfLifeTicks);
        Assert.Equal(50.0, reservoir.Power, 6); // one half-life halves the power

        for (int i = 0; i < 60; i++) FaithPowerEngine.Step(ref reservoir, in Settings, in nobody, halfLifeTicks);
        Assert.True(reservoir.Power < 1e-12);
        Assert.True(reservoir.Power >= 0.0);
    }

    [Fact]
    public void Step_AllBelieversPray_NoDecay()
    {
        var reservoir = new FaithPowerReservoir { Meme = FaithMemeKind.EarthForge, Power = 100.0 };
        var allPray = Congregation(believers: 2, praying: 2);
        FaithPowerEngine.Step(ref reservoir, in Settings, in allPray, TicksPerMinute);
        Assert.Equal(0.0, reservoir.TotalDecay, 12);
        Assert.True(reservoir.Power > 100.0);
    }

    [Fact]
    public void AddBeliever_OtherFaith_AddsNothing()
    {
        var sample = new FaithCongregationSample();
        var heretic = new PawnFaithProfile { Meme = FaithMemeKind.MoonMystery, Devotion = 1.0f };
        var secular = PawnFaithProfile.CreateDefault();
        sample.AddBeliever(in heretic, FaithMemeKind.EarthForge, isPraying: true);
        sample.AddBeliever(in secular, FaithMemeKind.EarthForge, isPraying: true);
        Assert.Equal(0, sample.BelieverCount);
        Assert.Equal(0.0f, sample.PrayingDevotionSum);
    }

    [Fact]
    public void SacrificePower_LargerOffering_GivesMoreWithDiminishingReturn()
    {
        double small = FaithPowerEngine.SacrificePower(in Settings, 10.0f, 1.0f);
        double medium = FaithPowerEngine.SacrificePower(in Settings, 20.0f, 2.0f);
        double large = FaithPowerEngine.SacrificePower(in Settings, 1000.0f, 100.0f);
        double huge = FaithPowerEngine.SacrificePower(in Settings, 2000.0f, 200.0f);

        Assert.True(medium > small);
        Assert.True(medium < 2.0 * small); // diminishing return: twice the offering gives less than twice the power
        Assert.True(huge > large || huge == large);
        Assert.True(huge <= Settings.SacrificePowerCeiling);
        Assert.True(huge - large < medium - small);
    }

    [Fact]
    public void TryInvokeBlessing_TooLittlePower_ChangesNothing()
    {
        var reservoir = new FaithPowerReservoir { Meme = FaithMemeKind.EarthForge, Power = Settings.BlessingMinimumSpend * 0.5 };
        double before = reservoir.Power;
        Assert.False(FaithPowerEngine.TryInvokeBlessing(ref reservoir, in Settings, out double spent, out float strength));
        Assert.Equal(0.0, spent);
        Assert.Equal(0.0f, strength);
        Assert.Equal(before, reservoir.Power);
        Assert.Equal(0, reservoir.BlessingCount);
    }

    [Fact]
    public void BlessingStrength_RisesContinuouslyWithSpentPower()
    {
        float previous = 0.0f;
        for (int spent = 1; spent <= 200; spent++)
        {
            float strength = FaithPowerEngine.BlessingStrength(in Settings, spent);
            Assert.True(strength > previous);
            Assert.True(strength < 1.0f);
            previous = strength;
        }
    }

    [Fact]
    public void ApplyMending_HealsPartsPainAndBloodLoss_ButNotDestroyedParts()
    {
        var health = PawnHealthSet.CreateFresh();
        health.InflictDamage(PawnBodyPartIndex.LeftArm, 8.0f);
        health.AmputatePart(PawnBodyPartIndex.RightLeg);
        health.BloodLoss = 0.4f;
        float armBefore = health.GetPartEfficiency(PawnBodyPartIndex.LeftArm);
        float painBefore = health.Pain;
        float overallBefore = health.GetOverallHealthFraction();

        float healed = FaithPowerEngine.ApplyMending(ref health, in Settings, strength: 0.8f);

        Assert.True(healed > 0.0f);
        Assert.True(health.GetPartEfficiency(PawnBodyPartIndex.LeftArm) > armBefore);
        Assert.True(health.Pain < painBefore);
        Assert.True(health.BloodLoss < 0.4f);
        Assert.True(health.GetOverallHealthFraction() > overallBefore);
        Assert.Equal(0.0f, health.GetPartEfficiency(PawnBodyPartIndex.RightLeg));
    }

    [Fact]
    public void SerenityBlessing_RaisesTheMoodThatTheMoodModelReads()
    {
        var pool = new ThoughtMemoryPool();
        float before = pool.GetAggregateMoodOffset(0);
        float points = FaithPowerEngine.SerenityMoodPoints(in Settings, strength: 0.6f);
        pool.AddMemory(ThoughtMemoryDefId.DivineBlessing, points, 0.0f, 0,
            (long)(Settings.SerenityDurationSeconds * 60.0f), Settings.SerenityHalfLifeSeconds * 60.0f);
        float after = pool.GetAggregateMoodOffset(0);
        Assert.True(after - before > 0.0f);
        Assert.Equal(points, after - before, 3);
    }

    [Fact]
    public void Step_SacrificeAndBlessing_DoNotAllocate()
    {
        var reservoir = new FaithPowerReservoir { Meme = FaithMemeKind.EarthForge };
        var sample = Congregation(believers: 3, praying: 1);
        var health = PawnHealthSet.CreateFresh();
        FaithPowerEngine.Step(ref reservoir, in Settings, in sample, 1); // warm-up
        FaithPowerEngine.OfferSacrifice(ref reservoir, in Settings, 20.0f, 1.0f);
        FaithPowerEngine.TryInvokeBlessing(ref reservoir, in Settings, out _, out float warmStrength);
        FaithPowerEngine.ApplyMending(ref health, in Settings, warmStrength);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 10000; t++)
        {
            var step = Congregation(believers: 3, praying: t % 4);
            FaithPowerEngine.Step(ref reservoir, in Settings, in step, 1);
            if (t % 1000 == 0)
            {
                FaithPowerEngine.OfferSacrifice(ref reservoir, in Settings, 20.0f, 1.0f);
                if (FaithPowerEngine.TryInvokeBlessing(ref reservoir, in Settings, out _, out float strength))
                {
                    health.InflictDamage(PawnBodyPartIndex.Torso, 1.0f);
                    FaithPowerEngine.ApplyMending(ref health, in Settings, strength);
                }
            }
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static FaithPowerReservoir ReservoirWith(double power) => new() { Meme = FaithMemeKind.EarthForge, Power = power };

    [Fact]
    public void Ritual_WoundedBelieverWithEnoughPower_Asks()
    {
        var health = PawnHealthSet.CreateFresh();
        health.InflictDamage(PawnBodyPartIndex.Torso, 15.0f);
        float urgency = FaithPowerEngine.MendingUrgency(in health);
        Assert.True(urgency > 0.3f);
        Assert.True(FaithPowerEngine.ShouldAskForBlessing(ReservoirWith(30.0), in Settings, urgency, out float desire));
        Assert.True(desire >= Settings.RitualAskThreshold);
    }

    [Fact]
    public void Ritual_HealthyBeliever_DoesNotAsk()
    {
        var health = PawnHealthSet.CreateFresh();
        Assert.Equal(0.0f, FaithPowerEngine.MendingUrgency(in health));
        Assert.False(FaithPowerEngine.ShouldAskForBlessing(ReservoirWith(1000.0), in Settings, FaithPowerEngine.MendingUrgency(in health), out _));
        Assert.False(FaithPowerEngine.ShouldAskForBlessing(ReservoirWith(1000.0), in Settings, FaithPowerEngine.SerenityUrgency(in Settings, 0.9f), out _));
    }

    [Fact]
    public void Ritual_WithoutPower_DoesNotAsk()
    {
        var health = PawnHealthSet.CreateFresh();
        health.InflictDamage(PawnBodyPartIndex.Torso, 30.0f);
        float urgency = FaithPowerEngine.MendingUrgency(in health);
        Assert.False(FaithPowerEngine.ShouldAskForBlessing(ReservoirWith(0.0), in Settings, urgency, out float none));
        Assert.Equal(0.0f, none);
        Assert.False(FaithPowerEngine.ShouldAskForBlessing(ReservoirWith(Settings.BlessingMinimumSpend * 1.5), in Settings, urgency, out _));
    }

    [Fact]
    public void Ritual_DesireRisesContinuouslyWithUrgencyAndPower()
    {
        float previous = -1.0f;
        for (int step = 1; step <= 20; step++)
        {
            FaithPowerEngine.ShouldAskForBlessing(ReservoirWith(100.0), in Settings, step / 20.0f, out float desire);
            Assert.True(desire > previous);
            previous = desire;
        }
        FaithPowerEngine.ShouldAskForBlessing(ReservoirWith(20.0), in Settings, 0.5f, out float low);
        FaithPowerEngine.ShouldAskForBlessing(ReservoirWith(80.0), in Settings, 0.5f, out float high);
        Assert.True(high > low);
        Assert.True(FaithPowerEngine.SerenityUrgency(in Settings, 0.1f) > FaithPowerEngine.SerenityUrgency(in Settings, 0.3f));
    }

    [Fact]
    public void Ritual_IsDeterministic()
    {
        var health = PawnHealthSet.CreateFresh();
        health.InflictDamage(PawnBodyPartIndex.LeftArm, 7.0f);
        bool a = FaithPowerEngine.ShouldAskForBlessing(ReservoirWith(42.0), in Settings, FaithPowerEngine.MendingUrgency(in health), out float da);
        bool b = FaithPowerEngine.ShouldAskForBlessing(ReservoirWith(42.0), in Settings, FaithPowerEngine.MendingUrgency(in health), out float db);
        Assert.Equal(a, b);
        Assert.Equal(da, db);
    }

    [Theory]
    [InlineData(PawnJobKind.Idle, false)]
    [InlineData(PawnJobKind.SeekRecreation, false)]
    [InlineData(PawnJobKind.SeekFood, true)]
    [InlineData(PawnJobKind.SeekBed, true)]
    [InlineData(PawnJobKind.ExecuteBreakDirective, true)]
    [InlineData(PawnJobKind.MineVoxel, true)]
    [InlineData(PawnJobKind.ConstructStructure, true)]
    public void JobEndsPrayer_OnlyIdleAndRecreationWait(PawnJobKind job, bool endsPrayer)
    {
        Assert.Equal(endsPrayer, FaithPowerEngine.JobEndsPrayer(job));
    }

    [Fact]
    public void SerenityUrgencyFromTarget_AGrantedBlessingLowersTheUrgencyAtOnce()
    {
        float before = FaithPowerEngine.SerenityUrgencyFromTarget(in Settings, 0.20f, 0.0f);
        float after = FaithPowerEngine.SerenityUrgencyFromTarget(in Settings, 0.20f, 10.0f); // the blessing memory adds 10 points
        Assert.Equal(FaithPowerEngine.SerenityUrgency(in Settings, 0.20f), before);
        Assert.Equal(FaithPowerEngine.SerenityUrgency(in Settings, 0.30f), after, 5);
        Assert.True(after < before);
    }

    [Fact]
    public void Ritual_SixtySecondPrayer_AtMood020AndPower100_GivesExactlyOneSerenityBlessing()
    {
        // Before the fix: 3 blessings in 3 s (power 100 -> 12.5) because the mood itself rises slowly.
        var reservoir = ReservoirWith(100.0);
        var session = new FaithRitualSession();
        session.Begin();
        float blessingMoodPoints = 0.0f;
        int serenityBlessings = 0;
        for (int second = 0; second < 60; second++)
        {
            float serenity = FaithPowerEngine.SerenityUrgencyFromTarget(in Settings, 0.20f, blessingMoodPoints);
            var kind = FaithPowerEngine.ChooseRitualBlessing(in reservoir, in Settings, ref session, 0.0f, serenity, out _, out _);
            if (kind != FaithBlessingKind.Serenity) continue;
            Assert.True(FaithPowerEngine.TryInvokeBlessing(ref reservoir, in Settings, out _, out float strength));
            blessingMoodPoints += FaithPowerEngine.SerenityMoodPoints(in Settings, strength);
            serenityBlessings++;
        }
        Assert.Equal(1, serenityBlessings);
        Assert.True(reservoir.Power > 40.0, $"One blessing must not drain the reservoir; power is {reservoir.Power:F1}.");

        // A new prayer session may ask again.
        session.Begin();
        float urgency = FaithPowerEngine.SerenityUrgencyFromTarget(in Settings, 0.05f, 0.0f);
        Assert.Equal(FaithBlessingKind.Serenity, FaithPowerEngine.ChooseRitualBlessing(in reservoir, in Settings, ref session, 0.0f, urgency, out _, out _));
    }

    [Fact]
    public void HeroPrayer_StopsWhenTheHeroLeaves_WithNoPrayerInflowAndNoRitualAfterIt()
    {
        var reservoir = ReservoirWith(10.0);
        int ticks = 600;
        ulong tick = 59;
        double prayerInflowAtStop = 0.0;
        for (int i = 0; i < 400; i++, tick++)
        {
            bool inReach = i < 200; // the Hero walks away after 200 ticks
            var step = FaithPowerEngine.StepHeroPrayer(ticks, alive: true, inReach, out ticks);
            bool prays = FaithPowerEngine.PraysThisTick(step);
            if (i == 200)
            {
                Assert.Equal(HeroPrayerTick.Stopped, step);
                Assert.Equal(0, ticks);
                prayerInflowAtStop = reservoir.TotalPrayerInflow;
            }
            if (i >= 200)
            {
                Assert.False(prays, $"The Hero must not pray at tick {i}.");
                Assert.False(FaithPowerEngine.IsRitualTick(prays, tick), "No ritual may run after the stop.");
            }
            FaithPowerEngine.Step(ref reservoir, in Settings, Congregation(1, prays ? 1 : 0), 1);
        }
        Assert.Equal(prayerInflowAtStop, reservoir.TotalPrayerInflow);
        Assert.True(reservoir.TotalPrayerInflow > 0.0, "The Hero prayed for 200 ticks before leaving.");
    }

    [Fact]
    public void HeroPrayer_LastTickPrays_ThenTheSessionEnds()
    {
        Assert.Equal(HeroPrayerTick.Prays, FaithPowerEngine.StepHeroPrayer(2, true, true, out int next));
        Assert.Equal(1, next);
        Assert.Equal(HeroPrayerTick.Ended, FaithPowerEngine.StepHeroPrayer(next, true, true, out next));
        Assert.True(FaithPowerEngine.PraysThisTick(HeroPrayerTick.Ended));
        Assert.Equal(HeroPrayerTick.NotPraying, FaithPowerEngine.StepHeroPrayer(next, true, true, out next));
        Assert.Equal(HeroPrayerTick.Stopped, FaithPowerEngine.StepHeroPrayer(50, alive: false, inReach: true, out next));
        Assert.Equal(0, next);
    }
}
