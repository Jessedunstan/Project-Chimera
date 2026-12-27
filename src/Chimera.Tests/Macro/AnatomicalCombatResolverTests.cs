using System;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Social;
using Chimera.Core.Micro.SocialWeb;
using Chimera.Core.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

public class AnatomicalCombatResolverTests
{
    private static readonly AnatomicalCombatSettings Settings = AnatomicalCombatSettings.FromBank(new ContinuousParameterBank());
    private readonly ITestOutputHelper _output;

    public AnatomicalCombatResolverTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void StrikeZone_IsDeterministic_AndIsAlwaysAnExternalPart()
    {
        var health = PawnHealthSet.CreateFresh();
        for (ulong seed = 0; seed < 2000; seed++)
        {
            PawnBodyPartIndex zone = AnatomicalCombatResolver.SelectStrikeZone(seed, in health);
            Assert.Equal(zone, AnatomicalCombatResolver.SelectStrikeZone(seed, in health));
            Assert.True(AnatomicalCombatResolver.IsExternalPart(zone), $"{zone} is inside another part.");
        }

        // Organs are inside the torso or the head. Limbs are outside.
        Assert.False(AnatomicalCombatResolver.IsExternalPart(PawnBodyPartIndex.Heart));
        Assert.False(AnatomicalCombatResolver.IsExternalPart(PawnBodyPartIndex.Brain));
        Assert.True(AnatomicalCombatResolver.IsExternalPart(PawnBodyPartIndex.Torso));
        Assert.True(AnatomicalCombatResolver.IsExternalPart(PawnBodyPartIndex.LeftArm));
    }

    [Fact]
    public void StrikeZone_ChanceFollowsTheFrontalArea_TorsoIsHitMoreThanAHand()
    {
        var health = PawnHealthSet.CreateFresh();
        var counts = new int[PawnBodyPartRegistry.TotalParts];
        const int strikes = 20000;
        for (ulong seed = 0; seed < strikes; seed++)
        {
            counts[(int)AnatomicalCombatResolver.SelectStrikeZone(seed, in health)]++;
        }

        int torso = counts[(int)PawnBodyPartIndex.Torso];
        int hand = counts[(int)PawnBodyPartIndex.LeftHand];
        _output.WriteLine($"torso {torso}, left arm {counts[(int)PawnBodyPartIndex.LeftArm]}, left hand {hand}, head {counts[(int)PawnBodyPartIndex.Head]}");
        Assert.True(hand > 0, "A hand must be a possible target.");

        // Torso 0.50 x 0.70 m, hand 0.15 x 0.15 m: the area ratio is 15.6.
        float ratio = torso / (float)hand;
        Assert.InRange(ratio, 12.0f, 19.5f);
    }

    [Fact]
    public void DestroyedPart_IsNotHitAgain()
    {
        var health = PawnHealthSet.CreateFresh();
        health.AmputatePart(PawnBodyPartIndex.LeftArm);
        for (ulong seed = 0; seed < 5000; seed++)
        {
            PawnBodyPartIndex zone = AnatomicalCombatResolver.SelectStrikeZone(seed, in health);
            Assert.NotEqual(PawnBodyPartIndex.LeftArm, zone);
            Assert.NotEqual(PawnBodyPartIndex.LeftHand, zone);
        }
    }

    [Fact]
    public void SharpHeavyStrike_GoesDeeperAndDoesMoreDamage_ThanALightBluntStrike()
    {
        var light = new StrikerGeometry(massKg: 0.2f, velocityMs: 2.0f, contactAreaMm2: 900.0f, sharpnessRatio: 0.02f);
        var heavy = new StrikerGeometry(massKg: 6.0f, velocityMs: 12.0f, contactAreaMm2: 20.0f, sharpnessRatio: 1.2f);

        float lightDamage = 0f, heavyDamage = 0f, lightBlood = 0f, heavyBlood = 0f;
        int lightDepth = 0, heavyDepth = 0;
        for (ulong seed = 0; seed < 200; seed++)
        {
            var healthA = PawnHealthSet.CreateFresh();
            var a = AnatomicalCombatResolver.ResolveStrike(in light, seed, in Settings, new HumanoidCombatAnatomy(), ref healthA);
            var healthB = PawnHealthSet.CreateFresh();
            var b = AnatomicalCombatResolver.ResolveStrike(in heavy, seed, in Settings, new HumanoidCombatAnatomy(), ref healthB);

            Assert.Equal(a.Part, b.Part); // same seed, same body part
            lightDamage += a.DamageApplied; heavyDamage += b.DamageApplied;
            lightBlood += a.BleedRateAddedMlPerTick; heavyBlood += b.BleedRateAddedMlPerTick;
            lightDepth += a.DeepestLayer; heavyDepth += b.DeepestLayer;
        }

        _output.WriteLine($"light: damage {lightDamage:F1}, bleed {lightBlood:F3} ml/tick, depth {lightDepth} | heavy: damage {heavyDamage:F1}, bleed {heavyBlood:F3} ml/tick, depth {heavyDepth}");
        Assert.True(heavyDepth > lightDepth);
        Assert.True(heavyDamage > lightDamage);
        Assert.True(heavyBlood > lightBlood);
    }

    [Fact]
    public void Strike_WritesTheWoundIntoTheHealthSet_AndASeveredLimbIsGone()
    {
        var cleaver = new StrikerGeometry(massKg: 40.0f, velocityMs: 20.0f, contactAreaMm2: 30.0f, sharpnessRatio: 3.0f);
        bool sawSevered = false;
        for (ulong seed = 0; seed < 400; seed++)
        {
            var health = PawnHealthSet.CreateFresh();
            var anatomy = new HumanoidCombatAnatomy();
            var report = AnatomicalCombatResolver.ResolveStrike(in cleaver, seed, in Settings, anatomy, ref health);

            Assert.True(report.DeepestLayer >= 0, "This strike must cut the skin.");
            Assert.True(health.GetPartEfficiency(report.Part) < 1.0f, $"{report.Part} must be wounded.");
            Assert.Equal(0.0f, health.BloodLoss); // the strike opens the wound; the blood goes out with time
            Assert.True(anatomy.ActiveBleedMlPerTick > 0.0f);
            AnatomicalCombatResolver.StepBleeding(anatomy, in Settings, ref health);
            Assert.True(health.BloodLoss > 0.0f);
            Assert.Equal(health.IsDead, report.VictimDied);

            if (report.Severed)
            {
                sawSevered = true;
                Assert.True(report.PartDestroyed);
                Assert.Equal(0.0f, health.GetPartEfficiency(report.Part));
                if (report.Part == PawnBodyPartIndex.LeftArm)
                {
                    Assert.Equal(0.0f, health.GetPartEfficiency(PawnBodyPartIndex.LeftHand)); // the hand goes with the arm
                }
            }
        }
        Assert.True(sawSevered, "A 40 kg blade at 20 m/s must sever a body part in 400 strikes.");
    }

    [Fact]
    public void Wounds_Accumulate_RepeatedStrikesKillTheVictim()
    {
        DfBeastDescriptor beast = DfBeastGenerator.GenerateBeast(seed: 0xB3A57001u, threatMultiplier: 1.35f);
        StrikerGeometry striker = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast, in Settings);
        Assert.Equal(beast.MassKg * Settings.NaturalWeaponMassFraction, striker.MassKg, 3);
        Assert.Equal(beast.StrikerContactAreaMm2, striker.ContactAreaMm2, 3);

        var health = PawnHealthSet.CreateFresh();
        var anatomy = new HumanoidCombatAnatomy();
        int strikes = 0;
        const int ticksBetweenStrikes = 132; // the 2.2 s attack cooldown of DfBeastSimulationEngine
        while (!health.IsDead && !health.IsDowned && strikes < 500)
        {
            AnatomicalCombatResolver.ResolveStrike(in striker, (ulong)strikes, in Settings, anatomy, ref health);
            strikes++;
            for (int t = 0; t < ticksBetweenStrikes && !health.IsDead; t++)
            {
                AnatomicalCombatResolver.StepBleeding(anatomy, in Settings, ref health);
                health.CalculateCapacities(out _, out _, out _, out _, out _, out _, out _, out _); // blood loss can kill
            }
        }

        _output.WriteLine($"Beast {beast.BeastId} ({beast.MassKg:F0} kg, sharpness {beast.NaturalSharpnessRatio:F2}, {beast.StrikerContactAreaMm2:F0} mm2): victim down after {strikes} strikes. Health {health.GetOverallHealthFraction():P0}.");
        Assert.True(health.IsDead || health.IsDowned, "A Forgotten Beast must bring a humanoid down.");
        Assert.True(strikes > 1, "One strike must not always end the fight.");
    }

    /// <summary>
    /// Physical basis of the tissue model. The tissue wall of a body part (skin, fat, muscle, bone) scales with the
    /// size of the part (geometric similarity): each layer is a slider fraction of the part radius, from the box size
    /// in PawnBodyPartRegistry. The defaults give an arm or a leg of radius 100 mm the classic limb wall of
    /// 2 / 4 / 12 / 15 mm. The torso (radius 125 mm) and the head (200 mm) get thicker walls; a hand (75 mm) a thinner one.
    /// A strike damages a part by the depth of its cut as a fraction of the part radius: a cut through the full wall
    /// takes about one third of the part health, not all of it. Thus one strike on the torso is a deep wound, not a
    /// death. The energy of a Forgotten Beast claw (tens of kJ) is still far above the cut energy of any tissue wall,
    /// so each strike cuts deep, a limb hit severs the limb, and a hit on the neck or the head is fatal.
    /// </summary>
    [Fact]
    public void TissueWall_ScalesWithThePartSize_TorsoSkullAndThighAreThickerThanAHand()
    {
        var anatomy = new HumanoidCombatAnatomy();
        float hand = anatomy.GetPart(PawnBodyPartIndex.LeftHand).TotalThicknessMm;
        float torso = anatomy.GetPart(PawnBodyPartIndex.Torso).TotalThicknessMm;
        float skull = anatomy.GetPart(PawnBodyPartIndex.Skull).TotalThicknessMm;
        float thigh = anatomy.GetPart(PawnBodyPartIndex.LeftLeg).TotalThicknessMm;
        _output.WriteLine($"tissue wall: hand {hand:F1} mm, thigh {thigh:F1} mm, torso {torso:F1} mm, skull {skull:F1} mm");
        Assert.True(torso > hand && skull > hand && thigh > hand);

        // The wall of each part is the slider fractions times its radius (no table of fixed numbers).
        float fractions = Settings.SkinThicknessFraction + Settings.FatThicknessFraction + Settings.MuscleThicknessFraction + Settings.BoneThicknessFraction;
        Assert.Equal(HumanoidCombatAnatomy.PartRadiusMm(PawnBodyPartIndex.Torso) * fractions, torso, 2);
        Assert.Equal(HumanoidCombatAnatomy.PartRadiusMm(PawnBodyPartIndex.LeftHand) * fractions, hand, 2);
    }

    private readonly record struct BeastFightStats(double Mean, int P10, int Median, int P90, int Max, int[] Histogram,
        int TotalStrikes, int SeveringStrikes, int LimbStrikes, int LimbSevers, int FirstStrikesOnALimb, int FirstStrikeLimbSevers, int FirstStrikeDeaths, int OrganHits)
    {
        public double LimbSeverShare => LimbStrikes == 0 ? 0.0 : LimbSevers / (double)LimbStrikes;
    }

    private const int BeastFights = 400;
    private const int BeastFightMaxStrikes = 200;

    private static bool IsLimb(PawnBodyPartIndex part) => part is PawnBodyPartIndex.LeftArm or PawnBodyPartIndex.RightArm
        or PawnBodyPartIndex.LeftLeg or PawnBodyPartIndex.RightLeg or PawnBodyPartIndex.LeftHand or PawnBodyPartIndex.RightHand
        or PawnBodyPartIndex.LeftFoot or PawnBodyPartIndex.RightFoot;

    /// <summary>400 fights of the default Forgotten Beast against a fresh, free (not pinned) Hero.</summary>
    private static BeastFightStats RunDefaultBeastFights(in AnatomicalCombatSettings settings)
    {
        // The default Forgotten Beast of the game (slot 0: seed 0xB3A57001, threat 1.1) and its natural weapon.
        DfBeastDescriptor beast = DfBeastGenerator.GenerateBeast(seed: 0xB3A57001u, threatMultiplier: 1.1f);
        StrikerGeometry striker = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast, in settings);
        const int ticksBetweenStrikes = 132; // the 2.2 s attack cooldown of DfBeastSimulationEngine
        var strikesToKill = new int[BeastFights];
        var histogram = new int[BeastFightMaxStrikes + 1];
        int totalStrikes = 0, severingStrikes = 0, limbStrikes = 0, limbSevers = 0, firstStrikesOnALimb = 0, firstStrikeLimbSevers = 0, organHits = 0;

        for (int fight = 0; fight < BeastFights; fight++)
        {
            var health = PawnHealthSet.CreateFresh();
            var anatomy = new HumanoidCombatAnatomy(in settings);
            int strikes = 0;
            while (!health.IsDead && strikes < BeastFightMaxStrikes)
            {
                var report = AnatomicalCombatResolver.ResolveStrike(in striker, ((ulong)fight << 20) + (ulong)strikes, in settings, anatomy, ref health);
                totalStrikes++;
                if (report.Severed) severingStrikes++;
                if (report.OrganHit != PawnBodyPartIndex.Count) organHits++;
                if (IsLimb(report.Part))
                {
                    limbStrikes++;
                    if (report.Severed) limbSevers++;
                    if (strikes == 0)
                    {
                        firstStrikesOnALimb++;
                        if (report.Severed) firstStrikeLimbSevers++;
                    }
                }
                strikes++;
                for (int t = 0; t < ticksBetweenStrikes && !health.IsDead; t++)
                {
                    AnatomicalCombatResolver.StepBleeding(anatomy, in settings, ref health);
                    AnatomicalCombatResolver.StepHealing(anatomy, in settings, ref health);
                    health.CalculateCapacities(out _, out _, out _, out _, out _, out _, out _, out _); // blood loss can kill
                }
            }
            strikesToKill[fight] = strikes;
            histogram[strikes]++;
        }

        Array.Sort(strikesToKill);
        double mean = 0; foreach (int n in strikesToKill) mean += n; mean /= BeastFights;
        return new BeastFightStats(mean, strikesToKill[BeastFights / 10], strikesToKill[BeastFights / 2], strikesToKill[BeastFights * 9 / 10],
            strikesToKill[BeastFights - 1], histogram, totalStrikes, severingStrikes, limbStrikes, limbSevers, firstStrikesOnALimb, firstStrikeLimbSevers, histogram[1], organHits);
    }

    private static AnatomicalCombatSettings SettingsWithCoupling(float coupling)
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.CombatJointMassCoupling, coupling);
        return AnatomicalCombatSettings.FromBank(bank);
    }

    private void Print(string label, in BeastFightStats r)
    {
        _output.WriteLine($"{label}: mean {r.Mean:F1}, p10 {r.P10}, median {r.Median}, p90 {r.P90}, max {r.Max}; limb strikes that sever {r.LimbSevers} of {r.LimbStrikes} ({r.LimbSeverShare:P1}); all severing strikes {r.SeveringStrikes} of {r.TotalStrikes}; first strikes on a limb {r.FirstStrikesOnALimb}, severed {r.FirstStrikeLimbSevers}; first-strike deaths {r.FirstStrikeDeaths} of {BeastFights}; organ hits {r.OrganHits}");
    }

    /// <summary>
    /// Measurement of slider CombatJointMassCoupling (the share of the mass behind a joint that a strike also moves).
    /// A standing victim is not a free body: planted feet and braced muscles couple more mass than a limp joint.
    /// </summary>
    [Fact]
    public void JointMassCoupling_Sweep_MoreCoupledMass_SeversMoreAndKillsSooner()
    {
        double lastSeverShare = -1.0, lastMean = double.MaxValue;
        foreach (float coupling in new[] { 0.5f, 0.6f, 0.7f, 0.8f, 0.85f, 0.9f, 1.0f })
        {
            var settings = SettingsWithCoupling(coupling);
            BeastFightStats r = RunDefaultBeastFights(in settings);
            Print($"coupling {coupling:F2} (arm {AnatomicalCombatResolver.EffectivePartMassKg(PawnBodyPartIndex.LeftArm, in settings, PawnHealthSet.CreateFresh()):F1} kg)", in r);
            Assert.True(r.LimbSeverShare >= lastSeverShare, "More coupled mass must not sever less.");
            Assert.True(r.Mean <= lastMean + 0.5, "More coupled mass must not make the fight much longer.");
            lastSeverShare = r.LimbSeverShare;
            lastMean = r.Mean;
        }
    }

    /// <summary>
    /// Measurement of slider CombatExertionCardiacFactor: in a fight the heart beats faster, so the heart output that
    /// limits the blood loss rises from the resting 6 L/min to about 15 to 20 L/min (factor 2.5 to 3.3).
    /// </summary>
    [Fact]
    public void ExertionFactor_Sweep_AFasterHeartBleedsOutSooner()
    {
        double lastMean = double.MaxValue;
        foreach (float factor in new[] { 1.0f, 2.0f, 3.0f, 4.0f })
        {
            var bank = new ContinuousParameterBank();
            bank.SetSliderValue(SliderId.CombatExertionCardiacFactor, factor);
            var settings = AnatomicalCombatSettings.FromBank(bank);
            BeastFightStats r = RunDefaultBeastFights(in settings);
            Print($"exertion factor {factor:F1} ({settings.CardiacOutputMlPerSecond * factor:F0} ml/s in the fight)", in r);
            Assert.True(r.Mean < lastMean, "A faster heart must end the fight sooner.");
            lastMean = r.Mean;
        }
    }

    [Fact]
    public void Organs_AStrikeThroughTheWallHitsTheOrganOnItsPath_WithItsPhysiology()
    {
        // The path: every organ found is inside the struck part, and some paths miss all organs.
        var fresh = PawnHealthSet.CreateFresh();
        int torsoMisses = 0;
        for (ulong seed = 0; seed < 400; seed++)
        {
            var organ = AnatomicalCombatResolver.OrganOnStrikePath(PawnBodyPartIndex.Torso, seed, in fresh);
            if (organ == PawnBodyPartIndex.Count) { torsoMisses++; continue; }
            Assert.True(organ is PawnBodyPartIndex.Heart or PawnBodyPartIndex.LeftLung or PawnBodyPartIndex.RightLung or PawnBodyPartIndex.Stomach, $"{organ} is not a torso organ");
        }
        for (ulong seed = 0; seed < 400; seed++)
        {
            var organ = AnatomicalCombatResolver.OrganOnStrikePath(PawnBodyPartIndex.Head, seed, in fresh);
            Assert.True(organ is PawnBodyPartIndex.Brain or PawnBodyPartIndex.Count, $"{organ} is not in the head");
        }
        Assert.InRange(torsoMisses, 1, 399);

        // The beast claw on a free and on a pinned Hero goes through the wall: collect the organ hits and their effects.
        // (A pinned head is cut off: the brain is hit through the skull of a free head.)
        DfBeastDescriptor beast = DfBeastGenerator.GenerateBeast(seed: 0xB3A57001u, threatMultiplier: 1.1f);
        StrikerGeometry claw = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast, in Settings);
        bool heart = false, lung = false, brain = false, gut = false;
        for (ulong seed = 0; seed < 4000 && !(heart && lung && brain && gut); seed++)
        {
            var health = PawnHealthSet.CreateFresh();
            var anatomy = new HumanoidCombatAnatomy();
            var report = AnatomicalCombatResolver.ResolveStrike(in claw, seed, in Settings, anatomy, ref health, victimPinned: seed % 2 == 0);
            if (report.OrganHit == PawnBodyPartIndex.Count) continue;
            Assert.True(report.OrganDamageApplied > 0.0f);
            Assert.True(health.GetPartEfficiency(report.OrganHit) < 1.0f);
            health.CalculateCapacities(out float consciousness, out _, out _, out _, out _, out _, out float breathing, out _);
            switch (report.OrganHit)
            {
                case PawnBodyPartIndex.Heart:
                    heart = true; // a cut heart bleeds, at most at the full heart output (a deeper cut bleeds more)
                    float heartBleed = anatomy.GetPart(PawnBodyPartIndex.Heart).CurrentBleedRateMlPerTick * 60.0f;
                    Assert.InRange(heartBleed, 0.001f, AnatomicalCombatResolver.HeartOutputMlPerSecond(anatomy, in Settings) + 0.01f);
                    break;
                case PawnBodyPartIndex.LeftLung or PawnBodyPartIndex.RightLung:
                    lung = true; // less oxygen: lower breathing and lower consciousness
                    Assert.True(health.IsDead || (breathing < 1.0f && consciousness < 1.0f));
                    break;
                case PawnBodyPartIndex.Brain:
                    brain = true; // unconscious or dead, by the energy of the strike
                    Assert.True(health.IsDead || consciousness < 1.0f);
                    break;
                case PawnBodyPartIndex.Stomach:
                    gut = true; // a gut wound bleeds and hurts
                    Assert.True(anatomy.GetPart(PawnBodyPartIndex.Stomach).CurrentBleedRateMlPerTick > 0.0f && health.Pain > 0.0f);
                    break;
            }
        }
        _output.WriteLine($"organ hits found: heart {heart}, lung {lung}, brain {brain}, gut {gut}");
        Assert.True(heart && lung && gut, "Torso strikes through the wall must reach the heart, a lung and the gut.");
        Assert.True(brain, "A head strike through the skull must reach the brain.");
    }

    [Fact]
    public void PartMasses_SumToTheBodyMass_AndMatchHumanSegmentData()
    {
        var settings = Settings;
        float body = settings.HumanoidBodyMassKg;
        float sum = 0.0f;
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            ref readonly BodyPartInfo part = ref PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i);
            bool countsInBody = part.ParentIndex < 0;
            if (!countsInBody)
            {
                ref readonly BodyPartInfo parent = ref PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)part.ParentIndex);
                var offset = System.Numerics.Vector3.Abs(part.LocalBoxCenter - parent.LocalBoxCenter);
                var limit = parent.LocalBoxSize * 0.5f;
                countsInBody = offset.X > limit.X || offset.Y > limit.Y || offset.Z > limit.Z; // an inner part is inside its parent box
            }
            if (!countsInBody) continue;
            float mass = AnatomicalCombatResolver.PartMassKg((PawnBodyPartIndex)i, in settings);
            sum += mass;
            text.Append($"{(PawnBodyPartIndex)i} {mass:F2} kg, ");
        }
        _output.WriteLine($"part masses: {text}sum {sum:F2} kg of {body:F0} kg");
        Assert.Equal(body, sum, 1);

        float Mass(PawnBodyPartIndex p) => AnatomicalCombatResolver.PartMassKg(p, in settings);
        float head = Mass(PawnBodyPartIndex.Head);
        float arm = Mass(PawnBodyPartIndex.LeftArm) + Mass(PawnBodyPartIndex.LeftHand);
        float leg = Mass(PawnBodyPartIndex.LeftLeg); // the leg box holds the foot
        float torso = Mass(PawnBodyPartIndex.Torso);
        _output.WriteLine($"head {head / body:P1} ({head:F1} kg), torso {torso / body:P1}, arm {arm / body:P1}, leg {leg / body:P1}");
        Assert.InRange(head / body, 0.07f, 0.08f);   // head about 5 kg (Dempster head and neck 8.1%)
        Assert.InRange(torso / body, 0.43f, 0.50f);
        Assert.InRange(arm / body, 0.045f, 0.055f);
        Assert.InRange(leg / body, 0.16f, 0.17f);

        // A box is not solid: the tissue (about 1,050 kg/m3, Winter Table 4.1 segment densities) fills only a share of it.
        foreach (var p in new[] { PawnBodyPartIndex.Torso, PawnBodyPartIndex.Head, PawnBodyPartIndex.LeftArm, PawnBodyPartIndex.LeftHand, PawnBodyPartIndex.LeftLeg })
        {
            float fill = AnatomicalCombatResolver.PartFillFactor(p, in settings, tissueDensityKgM3: 1050.0f);
            _output.WriteLine($"fill factor {p}: {fill:F2}");
            Assert.InRange(fill, 0.05f, 1.0f);
        }
    }

    /// <summary>
    /// Measures the number of strikes of the default Forgotten Beast that kill a fresh, free Hero, over 400 strike seeds.
    /// Physical basis: (1) the damage of a strike is its cut depth over the part radius, so a thick part (torso,
    /// head) takes several deep wounds; (2) all wounds together cannot bleed faster than the heart pumps (slider
    /// CombatCardiacOutput, about 6 L/min); (3) the struck part is not fixed: the energy that can deform tissue in a
    /// two-body impact is 1/2 mu v^2, with the reduced mass mu of the claw and the effective part mass (part mass plus
    /// the slider CombatJointMassCoupling share of the mass behind each joint). A standing victim braces: planted feet
    /// and tense muscles couple most of the body (default 0.85). (4) No two strikes are the same: the claw speed
    /// varies (slider CombatStrikeSpeedSpread) and the claw meets the surface at an angle (slider
    /// CombatMaxGlancingAngle), so only E cos^2(angle) deforms tissue. (5) In a fight the heart beats faster: the heart
    /// output that limits the blood loss is the resting output times CombatExertionCardiacFactor.
    /// </summary>
    [Fact]
    public void ForgottenBeast_FightDuration_OverManySeeds_IsLongerThanBefore_ButTheBeastStillKills()
    {
        BeastFightStats r = RunDefaultBeastFights(in Settings);
        var text = new System.Text.StringBuilder();
        for (int n = 1; n <= r.Max; n++) if (r.Histogram[n] > 0) text.Append($"{n}:{r.Histogram[n]} ");
        Print($"default (coupling {Settings.JointMassCoupling:F2})", in r);
        _output.WriteLine($"Histogram (strikes:fights): {text}");

        // Measured tables (400 fights each, free Hero, default beast; speed spread 0.3, glancing angle up to 60 deg;
        // part masses from human segment data; organs in the torso and the head; effective mass from the attached
        // outside parts only, each counted once; heart bleed from the cut depth; no bleed from lost child parts).
        // JointMassCoupling_Sweep (exertion factor 3, 300 ml/s in the fight):
        //   coupling 0.50 (arm 28.5 kg): mean 7.8, p90 8, limb strikes that sever 0.1%,  first-strike deaths 0, organ hits 112
        //   coupling 0.60 (arm 35.5 kg): mean 7.7, p90 8, limb strikes that sever 1.0%,  first-strike deaths 0, organ hits 117
        //   coupling 0.70 (arm 43.2 kg): mean 7.7, p90 8, limb strikes that sever 4.0%,  first-strike deaths 0, organ hits 123
        //   coupling 0.80 (arm 51.5 kg): mean 7.6, p90 8, limb strikes that sever 11.6%, first-strike deaths 1, organ hits 141
        //   coupling 0.85 (arm 55.9 kg): mean 7.5, p90 8, limb strikes that sever 15.9%, first-strike deaths 1, organ hits 144  <- default
        //   coupling 0.90 (arm 60.4 kg): mean 7.4, p90 8, limb strikes that sever 18.4%, first-strike deaths 2, organ hits 152
        //   coupling 1.00 (arm 70.0 kg): mean 7.3, p90 8, limb strikes that sever 25.9%, first-strike deaths 2, organ hits 167
        // ExertionFactor_Sweep (coupling 0.85): factor 1: mean 13.3, p90 19; 2: mean 9.3, p90 10; 3: mean 7.5, p90 8;
        //   4: mean 6.3, p90 7. Default 3 (300 ml/s, 18 L/min: the heart output of a person in a hard effort).
        // Before the attached-mass fix (the chain counted twice, lost parts still counted) the default gave 15.6%, and
        // coupling 1.0 gave an arm 73 kg of effective mass (more than the 70 kg body) and 37.1% severing strikes.
        // Organ hits do not shorten the fight much, because the heart output cap already limits the total blood loss.
        // History: before the tissue model, mean 2.1 and 159 first-strike deaths; with the full beast energy, mean 5.0
        // and each limb hit severed.
        Assert.True(r.Max < BeastFightMaxStrikes, "The beast must kill the Hero in each fight.");
        Assert.InRange(r.Mean, 6.0, 10.0);
        Assert.InRange(r.P90, 6, 12);   // a beast stays deadly: under half a minute of fight in nine of ten fights
        Assert.True(r.FirstStrikeDeaths <= BeastFights / 20, $"{r.FirstStrikeDeaths} of {BeastFights} fights end at the first strike.");
        Assert.True(r.FirstStrikesOnALimb > 0 && r.FirstStrikeLimbSevers < r.FirstStrikesOnALimb, "A first strike on a free limb must not always sever it.");
    }

    // Design target (not physics): with the default CombatJointMassCoupling, a Forgotten Beast claw severs between one
    // limb strike in ten and one in four. The physics (masses, tissue, reduced mass) gives the share for each coupling;
    // the slider default is the tuning choice inside this band (see the comment at the slider in SliderDefinition.cs).
    // If a physics fix moves the default outside the band, re-run JointMassCoupling_Sweep and re-tune the default.
    private const double SeverShareTargetMin = 0.10;
    private const double SeverShareTargetMax = 0.25;

    [Fact]
    public void TuningTarget_DefaultJointMassCoupling_SeversOneLimbStrikeInTenToOneInFour()
    {
        Assert.Equal(0.85f, Settings.JointMassCoupling); // the default that the band below was tuned for
        BeastFightStats r = RunDefaultBeastFights(in Settings);
        Print("tuning target (coupling 0.85)", in r);
        Assert.InRange(r.LimbSeverShare, SeverShareTargetMin, SeverShareTargetMax);
    }

    [Fact]
    public void EffectiveMass_IsNeverMoreThanTheAttachedBodyMass_AndFallsWhenPartsAreLost()
    {
        // Law X: the mass that a strike meets is the mass that is on the body. With full coupling (1.0) a strike on any
        // part meets exactly the attached body mass, never more; a lower coupling meets less.
        var full = SettingsWithCoupling(1.0f);
        var fresh = PawnHealthSet.CreateFresh();
        float body = full.HumanoidBodyMassKg;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            var part = (PawnBodyPartIndex)i;
            if (!AnatomicalCombatResolver.IsExternalPart(part)) continue;
            Assert.InRange(AnatomicalCombatResolver.EffectivePartMassKg(part, in full, in fresh), 0.0f, body + 0.001f);
            Assert.True(AnatomicalCombatResolver.EffectivePartMassKg(part, in Settings, in fresh) <= body);
        }
        Assert.Equal(body, AnatomicalCombatResolver.EffectivePartMassKg(PawnBodyPartIndex.LeftArm, in full, in fresh), 2);

        // Without both legs, every strike meets less mass: the legs are not on the body any more.
        var noLegs = PawnHealthSet.CreateFresh();
        noLegs.AmputatePart(PawnBodyPartIndex.LeftLeg);
        noLegs.AmputatePart(PawnBodyPartIndex.RightLeg);
        // The leg box holds the foot (Dempster thigh + leg + foot = 16.1% of the body for each leg).
        float legs = AnatomicalCombatResolver.PartMassKg(PawnBodyPartIndex.LeftLeg, in full) + AnatomicalCombatResolver.PartMassKg(PawnBodyPartIndex.RightLeg, in full);
        Assert.Equal(body - legs, AnatomicalCombatResolver.EffectivePartMassKg(PawnBodyPartIndex.Torso, in full, in noLegs), 2);
        Assert.True(AnatomicalCombatResolver.EffectivePartMassKg(PawnBodyPartIndex.Torso, in Settings, in noLegs) < AnatomicalCombatResolver.EffectivePartMassKg(PawnBodyPartIndex.Torso, in Settings, in fresh));
        Assert.True(AnatomicalCombatResolver.EffectivePartMassKg(PawnBodyPartIndex.LeftArm, in Settings, in noLegs) < AnatomicalCombatResolver.EffectivePartMassKg(PawnBodyPartIndex.LeftArm, in Settings, in fresh));
    }

    [Fact]
    public void PinnedProbe_ASolidWallPinsTheVictim_WaterAndAirDoNot_TheGapIsASlider()
    {
        // The victim stands at x = 10.5 with its feet at y = 5; the beast strikes from the west (-x), so "behind" is +x.
        var feet = new System.Numerics.Vector3(10.5f, 5.0f, 10.5f);
        var beast = new System.Numerics.Vector3(8.0f, 5.0f, 10.5f);
        ref readonly BodyPartInfo torso = ref PawnBodyPartRegistry.GetPart(PawnBodyPartIndex.Torso);
        float reach = (torso.LocalBoxSize.Z * 0.5f) + Settings.PinnedWallGapM;
        int wallX = (int)MathF.Floor(feet.X + reach);
        int chestY = (int)MathF.Floor(feet.Y + torso.LocalBoxCenter.Y);

        var world = new Chimera.Core.Voxels.VoxelWorld();
        Assert.False(AnatomicalCombatResolver.IsPinnedAgainstVoxels(world, feet, beast, in Settings)); // open air

        world.SetVoxel(wallX, chestY, 10, Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidWater));
        Assert.False(AnatomicalCombatResolver.IsPinnedAgainstVoxels(world, feet, beast, in Settings)); // water at chest height

        world.SetVoxel(wallX, chestY, 10, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockGranite));
        Assert.True(AnatomicalCombatResolver.IsPinnedAgainstVoxels(world, feet, beast, in Settings)); // a rock wall

        // A smaller gap slider: the same wall is now too far behind the body to pin it.
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.CombatPinnedWallGap, 0.0f);
        var tight = AnatomicalCombatSettings.FromBank(bank);
        Assert.Equal(0.0f, tight.PinnedWallGapM);
        Assert.Equal(wallX > (int)MathF.Floor(feet.X + (torso.LocalBoxSize.Z * 0.5f)), !AnatomicalCombatResolver.IsPinnedAgainstVoxels(world, feet, beast, in tight));
    }

    [Fact]
    public void ReducedMass_TorsoMeetsMoreMassThanAHand_AndAPinnedVictimTakesTheFullStrike()
    {
        var fresh = PawnHealthSet.CreateFresh();
        float hand = AnatomicalCombatResolver.EffectivePartMassKg(PawnBodyPartIndex.LeftHand, in Settings, in fresh);
        float arm = AnatomicalCombatResolver.EffectivePartMassKg(PawnBodyPartIndex.LeftArm, in Settings, in fresh);
        float torso = AnatomicalCombatResolver.EffectivePartMassKg(PawnBodyPartIndex.Torso, in Settings, in fresh);
        _output.WriteLine($"effective mass: hand {hand:F1} kg, arm {arm:F1} kg, torso {torso:F1} kg (body {Settings.HumanoidBodyMassKg:F0} kg)");
        Assert.True(hand < arm && arm < torso && torso <= Settings.HumanoidBodyMassKg);

        DfBeastDescriptor beast = DfBeastGenerator.GenerateBeast(seed: 0xB3A57001u, threatMultiplier: 1.1f);
        StrikerGeometry claw = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast, in Settings);
        StrikerGeometry onTorso = AnatomicalCombatResolver.EffectiveStrikerOnPart(in claw, PawnBodyPartIndex.Torso, in Settings, in fresh, victimPinned: false);
        Assert.Equal(claw.MassKg * torso / (claw.MassKg + torso), onTorso.MassKg, 2);
        Assert.Equal(claw.MassKg, AnatomicalCombatResolver.EffectiveStrikerOnPart(in claw, PawnBodyPartIndex.Torso, in Settings, in fresh, victimPinned: true).MassKg);

        // A victim pinned against a wall gets the full energy: then the claw severs limbs.
        int pinnedSevers = 0;
        for (ulong seed = 0; seed < 200; seed++)
        {
            var health = PawnHealthSet.CreateFresh();
            if (AnatomicalCombatResolver.ResolveStrike(in claw, seed, in Settings, new HumanoidCombatAnatomy(), ref health, victimPinned: true).Severed) pinnedSevers++;
        }
        Assert.True(pinnedSevers > 0, "A pinned victim must lose limbs.");
    }

    [Fact]
    public void ThrallStrike_IsAnAnatomicalStrike_WeakerThanABeast()
    {
        var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 1, parentPartId: 0);
        var thrall = Chimera.Core.Macro.History.DfNecromancyCoreEngine.ReanimateLimb(800u, 666u, in limb, System.Numerics.Vector3.Zero);
        StrikerGeometry striker = AnatomicalCombatResolver.CreateThrallStriker(in thrall, in Settings);
        Assert.Equal(thrall.MassKg, striker.MassKg, 3);
        Assert.Equal(thrall.NaturalContactAreaMm2, striker.ContactAreaMm2, 3);

        DfBeastDescriptor beast = DfBeastGenerator.GenerateBeast(seed: 0xB3A57001u, threatMultiplier: 1.1f);
        StrikerGeometry beastStriker = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast, in Settings);
        float thrallDamage = 0f;
        int thrallSevered = 0, beastSevered = 0;
        for (ulong seed = 0; seed < 300; seed++)
        {
            var a = PawnHealthSet.CreateFresh();
            var thrallReport = AnatomicalCombatResolver.ResolveStrike(in striker, seed, in Settings, new HumanoidCombatAnatomy(), ref a);
            thrallDamage += thrallReport.DamageApplied;
            if (thrallReport.Severed) thrallSevered++;
            var b = PawnHealthSet.CreateFresh();
            if (AnatomicalCombatResolver.ResolveStrike(in beastStriker, seed, in Settings, new HumanoidCombatAnatomy(), ref b, victimPinned: true).Severed) beastSevered++;
        }
        _output.WriteLine($"thrall {thrall.Kind} {thrall.MassKg:F1} kg ({0.5f * striker.MassKg * striker.VelocityMs * striker.VelocityMs:F0} J): damage {thrallDamage:F0}, severed {thrallSevered} | beast: severed {beastSevered} (300 strikes)");
        Assert.True(thrallDamage > 0.0f, "A thrall strike must wound.");
        // A thrall of 2.5 kg has about 100 J: it cuts the tissue wall, but it cannot cut through a bone (about 1.4 kJ).
        Assert.Equal(0, thrallSevered);
        Assert.True(beastSevered > 0, "A Forgotten Beast severs the limbs of a pinned victim.");
    }

    [Fact]
    public void OnlyAppendagesCanBeSevered_TheTrunkAndTheOrgansStayOnTheBody()
    {
        foreach (var part in new[] { PawnBodyPartIndex.LeftArm, PawnBodyPartIndex.RightArm, PawnBodyPartIndex.LeftHand, PawnBodyPartIndex.LeftLeg,
                                     PawnBodyPartIndex.RightFoot, PawnBodyPartIndex.Neck, PawnBodyPartIndex.Head, PawnBodyPartIndex.LeftEar, PawnBodyPartIndex.Nose })
        {
            Assert.True(AnatomicalCombatResolver.IsSeverablePart(part), $"{part} is an appendage.");
        }
        foreach (var part in new[] { PawnBodyPartIndex.Torso, PawnBodyPartIndex.Ribcage, PawnBodyPartIndex.Spine, PawnBodyPartIndex.Pelvis,
                                     PawnBodyPartIndex.LeftClavicle, PawnBodyPartIndex.Heart, PawnBodyPartIndex.Brain, PawnBodyPartIndex.Skull })
        {
            Assert.False(AnatomicalCombatResolver.IsSeverablePart(part), $"{part} is trunk or organ.");
        }

        // A blade that severs each limb it hits does not sever the trunk: it breaks the bone.
        var cleaver = new StrikerGeometry(massKg: 40.0f, velocityMs: 20.0f, contactAreaMm2: 30.0f, sharpnessRatio: 3.0f);
        int trunkHits = 0;
        for (ulong seed = 0; seed < 600; seed++)
        {
            var health = PawnHealthSet.CreateFresh();
            var report = AnatomicalCombatResolver.ResolveStrike(in cleaver, seed, in Settings, new HumanoidCombatAnatomy(), ref health);
            Assert.Equal(report.Severed, report.Severed && AnatomicalCombatResolver.IsSeverablePart(report.Part));
            if (report.Part is PawnBodyPartIndex.Torso or PawnBodyPartIndex.Ribcage or PawnBodyPartIndex.Pelvis)
            {
                trunkHits++;
                Assert.False(report.Severed);
                Assert.True(report.BoneFractured);
            }
        }
        Assert.True(trunkHits > 100);
    }

    [Fact]
    public void Bleeding_RunsOverTime_Clots_AndOneSeveredLimbIsCriticalButNotFatal()
    {
        DfBeastDescriptor beast = DfBeastGenerator.GenerateBeast(seed: 0xB3A57001u, threatMultiplier: 1.1f);
        StrikerGeometry striker = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast, in Settings);

        // Find a strike that severs an arm or a leg.
        var health = PawnHealthSet.CreateFresh();
        var anatomy = new HumanoidCombatAnatomy();
        AnatomicalStrikeReport report = default;
        for (ulong seed = 0; seed < 2000; seed++)
        {
            health = PawnHealthSet.CreateFresh();
            anatomy = new HumanoidCombatAnatomy();
            report = AnatomicalCombatResolver.ResolveStrike(in striker, seed, in Settings, anatomy, ref health, victimPinned: true); // a free limb is not severed
            if (report.Severed && report.Part is PawnBodyPartIndex.LeftArm or PawnBodyPartIndex.RightArm or PawnBodyPartIndex.LeftLeg or PawnBodyPartIndex.RightLeg) break;
        }
        Assert.True(report.Severed, "The beast must sever a limb in 2000 strikes.");

        float startRate = anatomy.ActiveBleedMlPerTick;
        // The total loss is the integral of the bleed rate r(t) = r0 exp(-t / clot time). The heart output caps the
        // rate: while the wound rate is above the cap, the victim loses the cap. The strike puts the victim in the fight,
        // so for CombatExertionSeconds the cap is the resting output times the exertion factor; then the resting output.
        float clotTicks = Settings.ClottingSeconds * 60.0f;
        float restCapPerTick = Settings.CardiacOutputMlPerSecond / 60.0f;
        float fightCapPerTick = restCapPerTick * Settings.ExertionCardiacFactor;
        float fightTicks = Settings.ExertionSeconds * 60.0f;
        float CappedIntegral(float from, float to, float cap)
        {
            float crossing = startRate > cap ? clotTicks * MathF.Log(startRate / cap) : 0.0f; // the rate falls below the cap
            float cappedPart = cap * (Math.Clamp(crossing, from, to) - from);
            float freeFrom = MathF.Max(crossing, from);
            float freePart = freeFrom >= to ? 0.0f : startRate * clotTicks * (MathF.Exp(-freeFrom / clotTicks) - (float.IsPositiveInfinity(to) ? 0.0f : MathF.Exp(-to / clotTicks)));
            return cappedPart + freePart;
        }
        float expectedLoss = (CappedIntegral(0.0f, fightTicks, fightCapPerTick) + CappedIntegral(fightTicks, float.PositiveInfinity, restCapPerTick)) / Settings.HumanoidBloodVolumeMl;

        // One second: the wound bleeds, the rate falls, the victim lives.
        for (int t = 0; t < 60; t++) AnatomicalCombatResolver.StepBleeding(anatomy, in Settings, ref health);
        float lossAfterOneSecond = health.BloodLoss;
        Assert.InRange(lossAfterOneSecond, 0.0001f, expectedLoss);
        Assert.True(anatomy.ActiveBleedMlPerTick < startRate, "Clotting must lower the bleed rate.");

        // Fourteen clotting times: the wound is closed and the total loss is the integral of the rate.
        int ticks = (int)(Settings.ClottingSeconds * 60.0f * 14.0f);
        for (int t = 0; t < ticks; t++) AnatomicalCombatResolver.StepBleeding(anatomy, in Settings, ref health);
        health.CalculateCapacities(out float consciousness, out _, out _, out _, out _, out _, out _, out _);
        _output.WriteLine($"{report.Part} severed: {startRate * 60f:F0} ml/s at the start, blood loss {lossAfterOneSecond:P1} after 1 s, {health.BloodLoss:P1} at the end, consciousness {consciousness:P0}.");

        Assert.Equal(0.0f, anatomy.ActiveBleedMlPerTick);
        Assert.InRange(health.BloodLoss, expectedLoss * 0.95f, expectedLoss * 1.05f);
        Assert.InRange(health.BloodLoss, 0.25f, 0.80f); // critical, not fatal (above 0.8 is fatal shock)
        Assert.False(health.IsDead);
    }

    [Fact]
    public void ResolveStrike_DoesNotAllocate()
    {
        var striker = new StrikerGeometry(massKg: 3.0f, velocityMs: 9.0f, contactAreaMm2: 40.0f, sharpnessRatio: 0.8f);
        var anatomy = new HumanoidCombatAnatomy();
        var health = PawnHealthSet.CreateFresh();
        AnatomicalCombatResolver.ResolveStrike(in striker, 1, in Settings, anatomy, ref health); // warm-up

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong seed = 2; seed < 300; seed++)
        {
            AnatomicalCombatResolver.ResolveStrike(in striker, seed, in Settings, anatomy, ref health);
            AnatomicalCombatResolver.StepBleeding(anatomy, in Settings, ref health);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static (HumanoidCombatAnatomy Anatomy, PawnHealthSet Health, AnatomicalStrikeReport Report) WoundWithoutSevering()
    {
        var striker = new StrikerGeometry(massKg: 3.0f, velocityMs: 9.0f, contactAreaMm2: 40.0f, sharpnessRatio: 0.8f);
        for (ulong seed = 0; seed < 500; seed++)
        {
            var anatomy = new HumanoidCombatAnatomy();
            var health = PawnHealthSet.CreateFresh();
            var report = AnatomicalCombatResolver.ResolveStrike(in striker, seed, in Settings, anatomy, ref health);
            if (!report.Severed && !report.PartDestroyed && report.DamageApplied > 0.0f && anatomy.ActiveBleedMlPerTick > 0.0f && !health.IsDead)
                return (anatomy, health, report);
        }
        throw new InvalidOperationException("No strike seed gives a wound without severing.");
    }

    [Fact]
    public void Bandage_StopsTheBleedingAtOnce()
    {
        var (anatomy, health, report) = WoundWithoutSevering();
        Assert.Equal(HumanoidPartCondition.Bleeding, AnatomicalCombatResolver.GetPartCondition(anatomy, in health, report.Part));
        float rate = anatomy.ActiveBleedMlPerTick;

        float stopped = AnatomicalCombatResolver.ApplyBandage(anatomy);
        Assert.Equal(rate, stopped, 5);
        Assert.Equal(0.0f, anatomy.ActiveBleedMlPerTick);

        float loss = health.BloodLoss;
        for (int t = 0; t < 600; t++) AnatomicalCombatResolver.StepBleeding(anatomy, in Settings, ref health);
        Assert.Equal(loss, health.BloodLoss); // no more blood goes out
        Assert.Equal(HumanoidPartCondition.Healing, AnatomicalCombatResolver.GetPartCondition(anatomy, in health, report.Part));
    }

    [Fact]
    public void Bandage_DoesNotCloseAnOrganWound_AndAHeartBleedGrowsWithTheCutDepth()
    {
        // Find claw strikes that reach the heart. Each one must leave the heart wound open after the bandage.
        DfBeastDescriptor beast = DfBeastGenerator.GenerateBeast(seed: 0xB3A57001u, threatMultiplier: 1.1f);
        StrikerGeometry claw = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast, in Settings);
        int heartHits = 0;
        float minHeartBleed = float.MaxValue, maxHeartBleed = 0.0f;
        for (ulong seed = 0; seed < 4000; seed++)
        {
            var health = PawnHealthSet.CreateFresh();
            var anatomy = new HumanoidCombatAnatomy();
            var report = AnatomicalCombatResolver.ResolveStrike(in claw, seed, in Settings, anatomy, ref health, victimPinned: seed % 2 == 0);
            if (report.OrganHit != PawnBodyPartIndex.Heart) continue;
            heartHits++;
            float heartBleed = anatomy.GetPart(PawnBodyPartIndex.Heart).CurrentBleedRateMlPerTick;
            minHeartBleed = MathF.Min(minHeartBleed, heartBleed);
            maxHeartBleed = MathF.Max(maxHeartBleed, heartBleed);

            float outside = AnatomicalCombatResolver.BandageableBleedMlPerTick(anatomy);
            float stopped = AnatomicalCombatResolver.ApplyBandage(anatomy);
            Assert.Equal(outside, stopped, 5);
            Assert.Equal(heartBleed, anatomy.GetPart(PawnBodyPartIndex.Heart).CurrentBleedRateMlPerTick); // internal bleeding stays
            Assert.Equal(0.0f, AnatomicalCombatResolver.BandageableBleedMlPerTick(anatomy));
            Assert.True(anatomy.ActiveBleedMlPerTick > 0.0f, "A cut heart still bleeds after the bandage.");
        }
        _output.WriteLine($"heart hits {heartHits}; heart bleed {minHeartBleed * 60f:F1} to {maxHeartBleed * 60f:F1} ml/s");
        Assert.True(heartHits > 0, "Some claw strikes must reach the heart.");
        Assert.True(maxHeartBleed * 60f <= AnatomicalCombatResolver.HeartOutputMlPerSecond(new HumanoidCombatAnatomy(), in Settings) * Settings.ExertionCardiacFactor + 0.01f);
    }

    [Fact]
    public void SeveredPart_TheWoundsOfItsChildPartsStopBleeding_TheStumpCarriesTheBleed()
    {
        var anatomy = new HumanoidCombatAnatomy();
        var health = PawnHealthSet.CreateFresh();

        // 1. A light cut on the left hand: it bleeds.
        var knife = new StrikerGeometry(massKg: 3.0f, velocityMs: 9.0f, contactAreaMm2: 40.0f, sharpnessRatio: 0.8f);
        bool handBleeds = false;
        ulong handSeed = 0;
        for (ulong seed = 0; seed < 5000 && !handBleeds; seed++)
        {
            if (AnatomicalCombatResolver.SelectStrikeZone(seed, in health) != PawnBodyPartIndex.LeftHand) continue;
            var trial = new HumanoidCombatAnatomy();
            var trialHealth = PawnHealthSet.CreateFresh();
            var r = AnatomicalCombatResolver.ResolveStrike(in knife, seed, in Settings, trial, ref trialHealth);
            if (r.Severed || r.PartDestroyed || trial.GetPart(PawnBodyPartIndex.LeftHand).CurrentBleedRateMlPerTick <= 0.0f) continue;
            AnatomicalCombatResolver.ResolveStrike(in knife, seed, in Settings, anatomy, ref health);
            handSeed = seed;
            handBleeds = true;
        }
        Assert.True(handBleeds, "No seed gives a bleeding left hand without losing it.");

        // 2. A pinned claw strike cuts off the left arm.
        DfBeastDescriptor beast = DfBeastGenerator.GenerateBeast(seed: 0xB3A57001u, threatMultiplier: 1.1f);
        StrikerGeometry claw = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast, in Settings);
        bool armSevered = false;
        for (ulong seed = 0; seed < 20000 && !armSevered; seed++)
        {
            if (AnatomicalCombatResolver.SelectStrikeZone(seed, in health) != PawnBodyPartIndex.LeftArm) continue;
            var trial = new HumanoidCombatAnatomy(); // the same hand cut, then this claw strike
            var trialHealth = PawnHealthSet.CreateFresh();
            AnatomicalCombatResolver.ResolveStrike(in knife, handSeed, in Settings, trial, ref trialHealth);
            if (!AnatomicalCombatResolver.ResolveStrike(in claw, seed, in Settings, trial, ref trialHealth, victimPinned: true).Severed) continue;
            AnatomicalCombatResolver.ResolveStrike(in claw, seed, in Settings, anatomy, ref health, victimPinned: true);
            armSevered = true;
        }
        Assert.True(armSevered, "No seed gives a severed left arm.");

        Assert.Equal(0.0f, anatomy.GetPart(PawnBodyPartIndex.LeftHand).CurrentBleedRateMlPerTick); // the lost hand does not bleed
        Assert.True(anatomy.GetPart(PawnBodyPartIndex.LeftArm).CurrentBleedRateMlPerTick > 0.0f, "The stump bleeds.");
        Assert.Equal(AnatomicalCombatResolver.GetPartCondition(anatomy, in health, PawnBodyPartIndex.LeftHand), HumanoidPartCondition.Severed);
    }

    [Fact]
    public void BandageItem_IsConsumedFromTheBackpack_AndRefusedWhenThereIsNone()
    {
        var backpack = new Chimera.Core.Macro.Items.SimItemContainer(containerId: 7, name: new Chimera.Core.Macro.History.FixedString64("test backpack"), capacity: 6, maxWeightKg: 80.0f);
        var torch = Chimera.Core.Macro.Items.SimItemOwnershipEngine.CreateInstance(Chimera.Core.Macro.Items.SimItemArchetypeId.MinersSafetyTorch);
        backpack.TryInsertItem(ref torch, out _);
        Assert.False(AnatomicalCombatResolver.TryTakeBandageItem(backpack)); // no cloth: refused
        Assert.Equal(1, backpack.ItemCount);                                  // the torch stays

        for (int i = 0; i < 2; i++)
        {
            var cloth = Chimera.Core.Macro.Items.SimItemOwnershipEngine.CreateInstance(AnatomicalCombatResolver.BandageItem);
            backpack.TryInsertItem(ref cloth, out _);
        }
        float massWithCloth = backpack.TotalMassKg;
        Assert.Equal(2, AnatomicalCombatResolver.CountBandageItems(backpack));
        Assert.True(AnatomicalCombatResolver.TryTakeBandageItem(backpack));
        Assert.Equal(1, AnatomicalCombatResolver.CountBandageItems(backpack));
        Assert.True(backpack.TotalMassKg < massWithCloth, "The used cloth leaves the backpack with its mass.");
        Assert.True(AnatomicalCombatResolver.TryTakeBandageItem(backpack));
        Assert.False(AnatomicalCombatResolver.TryTakeBandageItem(backpack));
        Assert.Equal(1, backpack.ItemCount);
    }

    [Fact]
    public void ClosedWound_HealsAtTheSliderRate_AndTheTissueRecovers_ButAnOpenWoundDoesNotHeal()
    {
        var (anatomy, health, report) = WoundWithoutSevering();
        float wounded = health.GetPartEfficiency(report.Part);
        Assert.True(wounded < 1.0f);
        Assert.True(anatomy.GetPart(report.Part).AccumulatedDamage > 0.0f);

        // An open wound: the part does not heal (one tick of bleeding and healing).
        AnatomicalCombatResolver.StepBleeding(anatomy, in Settings, ref health);
        AnatomicalCombatResolver.StepHealing(anatomy, in Settings, ref health);
        Assert.Equal(wounded, health.GetPartEfficiency(report.Part));
        float bloodLoss = health.BloodLoss;
        Assert.True(bloodLoss > 0.0f);

        // Close the wound. Ten seconds of healing: the part health rises by 10 s / heal time of the full health.
        AnatomicalCombatResolver.ApplyBandage(anatomy);
        float painBefore = health.Pain;
        for (int t = 0; t < 600; t++) AnatomicalCombatResolver.StepHealing(anatomy, in Settings, ref health);
        float expected = MathF.Min(1.0f, wounded + (10.0f / Settings.WoundHealSeconds));
        Assert.Equal(expected, health.GetPartEfficiency(report.Part), 3);
        Assert.True(health.BloodLoss < bloodLoss, "The body makes new blood when no wound is open.");
        Assert.True(health.Pain < painBefore || painBefore == 0.0f);

        // After the full heal time the part is whole again, the tissue damage is gone, and the blood comes back.
        int fullTicks = (int)MathF.Ceiling(MathF.Max(Settings.WoundHealSeconds, Settings.BloodRecoverySeconds) * 60.0f);
        for (int t = 0; t < fullTicks; t++) AnatomicalCombatResolver.StepHealing(anatomy, in Settings, ref health);
        Assert.Equal(1.0f, health.GetPartEfficiency(report.Part));
        Assert.Equal(0.0f, anatomy.GetPart(report.Part).AccumulatedDamage);
        Assert.Equal(0.0f, health.BloodLoss);
        Assert.Equal(HumanoidPartCondition.Intact, AnatomicalCombatResolver.GetPartCondition(anatomy, in health, report.Part));
    }

    [Fact]
    public void SeveredPart_DoesNotGrowBack_AndADeadVictimDoesNotHeal()
    {
        var anatomy = new HumanoidCombatAnatomy();
        var health = PawnHealthSet.CreateFresh();
        anatomy.GetPart(PawnBodyPartIndex.LeftArm).IsAmputated = true;
        health.AmputatePart(PawnBodyPartIndex.LeftArm);
        health.InflictDamage(PawnBodyPartIndex.RightLeg, 5.0f);
        for (int t = 0; t < (int)(Settings.WoundHealSeconds * 60.0f) + 60; t++) AnatomicalCombatResolver.StepHealing(anatomy, in Settings, ref health);

        Assert.Equal(0.0f, health.GetPartEfficiency(PawnBodyPartIndex.LeftArm));
        Assert.Equal(0.0f, health.GetPartEfficiency(PawnBodyPartIndex.LeftHand));
        Assert.Equal(HumanoidPartCondition.Severed, AnatomicalCombatResolver.GetPartCondition(anatomy, in health, PawnBodyPartIndex.LeftArm));
        Assert.Equal(HumanoidPartCondition.Severed, AnatomicalCombatResolver.GetPartCondition(anatomy, in health, PawnBodyPartIndex.LeftHand)); // lost with the arm
        Assert.Equal(1.0f, health.GetPartEfficiency(PawnBodyPartIndex.RightLeg)); // the closed wound healed

        var dead = PawnHealthSet.CreateFresh();
        dead.InflictDamage(PawnBodyPartIndex.RightLeg, 5.0f);
        dead.IsDead = true;
        float leg = dead.GetPartEfficiency(PawnBodyPartIndex.RightLeg);
        for (int t = 0; t < 600; t++) AnatomicalCombatResolver.StepHealing(anatomy, in Settings, ref dead);
        Assert.Equal(leg, dead.GetPartEfficiency(PawnBodyPartIndex.RightLeg));
    }

    [Fact]
    public void HealFully_RestoresAllPartsAndTheBlood()
    {
        var (anatomy, health, _) = WoundWithoutSevering();
        health.AmputatePart(PawnBodyPartIndex.RightArm);
        health.BloodLoss = 0.4f;
        AnatomicalCombatResolver.HealFully(anatomy, ref health);
        Assert.Equal(0.0f, anatomy.ActiveBleedMlPerTick);
        Assert.Equal(0.0f, health.BloodLoss);
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++) Assert.Equal(1.0f, health.GetPartEfficiency((PawnBodyPartIndex)i));
    }

    [Fact]
    public void HealingBandageAndCondition_DoNotAllocate()
    {
        var striker = new StrikerGeometry(massKg: 3.0f, velocityMs: 9.0f, contactAreaMm2: 40.0f, sharpnessRatio: 0.8f);
        var anatomy = new HumanoidCombatAnatomy();
        var health = PawnHealthSet.CreateFresh();
        AnatomicalCombatResolver.ResolveStrike(in striker, 1, in Settings, anatomy, ref health); // warm-up
        AnatomicalCombatResolver.StepHealing(anatomy, in Settings, ref health);
        AnatomicalCombatResolver.ApplyBandage(anatomy);
        AnatomicalCombatResolver.GetPartCondition(anatomy, in health, PawnBodyPartIndex.Torso);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong seed = 2; seed < 300; seed++)
        {
            AnatomicalCombatResolver.ResolveStrike(in striker, seed, in Settings, anatomy, ref health);
            AnatomicalCombatResolver.StepBleeding(anatomy, in Settings, ref health);
            AnatomicalCombatResolver.StepHealing(anatomy, in Settings, ref health);
            if (seed % 7 == 0) AnatomicalCombatResolver.ApplyBandage(anatomy);
            for (int p = 0; p < PawnBodyPartRegistry.TotalParts; p++) AnatomicalCombatResolver.GetPartCondition(anatomy, in health, (PawnBodyPartIndex)p);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void StepRespawn_ALivingVictim_NeverRespawns()
    {
        var anatomy = new HumanoidCombatAnatomy();
        var health = PawnHealthSet.CreateFresh();
        health.InflictDamage(PawnBodyPartIndex.LeftArm, 5.0f);
        float armHealth = health.GetPartEfficiency(PawnBodyPartIndex.LeftArm);
        int ticksDead = 7; // a value from an earlier death must not stay

        Assert.False(AnatomicalCombatResolver.StepRespawn(in Settings, anatomy, ref health, ref ticksDead));
        Assert.Equal(0, ticksDead);
        Assert.Equal(armHealth, health.GetPartEfficiency(PawnBodyPartIndex.LeftArm)); // no free healing
    }

    [Fact]
    public void StepRespawn_ADeadVictim_RespawnsHealed_ExactlyAfterTheSliderDelay()
    {
        // Kill the victim with real strikes: wounds, a bleed rate and damaged tissue layers stay behind.
        var striker = new StrikerGeometry(massKg: 40.0f, velocityMs: 12.0f, contactAreaMm2: 30.0f, sharpnessRatio: 0.9f);
        var anatomy = new HumanoidCombatAnatomy();
        var health = PawnHealthSet.CreateFresh();
        for (ulong seed = 0; seed < 500 && !health.IsDead; seed++)
        {
            AnatomicalCombatResolver.ResolveStrike(in striker, seed, in Settings, anatomy, ref health);
            health.CalculateCapacities(out _, out _, out _, out _, out _, out _, out _, out _);
        }
        Assert.True(health.IsDead, "The strikes must kill the victim.");

        int delayTicks = (int)MathF.Ceiling(Settings.RespawnDelaySeconds * 60.0f);
        Assert.True(delayTicks > 1, "The default respawn delay must be longer than one tick.");
        int ticksDead = 0;
        for (int t = 1; t < delayTicks; t++)
        {
            Assert.False(AnatomicalCombatResolver.StepRespawn(in Settings, anatomy, ref health, ref ticksDead), $"Respawn too early at tick {t}.");
            Assert.True(health.IsDead);
        }
        Assert.True(AnatomicalCombatResolver.StepRespawn(in Settings, anatomy, ref health, ref ticksDead));

        Assert.False(health.IsDead);
        Assert.Equal(0, ticksDead);
        Assert.Equal(1.0f, health.GetOverallHealthFraction());
        Assert.Equal(0.0f, health.BloodLoss);
        Assert.Equal(0.0f, anatomy.ActiveBleedMlPerTick);
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            Assert.Equal(1.0f, health.GetPartEfficiency((PawnBodyPartIndex)i));
        }

        // The tissue layers are whole again: the same strike gives the same wound as on a fresh body.
        var freshAnatomy = new HumanoidCombatAnatomy();
        var freshHealth = PawnHealthSet.CreateFresh();
        var weak = new StrikerGeometry(massKg: 3.0f, velocityMs: 9.0f, contactAreaMm2: 40.0f, sharpnessRatio: 0.8f);
        AnatomicalStrikeReport onFresh = AnatomicalCombatResolver.ResolveStrike(in weak, 11, in Settings, freshAnatomy, ref freshHealth);
        AnatomicalStrikeReport onRespawned = AnatomicalCombatResolver.ResolveStrike(in weak, 11, in Settings, anatomy, ref health);
        Assert.Equal(onFresh.Part, onRespawned.Part);
        Assert.Equal(onFresh.DeepestLayer, onRespawned.DeepestLayer);
        Assert.Equal(onFresh.BleedRateAddedMlPerTick, onRespawned.BleedRateAddedMlPerTick);
    }

    [Fact]
    public void StepRespawn_DoesNotAllocate()
    {
        var anatomy = new HumanoidCombatAnatomy();
        var health = PawnHealthSet.CreateFresh();
        int ticksDead = 0;
        health.IsDead = true;
        while (!AnatomicalCombatResolver.StepRespawn(in Settings, anatomy, ref health, ref ticksDead)) { } // warm-up: one full respawn

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int cycle = 0; cycle < 3; cycle++)
        {
            health.IsDead = true;
            while (!AnatomicalCombatResolver.StepRespawn(in Settings, anatomy, ref health, ref ticksDead)) { }
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Architecture_HeroRespawn_IsWiredInTheGame()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        string worldDir = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World");

        string combat = System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.Combat.cs"));
        Assert.Contains("AnatomicalCombatResolver.StepRespawn(in _combatSettings, _heroCombatAnatomy, ref _heroHealth, ref _heroTicksDead)", combat);
        Assert.Contains("rig.RestoreSeveredLimbs();", combat);                 // the Hero rig gets its limbs back
        Assert.Contains("TeleportHero(ShelterFloorCentre());", combat);       // Law V: the shelter floor centre comes from the seed (_shelterCenterPos)
        // The fate of the Hero holds a dead body (dying, encounter, spirit) until a true death; only then the respawn runs.
        Assert.Contains("if (_heroHealth.IsDead && _fate.State != HeroFateState.TrueDeath)", combat);
        Assert.Contains("_fate.BeginNewLife();", combat);

        string world = MainWorldSource.ReadAll(System.IO.Path.Combine(worldDir, "MainWorld.cs"));
        Assert.Contains("StepHeroRespawn();", world);                          // simulation worker
        Assert.Contains("ApplyPendingHeroRespawn();", world);                  // main thread
        Assert.Contains("StepHeroFate(microTick);", world);                    // the fate step comes before the respawn step
        Assert.True(world.IndexOf("StepHeroFate(microTick);", StringComparison.Ordinal) < world.IndexOf("StepHeroRespawn();", StringComparison.Ordinal));
    }

    [Fact]
    public void Architecture_HeroHealth_IsOwnedByTheWorker_TheMainThreadReadsAPublishedCopy()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        string worldDir = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World");
        string Read(string file) => System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, file)).Replace("\r\n", "\n");
        string combat = Read("MainWorld.Combat.cs");

        // Death by blood loss is decided on the worker tick, right after the bleeding step.
        Assert.Contains("AnatomicalCombatResolver.StepBleeding(_heroCombatAnatomy, in _combatSettings, ref _heroHealth);\n        _heroHealth.CalculateCapacities(", combat);
        // The only CalculateCapacities call on the shared set in all MainWorld files is that worker call.
        string world = MainWorldSource.ReadAll(System.IO.Path.Combine(worldDir, "MainWorld.cs"));
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(world, System.Text.RegularExpressions.Regex.Escape("_heroHealth.CalculateCapacities(")).Count);
        // The worker publishes a copy under a lock; the respawn flag comes after the publish.
        Assert.Contains("lock (_heroHealthViewLock) _heroHealthView = _heroHealth;", combat);
        Assert.Contains("PublishHeroHealthView(); // before the respawn flag", combat);
        // Main-thread files read only the published copy.
        foreach (string file in new[] { "MainWorld.Process.cs", "MainWorld.Process.Hud.cs", "MainWorld.HeroPhysics.cs", "MainWorld.CombatProof.cs", "MainWorld.Process.DebugOverlay.cs" })
        {
            Assert.DoesNotContain("_heroHealth.", Read(file));
            Assert.DoesNotContain("_heroHealth;", Read(file));
        }
        // /bandage: the Command Chat only sends the request; the worker takes the cloth roll from the backpack.
        int command = combat.IndexOf("private bool TryHandleCombatCommand", StringComparison.Ordinal);
        int commandEnd = combat.IndexOf("\n    }\n", command, StringComparison.Ordinal);
        Assert.DoesNotContain("TryTakeBandageItem", combat[command..commandEnd]);
        int service = combat.IndexOf("private void ServiceHeroBandageOnWorker", StringComparison.Ordinal);
        Assert.True(service > 0 && combat.IndexOf("TryTakeBandageItem(_heroBackpack)", service, StringComparison.Ordinal) > service);
    }

    [Fact]
    public void Architecture_WoundCare_IsWiredInTheGame()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        string worldDir = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World");

        string combat = System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.Combat.cs"));
        Assert.Contains("AnatomicalCombatResolver.StepHealing(_heroCombatAnatomy, in _combatSettings, ref _heroHealth);", combat);
        Assert.Contains("AnatomicalCombatResolver.ApplyBandage(_heroCombatAnatomy);", combat);
        Assert.Contains("case \"/wounds\":", combat);
        Assert.Contains("case \"/bandage\":", combat);
        Assert.Contains("case \"/heal\":", combat);
        Assert.Contains("rig.IsLyingDead = dead;", combat); // the death pose

        string world = MainWorldSource.ReadAll(System.IO.Path.Combine(worldDir, "MainWorld.cs"));
        Assert.Contains("if (TryHandleCombatCommand(verb, parts)) return;", world);
        Assert.Contains("ApplyHeroDeathPose();", world);
        Assert.Contains("{BuildHeroBodyStatusText()}", world);               // the HUD shows the real body state
        Assert.DoesNotContain("• Head: Intact [Brain, Skull, Jaw]", world);  // no fixed text
    }

    [Fact]
    public void Architecture_BeastContactAttack_GoesThroughTheAnatomicalResolver_InTheGame()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        string worldDir = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World");

        string combat = System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.Combat.cs"));
        // The strike reaches the body that the player has (the Hero or a host): the Core router calls the resolver.
        Assert.Contains("StrikePlayerBody(", combat);
        Assert.Contains("HeroHostRules.ResolveStrikeOnPlayer(", System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.AfterlifeHost.cs")));
        Assert.Contains("AnatomicalCombatResolver.ResolveStrike(", System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "src", "Chimera.Core", "Micro", "Fantasy", "HeroFateHost.cs")));
        Assert.Contains("AnatomicalCombatSettings.FromBank(", combat);        // Law V: parameters from sliders
        Assert.Contains("_pendingHeroLimbLoss.Enqueue(", combat);             // worker -> main thread
        Assert.Contains("SeverLimbOnRig(", combat);                           // the Hero rig loses the limb

        string world = MainWorldSource.ReadAll(System.IO.Path.Combine(worldDir, "MainWorld.cs"));
        Assert.Contains("TryResolveBeastStrikeOnHero(in beast, in atk, in heroPos, BeastStrikeSeed(in beast, microTick));", world);
        Assert.Contains("ApplyPendingHeroLimbLoss();", world);
        Assert.Contains("HandleBeastStrikeCommand(parts);", world);          // Law VIII: test command in Command Chat
    }

    [Fact]
    public void SocialBrawlStrike_RoutesThroughAnatomicalResolver_AppliesTissueWoundsAndZeroAllocations()
    {
        var heavyHook = new BrawlStrikeAttempt(201, 1, 0, BrawlStrikeType.HeavyHook, 78f, 1.35f, hasBrawlerTrait: true, hasBloodlustTrait: true);
        var lightJab = new BrawlStrikeAttempt(201, 1, 0, BrawlStrikeType.JabPunch, 65f, 0.8f, hasBrawlerTrait: false, hasBloodlustTrait: false);

        float heavyDmg = 0f, lightDmg = 0f;
        int heavyDepth = 0;
        for (ulong seed = 10; seed < 110; seed++)
        {
            var hA = PawnHealthSet.CreateFresh();
            var aA = new HumanoidCombatAnatomy(in Settings);
            var rHeavy = SocialInteractionSimulator.ResolveSocialBrawlStrike(in heavyHook, seed, in Settings, aA, ref hA, victimPinned: true);

            var hB = PawnHealthSet.CreateFresh();
            var aB = new HumanoidCombatAnatomy(in Settings);
            var rLight = SocialInteractionSimulator.ResolveSocialBrawlStrike(in lightJab, seed, in Settings, aB, ref hB, victimPinned: false);

            Assert.Equal(rHeavy.Part, rLight.Part);
            heavyDmg += rHeavy.DamageApplied;
            lightDmg += rLight.DamageApplied;
            heavyDepth = Math.Max(heavyDepth, rHeavy.DeepestLayer);
        }

        Assert.True(heavyDepth >= 0);
        Assert.True(heavyDmg > lightDmg, $"Heavy brawler hook ({heavyDmg:F1}) should deal more anatomical damage than light jab ({lightDmg:F1}).");

        // Zero steady-state heap allocation check
        var health = PawnHealthSet.CreateFresh();
        var anatomy = new HumanoidCombatAnatomy(in Settings);
        SocialInteractionSimulator.ResolveSocialBrawlStrike(in heavyHook, 1UL, in Settings, anatomy, ref health);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong s = 2; s < 64; s++)
        {
            health = PawnHealthSet.CreateFresh();
            anatomy.Reset();
            SocialInteractionSimulator.ResolveSocialBrawlStrike(in heavyHook, s, in Settings, anatomy, ref health);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ColonistAppendageAmputation_EmitsSeveredLimbRenderEvent_WithValidRigPartId()
    {
        var cleaver = new StrikerGeometry(massKg: 40.0f, velocityMs: 20.0f, contactAreaMm2: 30.0f, sharpnessRatio: 3.0f);
        bool emitted = false;
        var colonistPos = new Vector3(12.5f, 5.0f, 18.5f);
        var attackerPos = new Vector3(11.0f, 5.0f, 18.5f);
        var color = new Vector4(0.25f, 0.45f, 0.85f, 1.0f);

        for (ulong seed = 0; seed < 500; seed++)
        {
            var health = PawnHealthSet.CreateFresh();
            var anatomy = new HumanoidCombatAnatomy(in Settings);
            var report = AnatomicalCombatResolver.ResolveStrike(in cleaver, seed, in Settings, anatomy, ref health, victimPinned: true);
            if (report.Severed && AnatomicalCombatResolver.RigLimbIdFor(report.Part) != 0)
            {
                Assert.True(AnatomicalCombatResolver.TryCreateSeveredLimbEvent(201UL, in report, colonistPos, attackerPos, cleaver.VelocityMs, color, out var evt));
                Assert.Equal(201UL, evt.VictimEntityId);
                Assert.InRange(evt.PartId, (byte)1, (byte)7);
                Assert.Equal(colonistPos, evt.WorldPosition);
                Assert.True(evt.LinearVelocity.Length() > 0.1f);
                Assert.True(evt.Dimensions.X > 0f && evt.Dimensions.Y > 0f);
                emitted = true;
                break;
            }
        }

        Assert.True(emitted, "Expected at least one colonist appendage amputation to emit SeveredLimbRenderEvent.");
    }

    [Fact]
    public void Architecture_SocialBrawlAndColonistSeveredLimb_WiredIntoMainWorldCombat()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        string worldDir = System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World");

        string combat = System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.Combat.cs"));
        string colonists = System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.Colonists.cs"));
        string worker = System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.SimulationWorker.cs"));
        string process = System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.Process.cs"));

        Assert.Contains("ResolveSocialBrawlExchangeOnWorker(", colonists);
        Assert.DoesNotContain("outcome.WoundSeverity.PainInflicted * 0.25f", colonists);
        Assert.Contains("SocialInteractionSimulator.ResolveSocialBrawlStrike(", combat);
        Assert.Contains("EmitColonistSeveredLimb(", combat);
        Assert.Contains("ApplyPendingColonistLimbLoss(", combat);
        Assert.Contains("HumanoidVoxelRigNode", combat);
        Assert.Contains("ApplyPendingColonistLimbLoss();", process);
        Assert.Contains("SetSeveredLimbs(CollectionsMarshal.AsSpan(_workerSeveredLimbsScratch))", worker);
    }
}
