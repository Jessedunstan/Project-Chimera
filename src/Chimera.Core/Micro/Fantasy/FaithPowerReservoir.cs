using System;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;

namespace Chimera.Core.Micro.Fantasy;

/// <summary>A blessing (miracle) that a faith can grant when its reservoir holds enough power.</summary>
public enum FaithBlessingKind : byte
{
    None = 0,
    Serenity = 1, // a good thought memory in each believer: the mood model reads it
    Mending = 2   // wound healing and pain relief in the health of each believer
}

/// <summary>Faith power parameters from the slider bank (no fixed values in the engine).</summary>
public readonly struct FaithPowerSettings
{
    /// <summary>Power each second from one believer at full devotion, when they do not pray.</summary>
    public float DevotionPowerPerSecond { get; }
    /// <summary>Power each second from one praying believer at full devotion.</summary>
    public float PrayerPowerPerSecond { get; }
    /// <summary>Half-life of the reservoir, s, when no believer prays.</summary>
    public float DecayHalfLifeSeconds { get; }
    /// <summary>The power that a sacrifice of a very large value approaches.</summary>
    public float SacrificePowerCeiling { get; }
    /// <summary>The offering value at which a sacrifice gives 63% of the ceiling.</summary>
    public float SacrificeValueScale { get; }
    /// <summary>The value of one kilogram of offered mass.</summary>
    public float SacrificeValuePerKg { get; }
    /// <summary>A blessing does not happen when it can spend less than this power.</summary>
    public float BlessingMinimumSpend { get; }
    /// <summary>The fraction of the reservoir that one blessing spends.</summary>
    public float BlessingSpendFraction { get; }
    /// <summary>The spent power at which the blessing strength is 63%.</summary>
    public float BlessingStrengthScale { get; }
    /// <summary>Mood points of a Serenity blessing at full strength.</summary>
    public float SerenityMaxMoodPoints { get; }
    /// <summary>Half-life of the Serenity thought memory, s.</summary>
    public float SerenityHalfLifeSeconds { get; }
    /// <summary>Duration of the Serenity thought memory, s.</summary>
    public float SerenityDurationSeconds { get; }
    /// <summary>Fraction of missing part health, pain and blood loss that a Mending blessing removes at full strength.</summary>
    public float MendingMaxFraction { get; }
    /// <summary>Duration of one prayer, s.</summary>
    public float PrayerSessionSeconds { get; }
    /// <summary>Maximum distance between a person who prays or sacrifices and the altar, m.</summary>
    public float AltarReachMeters { get; }
    /// <summary>The lowest devotion of a new believer.</summary>
    public float BelieverDevotionMin { get; }
    /// <summary>The highest devotion of a new believer.</summary>
    public float BelieverDevotionMax { get; }
    /// <summary>A praying believer asks for a blessing when urgency x strength of the blessing reaches this value.</summary>
    public float RitualAskThreshold { get; }
    /// <summary>The mood [0, 1] below which a believer feels a need for Serenity. The need grows as the mood falls.</summary>
    public float SerenityMoodNeed { get; }

    public FaithPowerSettings(
        float devotionPowerPerSecond, float prayerPowerPerSecond, float decayHalfLifeSeconds,
        float sacrificePowerCeiling, float sacrificeValueScale, float sacrificeValuePerKg,
        float blessingMinimumSpend, float blessingSpendFraction, float blessingStrengthScale,
        float serenityMaxMoodPoints, float serenityHalfLifeSeconds, float serenityDurationSeconds,
        float mendingMaxFraction, float prayerSessionSeconds, float altarReachMeters,
        float believerDevotionMin, float believerDevotionMax,
        float ritualAskThreshold, float serenityMoodNeed)
    {
        RitualAskThreshold = ritualAskThreshold;
        SerenityMoodNeed = serenityMoodNeed;
        DevotionPowerPerSecond = devotionPowerPerSecond;
        PrayerPowerPerSecond = prayerPowerPerSecond;
        DecayHalfLifeSeconds = decayHalfLifeSeconds;
        SacrificePowerCeiling = sacrificePowerCeiling;
        SacrificeValueScale = sacrificeValueScale;
        SacrificeValuePerKg = sacrificeValuePerKg;
        BlessingMinimumSpend = blessingMinimumSpend;
        BlessingSpendFraction = blessingSpendFraction;
        BlessingStrengthScale = blessingStrengthScale;
        SerenityMaxMoodPoints = serenityMaxMoodPoints;
        SerenityHalfLifeSeconds = serenityHalfLifeSeconds;
        SerenityDurationSeconds = serenityDurationSeconds;
        MendingMaxFraction = mendingMaxFraction;
        PrayerSessionSeconds = prayerSessionSeconds;
        AltarReachMeters = altarReachMeters;
        BelieverDevotionMin = believerDevotionMin;
        BelieverDevotionMax = believerDevotionMax;
    }

    public static FaithPowerSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new FaithPowerSettings(
            bank.GetSliderValue(SliderId.FaithDevotionPowerRate),
            bank.GetSliderValue(SliderId.FaithPrayerPowerRate),
            bank.GetSliderValue(SliderId.FaithDecayHalfLife),
            bank.GetSliderValue(SliderId.FaithSacrificePowerCeiling),
            bank.GetSliderValue(SliderId.FaithSacrificeValueScale),
            bank.GetSliderValue(SliderId.FaithSacrificeValuePerKg),
            bank.GetSliderValue(SliderId.FaithBlessingMinimumSpend),
            bank.GetSliderValue(SliderId.FaithBlessingSpendFraction),
            bank.GetSliderValue(SliderId.FaithBlessingStrengthScale),
            bank.GetSliderValue(SliderId.FaithSerenityMaxMoodPoints),
            bank.GetSliderValue(SliderId.FaithSerenityHalfLife),
            bank.GetSliderValue(SliderId.FaithSerenityDuration),
            bank.GetSliderValue(SliderId.FaithMendingMaxFraction),
            bank.GetSliderValue(SliderId.FaithPrayerSessionDuration),
            bank.GetSliderValue(SliderId.FaithAltarReach),
            bank.GetSliderValue(SliderId.FaithBelieverDevotionMin),
            bank.GetSliderValue(SliderId.FaithBelieverDevotionMax),
            bank.GetSliderValue(SliderId.FaithRitualAskThreshold),
            bank.GetSliderValue(SliderId.FaithSerenityMoodNeed));
    }
}

/// <summary>The believers of one faith in one step: how many there are, how devoted, and who prays.</summary>
public struct FaithCongregationSample
{
    public int BelieverCount;
    public float DevotionSum;
    public int PrayingCount;
    public float PrayingDevotionSum;

    /// <summary>Adds one believer of the faith. A person of another faith or of no faith adds nothing.</summary>
    public void AddBeliever(in PawnFaithProfile profile, FaithMemeKind faith, bool isPraying)
    {
        if (profile.Meme == FaithMemeKind.None || profile.Meme != faith) return;
        float devotion = Math.Clamp(profile.Devotion, 0.0f, 1.0f);
        BelieverCount++;
        DevotionSum += devotion;
        if (isPraying)
        {
            PrayingCount++;
            PrayingDevotionSum += devotion;
        }
    }
}

/// <summary>
/// The continuous power reservoir of one faith. Power comes in from devotion, prayer and sacrifice.
/// Power goes out by decay (when few believers pray) and when a blessing spends it.
/// The totals let a test check conservation: power change = total in - total out.
/// </summary>
public struct FaithPowerReservoir
{
    public FaithMemeKind Meme;
    public double Power;
    public double TotalDevotionInflow;
    public double TotalPrayerInflow;
    public double TotalSacrificeInflow;
    public double TotalDecay;
    public double TotalSpent;
    public float LastInflowPerSecond;
    public float LastDecayPerSecond;
    public int LastBelieverCount;
    public int LastPrayingCount;
    public int SacrificeCount;
    public int BlessingCount;

    public readonly double TotalInflow => TotalDevotionInflow + TotalPrayerInflow + TotalSacrificeInflow;
    public readonly double TotalOutflow => TotalDecay + TotalSpent;
}


/// <summary>What one tick did to the prayer session of the Hero.</summary>
public enum HeroPrayerTick : byte
{
    NotPraying = 0,
    Prays = 1,
    /// <summary>The Hero died or left the altar: the session stops, and the Hero does not pray in this tick.</summary>
    Stopped = 2,
    /// <summary>The last tick of the session: the Hero prays in this tick, then the session ends.</summary>
    Ended = 3
}

/// <summary>The ritual blessings of one prayer session (simulation worker). Clear it with <see cref="Begin"/> when a session starts.</summary>
public struct FaithRitualSession
{
    public bool SerenityGranted;
    public bool MendingGranted;

    public void Begin()
    {
        SerenityGranted = false;
        MendingGranted = false;
    }
}

/// <summary>
/// Steps faith power reservoirs, adds sacrifices and grants blessings. All curves are continuous (no tiers).
/// Pure functions on structs: zero heap allocation.
/// </summary>
public static class FaithPowerEngine
{
    private const double TicksPerSecond = 60.0; // the fixed simulation rate (60 Hz)

    /// <summary>
    /// Advances one reservoir by a number of 60 Hz ticks. Inflow = devotion of all believers plus prayer of the believers
    /// who pray. Decay is exponential, and its rate falls in proportion to the share of believers who pray.
    /// </summary>
    public static void Step(ref FaithPowerReservoir reservoir, in FaithPowerSettings settings, in FaithCongregationSample congregation, ulong elapsedTicks)
    {
        double seconds = elapsedTicks / TicksPerSecond;
        double devotionRate = Math.Max(0.0f, settings.DevotionPowerPerSecond) * Math.Max(0.0f, congregation.DevotionSum);
        double prayerRate = Math.Max(0.0f, settings.PrayerPowerPerSecond) * Math.Max(0.0f, congregation.PrayingDevotionSum);
        double devotionIn = devotionRate * seconds;
        double prayerIn = prayerRate * seconds;

        double prayingShare = congregation.BelieverCount > 0
            ? Math.Clamp((double)congregation.PrayingCount / congregation.BelieverCount, 0.0, 1.0)
            : 0.0;
        double decayRate = Math.Log(2.0) / Math.Max(1.0f, settings.DecayHalfLifeSeconds) * (1.0 - prayingShare);

        reservoir.Power += devotionIn + prayerIn;
        double decay = reservoir.Power * (1.0 - Math.Exp(-decayRate * seconds));
        reservoir.Power -= decay;

        reservoir.TotalDevotionInflow += devotionIn;
        reservoir.TotalPrayerInflow += prayerIn;
        reservoir.TotalDecay += decay;
        reservoir.LastInflowPerSecond = (float)(devotionRate + prayerRate);
        reservoir.LastDecayPerSecond = (float)(reservoir.Power * decayRate);
        reservoir.LastBelieverCount = congregation.BelieverCount;
        reservoir.LastPrayingCount = congregation.PrayingCount;
    }

    /// <summary>
    /// The power of one offering: value plus mass (as value), on a saturating curve. A larger offering gives more power,
    /// with a diminishing return: power = ceiling x (1 - e^(-offering / scale)).
    /// </summary>
    public static double SacrificePower(in FaithPowerSettings settings, float valueCoins, float massKg)
    {
        double offering = Math.Max(0.0f, valueCoins) + (Math.Max(0.0f, massKg) * Math.Max(0.0f, settings.SacrificeValuePerKg));
        return Math.Max(0.0f, settings.SacrificePowerCeiling) * (1.0 - Math.Exp(-offering / Math.Max(1e-3f, settings.SacrificeValueScale)));
    }

    /// <summary>Adds the power of one offered item to the reservoir. Returns the added power.</summary>
    public static double OfferSacrifice(ref FaithPowerReservoir reservoir, in FaithPowerSettings settings, float valueCoins, float massKg)
    {
        double gain = SacrificePower(in settings, valueCoins, massKg);
        reservoir.Power += gain;
        reservoir.TotalSacrificeInflow += gain;
        reservoir.SacrificeCount++;
        return gain;
    }

    /// <summary>The strength [0, 1) of a blessing that spends this power: 1 - e^(-spent / scale).</summary>
    public static float BlessingStrength(in FaithPowerSettings settings, double spentPower)
        => (float)(1.0 - Math.Exp(-Math.Max(0.0, spentPower) / Math.Max(1e-3f, settings.BlessingStrengthScale)));

    /// <summary>
    /// The faithful ask for a blessing. The blessing spends a fraction of the reservoir. If that fraction is less than
    /// the minimum spend, the blessing does not happen and the reservoir does not change.
    /// </summary>
    public static bool TryInvokeBlessing(ref FaithPowerReservoir reservoir, in FaithPowerSettings settings, out double spentPower, out float strength)
    {
        spentPower = reservoir.Power * Math.Clamp(settings.BlessingSpendFraction, 0.0f, 1.0f);
        if (spentPower <= 0.0 || spentPower < settings.BlessingMinimumSpend)
        {
            spentPower = 0.0;
            strength = 0.0f;
            return false;
        }
        reservoir.Power -= spentPower;
        reservoir.TotalSpent += spentPower;
        reservoir.BlessingCount++;
        strength = BlessingStrength(in settings, spentPower);
        return true;
    }

    /// <summary>Mood points of a Serenity thought memory for a blessing of this strength.</summary>
    public static float SerenityMoodPoints(in FaithPowerSettings settings, float strength)
        => Math.Max(0.0f, settings.SerenityMaxMoodPoints) * Math.Clamp(strength, 0.0f, 1.0f);

    /// <summary>
    /// Mending: removes a fraction (max fraction x strength) of the missing health of each part that is not destroyed,
    /// and the same fraction of pain and blood loss. A destroyed or severed part does not grow back.
    /// Returns the total part health that came back.
    /// </summary>
    public static unsafe float ApplyMending(ref PawnHealthSet health, in FaithPowerSettings settings, float strength)
    {
        if (health.IsDead) return 0.0f;
        float fraction = Math.Clamp(settings.MendingMaxFraction, 0.0f, 1.0f) * Math.Clamp(strength, 0.0f, 1.0f);
        float healed = 0.0f;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            float current = health.PartHealth[i];
            if (current <= 0.0f) continue;
            float maxHp = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).MaxHp;
            float gain = MathF.Max(0.0f, maxHp - current) * fraction;
            health.PartHealth[i] = current + gain;
            healed += gain;
        }
        health.Pain = Math.Clamp(health.Pain * (1.0f - fraction), 0.0f, 1.0f);
        health.BloodLoss = Math.Clamp(health.BloodLoss * (1.0f - fraction), 0.0f, 1.0f);
        return healed;
    }

    /// <summary>
    /// The urgency [0, 1] of a Mending blessing for one believer: the largest of pain, blood loss and the missing
    /// health fraction of any part that is not destroyed. A healthy or dead believer has no urgency.
    /// </summary>
    public static unsafe float MendingUrgency(in PawnHealthSet health)
    {
        if (health.IsDead) return 0.0f;
        float urgency = MathF.Max(Math.Clamp(health.Pain, 0.0f, 1.0f), Math.Clamp(health.BloodLoss, 0.0f, 1.0f));
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            float current = health.PartHealth[i];
            if (current <= 0.0f) continue;
            float maxHp = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).MaxHp;
            if (maxHp > 0.0f) urgency = MathF.Max(urgency, Math.Clamp(1.0f - (current / maxHp), 0.0f, 1.0f));
        }
        return urgency;
    }

    /// <summary>The urgency [0, 1] of a Serenity blessing: 0 at or above the mood need, 1 at mood 0, linear between.</summary>
    public static float SerenityUrgency(in FaithPowerSettings settings, float mood01)
    {
        float need = Math.Clamp(settings.SerenityMoodNeed, 1e-3f, 1.0f);
        return Math.Clamp((need - mood01) / need, 0.0f, 1.0f);
    }

    /// <summary>
    /// One 60 Hz tick of the Hero prayer session. <paramref name="ticksLeft"/> is the count before the tick; the new
    /// count is <paramref name="nextTicksLeft"/>. A Hero who is dead or out of reach stops at once and does not pray.
    /// </summary>
    public static HeroPrayerTick StepHeroPrayer(int ticksLeft, bool alive, bool inReach, out int nextTicksLeft)
    {
        if (ticksLeft <= 0)
        {
            nextTicksLeft = 0;
            return HeroPrayerTick.NotPraying;
        }
        if (!alive || !inReach)
        {
            nextTicksLeft = 0;
            return HeroPrayerTick.Stopped;
        }
        nextTicksLeft = ticksLeft - 1;
        return nextTicksLeft == 0 ? HeroPrayerTick.Ended : HeroPrayerTick.Prays;
    }

    /// <summary>True when the Hero prays in this tick (counts as a praying believer and can start the ritual).</summary>
    public static bool PraysThisTick(HeroPrayerTick tick) => tick is HeroPrayerTick.Prays or HeroPrayerTick.Ended;

    /// <summary>The ritual runs once a second (every 60th micro-tick), and only while a believer prays.</summary>
    public static bool IsRitualTick(bool anyBelieverPrays, ulong microTick) => anyBelieverPrays && microTick % 60UL == 0UL;

    /// <summary>Mood points for one unit of mood (ContinuousMoodModel.CalculateTargetMood divides the offsets by 100).</summary>
    public const float MoodPointsPerUnit = 100.0f;

    /// <summary>
    /// The Serenity urgency from the mood TARGET: the current mood plus the mood offset of the active blessing memories.
    /// The mood itself rises slowly, so a blessing that was just granted must lower the urgency at once through its offset.
    /// </summary>
    public static float SerenityUrgencyFromTarget(in FaithPowerSettings settings, float mood01, float blessingMoodOffsetPoints)
        => SerenityUrgency(in settings, mood01 + (Math.Max(0.0f, blessingMoodOffsetPoints) / MoodPointsPerUnit));

    /// <summary>
    /// The ritual of one prayer session: each blessing kind is granted at most once in a session. The worker clears it
    /// when a prayer session starts. Together with the urgency from the mood target this is the cool-down.
    /// </summary>
    public static FaithBlessingKind ChooseRitualBlessing(
        in FaithPowerReservoir reservoir, in FaithPowerSettings settings, ref FaithRitualSession session,
        float mendingUrgency, float serenityUrgency, out float urgency, out float desire)
    {
        bool askMending = ShouldAskForBlessing(in reservoir, in settings, mendingUrgency, out float mendingDesire) && !session.MendingGranted;
        bool askSerenity = ShouldAskForBlessing(in reservoir, in settings, serenityUrgency, out float serenityDesire) && !session.SerenityGranted;
        if (!askMending && !askSerenity)
        {
            urgency = 0.0f;
            desire = 0.0f;
            return FaithBlessingKind.None;
        }
        bool mending = askMending && (!askSerenity || mendingDesire >= serenityDesire);
        urgency = mending ? mendingUrgency : serenityUrgency;
        desire = mending ? mendingDesire : serenityDesire;
        if (mending) session.MendingGranted = true;
        else session.SerenityGranted = true;
        return mending ? FaithBlessingKind.Mending : FaithBlessingKind.Serenity;
    }

    /// <summary>
    /// True when a new job ends the prayer of a believer: an order (architect work), a need (food, bed) or a mental
    /// break. Only idle and recreation wait until the prayer ends.
    /// </summary>
    public static bool JobEndsPrayer(PawnJobKind job) => job is not (PawnJobKind.Idle or PawnJobKind.SeekRecreation);

    /// <summary>
    /// The ritual rule. A praying believer asks for a blessing when desire = urgency x strength of the next blessing
    /// reaches the ask threshold. Strength comes from the power that the blessing would spend, so a full reservoir answers
    /// a small need and a low reservoir answers only a large need. Below the minimum spend nobody asks.
    /// This rule has no cool-down by itself: the ritual uses <see cref="ChooseRitualBlessing"/> (one blessing of a kind
    /// for each prayer session).
    /// </summary>
    public static bool ShouldAskForBlessing(in FaithPowerReservoir reservoir, in FaithPowerSettings settings, float urgency, out float desire)
    {
        double spend = reservoir.Power * Math.Clamp(settings.BlessingSpendFraction, 0.0f, 1.0f);
        if (spend <= 0.0 || spend < settings.BlessingMinimumSpend)
        {
            desire = 0.0f;
            return false;
        }
        desire = Math.Clamp(urgency, 0.0f, 1.0f) * BlessingStrength(in settings, spend);
        return desire > 0.0f && desire >= settings.RitualAskThreshold;
    }

    /// <summary>The devotion of a new believer, from a deterministic unit value (seed hash) in [0, 1].</summary>
    public static float BelieverDevotion(in FaithPowerSettings settings, float unit01)
        => settings.BelieverDevotionMin + ((settings.BelieverDevotionMax - settings.BelieverDevotionMin) * Math.Clamp(unit01, 0.0f, 1.0f));
}
