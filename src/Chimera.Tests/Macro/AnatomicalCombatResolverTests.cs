using System;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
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
            lightBlood += a.BloodLossAdded; heavyBlood += b.BloodLossAdded;
            lightDepth += a.DeepestLayer; heavyDepth += b.DeepestLayer;
        }

        _output.WriteLine($"light: damage {lightDamage:F1}, blood {lightBlood:F3}, depth {lightDepth} | heavy: damage {heavyDamage:F1}, blood {heavyBlood:F3}, depth {heavyDepth}");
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
            var report = AnatomicalCombatResolver.ResolveStrike(in cleaver, seed, in Settings, new HumanoidCombatAnatomy(), ref health);

            Assert.True(report.DeepestLayer >= 0, "This strike must cut the skin.");
            Assert.True(health.GetPartEfficiency(report.Part) < 1.0f, $"{report.Part} must be wounded.");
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
        while (!health.IsDead && !health.IsDowned && strikes < 500)
        {
            AnatomicalCombatResolver.ResolveStrike(in striker, (ulong)strikes, in Settings, anatomy, ref health);
            strikes++;
        }

        _output.WriteLine($"Beast {beast.BeastId} ({beast.MassKg:F0} kg, sharpness {beast.NaturalSharpnessRatio:F2}, {beast.StrikerContactAreaMm2:F0} mm2): victim down after {strikes} strikes. Health {health.GetOverallHealthFraction():P0}.");
        Assert.True(health.IsDead || health.IsDowned, "A Forgotten Beast must bring a humanoid down.");
        Assert.True(strikes > 1, "One strike must not always end the fight.");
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
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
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
        Assert.Contains("AnatomicalCombatResolver.ResolveStrike(", combat);
        Assert.Contains("AnatomicalCombatSettings.FromBank(", combat);        // Law V: parameters from sliders
        Assert.Contains("_pendingHeroLimbLoss.Enqueue(", combat);             // worker -> main thread
        Assert.Contains("SeverLimbOnRig(", combat);                           // the Hero rig loses the limb

        string world = System.IO.File.ReadAllText(System.IO.Path.Combine(worldDir, "MainWorld.cs"));
        Assert.Contains("TryResolveBeastStrikeOnHero(in beast, in atk, in heroPos, microTick);", world);
        Assert.Contains("ApplyPendingHeroLimbLoss();", world);
        Assert.Contains("HandleBeastStrikeCommand(parts);", world);          // Law VIII: test command in Command Chat
    }
}
