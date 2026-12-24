using System;
using System.Numerics;
using Chimera.Core.Combat;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Possession;
using Chimera.Core.Psychology;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Independent runtime behavioral and zero-allocation verification suite for REQ-ORB-01 through REQ-ORB-14.
/// </summary>
public class ReqOrbAndPossessionTests
{
    private static void ForceGcBeforeMeasure()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    // -------------------------------------------------------------------------
    // REQ-ORB-01: BirthAgeUpEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqOrb01_BirthAgeUp_FirstPlaythroughProgressesFromBirthThroughBondToOpenWorld()
    {
        var engine = new BirthAgeUpEngine();
        var settings = new BirthAgeUpSettings(ageBond: 16.0f, ageOpenWorld: 18.0f, secondsPerStage: 1.0f);
        engine.StartFreshBirthIntro(98765UL, in settings, isFirstPlaythrough: true);

        BirthAgeUpSnapshot birthSnap = engine.CreateSnapshot();
        Assert.True(birthSnap.IsFirstPlaythrough);
        Assert.True(birthSnap.IsFreshBirthIntroActive);
        Assert.True(birthSnap.IsOrbManifestedAtBirth);
        Assert.Equal(0.0f, birthSnap.CurrentAgeYears, 3);
        Assert.Equal(LifeProgressionStage.Birth, birthSnap.Stage);
        Assert.Equal(AgeUpSlideKind.NewbornCradleAndLight, birthSnap.CurrentSlideKind);
        Assert.False(birthSnap.IsOrbBondUnlocked);
        Assert.False(birthSnap.IsOriginPortalQuestUnlocked);
        Assert.False(birthSnap.IsOpenWorldUnlocked);
        Assert.False(birthSnap.IsNarrativeDirectorUnlocked);

        // Advance through slides 0..4 to reach AgeBond (16)
        bool sawBondEdge = false;
        bool sawOpenWorldEdge = false;
        for (int tick = 1; tick <= 60 * 10; tick++)
        {
            engine.StepMicroTick((ulong)tick, in settings);
            BirthAgeUpSnapshot snap = engine.CreateSnapshot();
            if (snap.JustReachedBondAge) sawBondEdge = true;
            if (snap.JustReachedOpenWorldAge) sawOpenWorldEdge = true;
        }

        BirthAgeUpSnapshot finalSnap = engine.CreateSnapshot();
        Assert.True(sawBondEdge, "BondAge threshold edge must fire once during age-up.");
        Assert.True(sawOpenWorldEdge, "OpenWorldAge threshold edge must fire once during age-up.");
        Assert.False(finalSnap.IsFreshBirthIntroActive);
        Assert.True(finalSnap.CurrentAgeYears >= 18.0f);
        Assert.Equal(LifeProgressionStage.OpenWorldAdulthood, finalSnap.Stage);
        Assert.True(finalSnap.IsOrbBondUnlocked);
        Assert.True(finalSnap.IsOriginPortalQuestUnlocked);
        Assert.True(finalSnap.IsOpenWorldUnlocked);
        Assert.True(finalSnap.IsNarrativeDirectorUnlocked);
    }

    [Fact]
    public void ReqOrb01_BirthAgeUp_NonFirstPlaythroughSkipsIntroAndRespectsWorldConfig()
    {
        var bank = new ContinuousParameterBank();
        var config = new WorldConfig(42UL, ageBond: 14.0f, ageOpenWorld: 20.0f);
        BirthAgeUpSettings settings = BirthAgeUpSettings.FromWorldAndBank(in config, bank);

        Assert.Equal(14.0f, settings.AgeBond, 3);
        Assert.Equal(20.0f, settings.AgeOpenWorld, 3);

        var engine = new BirthAgeUpEngine();
        engine.StartFreshBirthIntro(42UL, in settings, isFirstPlaythrough: false);
        BirthAgeUpSnapshot snap = engine.CreateSnapshot();

        Assert.False(snap.IsFreshBirthIntroActive);
        Assert.True(snap.IsOrbBondUnlocked);
        Assert.True(snap.IsOpenWorldUnlocked);
        Assert.True(snap.CurrentAgeYears >= 20.0f);
    }

    [Fact]
    public void ReqOrb01_BirthAgeUp_SteadyState_ZeroHeapAllocations()
    {
        var engine = new BirthAgeUpEngine();
        var settings = BirthAgeUpSettings.Default;
        engine.StartFreshBirthIntro(555UL, in settings, isFirstPlaythrough: true);

        for (int i = 0; i < 120; i++)
        {
            engine.StepMicroTick((ulong)i, in settings);
            _ = engine.CreateSnapshot();
        }

        ForceGcBeforeMeasure();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 120; i < 1120; i++)
        {
            engine.StepMicroTick((ulong)i, in settings);
            _ = engine.CreateSnapshot();
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-ORB-02 & REQ-ORB-03: OrbBondAndFilterEngine
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(false, OrbBondRank.BondedEqual)]
    [InlineData(true, OrbBondRank.BondedSuperior)]
    public void ReqOrb02_OrbBond_CannotTameBeforeAgeBond_UnlocksAbilitiesAtAgeBond(
        bool asSuperior,
        OrbBondRank expectedRank)
    {
        var engine = new OrbBondAndFilterEngine();
        var settings = OrbBondAndFilterSettings.Default;
        var bag = new MaterialBagOfHolding();
        engine.Reset(101UL, currentAgeYears: 10.0f);

        Assert.Equal(OrbBondRank.UnbondedProtoLight, engine.BondRank);
        Assert.False(engine.IsOrbBonded);
        Assert.False(engine.ActiveAbilitiesUnlocked);
        Assert.False(engine.TryOrbBond(asSuperior, in settings));
        Assert.False(engine.ProcessCollectedMaterial(MaterialId.OreHematite, 10, bag));
        Assert.Equal(0L, bag.GetCount(MaterialId.OreHematite));

        // Reach AgeBond (16)
        engine.SyncAge(settings.AgeBond);
        Assert.False(engine.TameOrb(OrbBondRank.UnbondedProtoLight, in settings));
        Assert.True(engine.TryOrbBond(asSuperior, in settings));
        Assert.Equal(expectedRank, engine.BondRank);
        Assert.True(engine.IsOrbBonded);
        Assert.True(engine.ActiveAbilitiesUnlocked);

        // Bonded abilities now allow material routing into Bag of Holding
        Assert.True(engine.ProcessCollectedMaterial(MaterialId.OreHematite, 12, bag));
        Assert.Equal(12L, bag.GetCount(MaterialId.OreHematite));
    }

    [Fact]
    public void ReqOrb03_KeepFilter_AndIdleTickCliffDumpPortal_RespectsCpuBudgetAndLedgeGeometry()
    {
        var engine = new OrbBondAndFilterEngine();
        var settings = new OrbBondAndFilterSettings(
            ageBond: 16.0f,
            cliffDumpIdleThresholdTicks: 10,
            cliffDumpMaxBatch: 4,
            cliffDumpSearchRadiusM: 24.0f,
            cliffDumpMinDropMeters: 4.0f,
            idleCpuThresholdMs: 8.5f);
        var bag = new MaterialBagOfHolding();
        engine.Reset(777UL, currentAgeYears: 16.0f);
        Assert.True(engine.TryOrbBond(asSuperior: false, in settings));

        // Reject Soil & SedimentaryRock categories, keep Ores & Gems
        engine.SetCategoryKeepFilter(OrbKeepCategory.SoilsAndSediment, false);
        engine.SetMaterialKeepFilter(MaterialId.RockLimestone, OrbKeepRule.Dump);

        Assert.True(engine.ProcessCollectedMaterial(MaterialId.OreHematite, 50, bag));
        Assert.True(engine.ProcessCollectedMaterial(MaterialId.GemDiamond, 5, bag));
        Assert.False(engine.ProcessCollectedMaterial(MaterialId.SoilLoam, 200, bag));
        Assert.False(engine.ProcessCollectedMaterial(MaterialId.RockLimestone, 150, bag));

        Assert.Equal(55L, bag.TotalMaterialUnits);
        Assert.Equal(2, engine.PendingDumpCount);

        // Synthetic voxel cliff: solid at x <= 10 for y <= 10; open drop of >= 8m at x > 10
        Func<int, int, int, bool> cliffGeometry = (x, y, z) => x <= 10 ? y <= 10 : y <= 0;
        Vector3 heroPos = new(4.0f, 11.0f, 0.0f);

        // High CPU load (14.0ms > 8.5ms) must NOT trigger cliff dump
        int busyEjected = engine.StepCliffDumpIdleTick(100UL, heroPos, 14.0, in settings, cliffGeometry, bag);
        Assert.Equal(0, busyEjected);
        Assert.Equal(2, engine.PendingDumpCount);

        // Idle CPU tick (2.5ms <= 8.5ms) opens cliff-facing dump portal and ejects queued waste
        int idleEjected = engine.StepCliffDumpIdleTick(101UL, heroPos, 2.5, in settings, cliffGeometry, bag);
        Assert.Equal(2, idleEjected);
        Assert.Equal(0, engine.PendingDumpCount);
        Assert.Equal(350L, engine.TotalDumpedUnits);

        OrbBondAndFilterSnapshot snap = engine.CreateSnapshot(in settings);
        Assert.True(snap.IsDumpPortalOpen);
        Assert.True(snap.PortalDropMeters >= settings.CliffDumpMinDropMeters);

        Assert.True(engine.TryDequeueEjectionEvent(out OrbCliffEjectionEvent e1));
        Assert.True(engine.TryDequeueEjectionEvent(out OrbCliffEjectionEvent e2));
        Assert.False(engine.TryDequeueEjectionEvent(out _));
        Assert.Equal(MaterialId.SoilLoam, e1.Material);
        Assert.Equal(MaterialId.RockLimestone, e2.Material);
        Assert.True(e1.EjectionVelocity.LengthSquared() > 1.0f);
    }

    [Fact]
    public void ReqOrb03_OrbBondAndFilter_SteadyState_ZeroHeapAllocations()
    {
        var engine = new OrbBondAndFilterEngine();
        var settings = OrbBondAndFilterSettings.Default;
        var bag = new MaterialBagOfHolding();
        engine.Reset(333UL, currentAgeYears: 16.0f);
        engine.TryOrbBond(true, in settings);
        engine.SetCategoryKeepFilter(OrbKeepCategory.SoilsAndSediment, false);
        Func<int, int, int, bool> flatSolid = (x, y, z) => y <= 0;
        Vector3 heroPos = new(0.0f, 1.0f, 0.0f);

        for (int i = 0; i < 60; i++)
        {
            engine.ProcessCollectedMaterial(MaterialId.SoilLoam, 1, bag);
            engine.StepCliffDumpIdleTick((ulong)i, heroPos, 2.0, in settings, flatSolid, bag);
            while (engine.TryDequeueEjectionEvent(out _)) { }
            _ = engine.CreateSnapshot(in settings);
        }

        ForceGcBeforeMeasure();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 60; i < 1060; i++)
        {
            engine.ProcessCollectedMaterial(MaterialId.SoilLoam, 1, bag);
            engine.StepCliffDumpIdleTick((ulong)i, heroPos, 2.0, in settings, flatSolid, bag);
            while (engine.TryDequeueEjectionEvent(out _)) { }
            _ = engine.CreateSnapshot(in settings);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-ORB-04: OrbSpellcraftDisparityEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqOrb04_OrbSpellcraft_FirstSoulAndDescendantsOutperformNpcWizardWithAdaptationAndLore()
    {
        var engine = new OrbSpellcraftDisparityEngine();
        var settings = OrbSpellcraftSettings.Default;
        engine.Reset(909UL);

        var playerSuperior = new OrbSpellcraftRecipe
        {
            Lineage = SpellcasterLineageKind.OrbBondedPlayerSuperior,
            BondRank = OrbBondRank.BondedSuperior,
            GenerationDepth = 0,
            PrimaryAspect = SpellAspectKind.Thermal,
            SecondaryAspect = SpellAspectKind.Kinetic,
            TertiaryAspect = SpellAspectKind.Aether,
            AspectCount = 3,
            AmbientHumidity01 = 0.85f,
            TargetArmorResilience01 = 0.75f,
            EnableEnvironmentalAdaptation = true
        };

        var descendantGen2 = playerSuperior;
        descendantGen2.Lineage = SpellcasterLineageKind.OrbBondedDescendant;
        descendantGen2.GenerationDepth = 2;

        SpellcraftEvaluationResult heroResult = engine.EvaluateSpellcraft(in playerSuperior, in settings, rollMisfire: false);
        SpellcraftEvaluationResult descResult = engine.EvaluateSpellcraft(in descendantGen2, in settings, rollMisfire: false);
        SpellcraftEvaluationResult npcResult = engine.EvaluateNpcWizardSpell(
            SpellAspectKind.Thermal,
            SpellAspectKind.Kinetic,
            aspectCount: 3,
            in settings);

        // Hero & descendants fuse 3 aspects, adapt mid-flight, never misfire, and out-scale NPC wizards
        Assert.Equal(3, heroResult.EffectiveCombinedAspects);
        Assert.True(heroResult.CanAdaptMidFlight);
        Assert.True(heroResult.EnvironmentalAdaptationApplied);
        Assert.Equal(0.0f, heroResult.MisfireRisk01);
        Assert.False(heroResult.Misfired);
        Assert.Equal(OrbSpellcraftLore.LoreIdFirstSoulConduit, heroResult.LoreEntryId);

        Assert.Equal(3, descResult.EffectiveCombinedAspects);
        Assert.Equal(OrbSpellcraftLore.LoreIdDescendantEcho, descResult.LoreEntryId);
        Assert.True(heroResult.CombinedPotencyMultiplier > descResult.CombinedPotencyMultiplier);
        Assert.True(descResult.CombinedPotencyMultiplier > npcResult.CombinedPotencyMultiplier);

        // NPC wizard capped at 2 aspects, no mid-flight adaptation, high entropy waste & misfire risk
        Assert.Equal(2, npcResult.EffectiveCombinedAspects);
        Assert.False(npcResult.CanAdaptMidFlight);
        Assert.False(npcResult.EnvironmentalAdaptationApplied);
        Assert.True(npcResult.EntropyWasteRatio01 > heroResult.EntropyWasteRatio01);
        Assert.True(npcResult.MisfireRisk01 > 0.0f);
        Assert.True(npcResult.ManaCostMultiplier > heroResult.ManaCostMultiplier);
        Assert.Equal(OrbSpellcraftLore.LoreIdNpcWizardScaffolding, npcResult.LoreEntryId);

        // Lore registry returns non-empty explanatory entries for all 3 IDs
        Assert.False(string.IsNullOrWhiteSpace(OrbSpellcraftLore.GetLoreEntry(OrbSpellcraftLore.LoreIdFirstSoulConduit)));
        Assert.False(string.IsNullOrWhiteSpace(OrbSpellcraftLore.GetLoreEntry(OrbSpellcraftLore.LoreIdDescendantEcho)));
        Assert.False(string.IsNullOrWhiteSpace(OrbSpellcraftLore.GetLoreEntry(OrbSpellcraftLore.LoreIdNpcWizardScaffolding)));
    }

    [Fact]
    public void ReqOrb04_OrbSpellcraft_SteadyState_ZeroHeapAllocations()
    {
        var engine = new OrbSpellcraftDisparityEngine();
        var settings = OrbSpellcraftSettings.Default;
        engine.Reset(123UL);

        var recipe = new OrbSpellcraftRecipe
        {
            Lineage = SpellcasterLineageKind.OrbBondedPlayerEqual,
            BondRank = OrbBondRank.BondedEqual,
            PrimaryAspect = SpellAspectKind.Thermal,
            SecondaryAspect = SpellAspectKind.Aero,
            TertiaryAspect = SpellAspectKind.Aether,
            AspectCount = 3,
            AmbientHumidity01 = 0.6f,
            TargetArmorResilience01 = 0.4f,
            EnableEnvironmentalAdaptation = true
        };

        for (int i = 0; i < 60; i++)
        {
            _ = engine.EvaluateSpellcraft(in recipe, in settings);
            _ = engine.EvaluateNpcWizardSpell(SpellAspectKind.Thermal, SpellAspectKind.Aero, 3, in settings);
        }

        ForceGcBeforeMeasure();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            _ = engine.EvaluateSpellcraft(in recipe, in settings);
            _ = engine.EvaluateNpcWizardSpell(SpellAspectKind.Thermal, SpellAspectKind.Aero, 3, in settings);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-ORB-05, REQ-ORB-06, REQ-ORB-07: OrbRegenAndRescueEngine
    // -------------------------------------------------------------------------

    [Fact]
    public unsafe void ReqOrb05_NonCombatRegen_HealsOutOfCombatGrounded_BlocksWhenJumpingInCombatOrDead()
    {
        var engine = new OrbRegenAndRescueEngine();
        engine.Reset(0x3249654F4F44954UL, Vector3.Zero);

        var health = PawnHealthSet.CreateFresh();
        var anatomy = new HumanoidCombatAnatomy();
        health.InflictDamage(PawnBodyPartIndex.Torso, 20.0f);
        float damagedTorsoHp = health.PartHealth[(int)PawnBodyPartIndex.Torso];

        // 1. Jumping suppresses regen
        var jumpingInput = new OrbRescueTickInput
        {
            HeroPosition = Vector3.Zero,
            IsGrounded = false,
            JumpPressed = true,
            TicksSinceLastStrike = engine.Settings.CombatCooldownTicks + 10,
            HasOrbBond = true
        };
        engine.StepMicroTick(1UL, in jumpingInput, ref health, anatomy, ReadOnlySpan<OrbRescueCandidate>.Empty, out _, out _);
        Assert.False(engine.OrbRegenActive);
        Assert.Equal(damagedTorsoHp, health.PartHealth[(int)PawnBodyPartIndex.Torso], 4);

        // 2. Active combat suppresses regen
        var combatInput = new OrbRescueTickInput
        {
            HeroPosition = Vector3.Zero,
            IsGrounded = true,
            ActivelyAttacking = true,
            TicksSinceLastStrike = 0,
            HasOrbBond = true
        };
        engine.StepMicroTick(2UL, in combatInput, ref health, anatomy, ReadOnlySpan<OrbRescueCandidate>.Empty, out _, out _);
        Assert.False(engine.OrbRegenActive);
        Assert.Equal(damagedTorsoHp, health.PartHealth[(int)PawnBodyPartIndex.Torso], 4);

        // 3. Out of combat & grounded heals smoothly
        var calmInput = new OrbRescueTickInput
        {
            HeroPosition = Vector3.Zero,
            IsGrounded = true,
            ActivelyAttacking = false,
            TicksSinceLastStrike = engine.Settings.CombatCooldownTicks + 60,
            HasOrbBond = true
        };
        for (ulong t = 3; t <= (ulong)(engine.Settings.CombatCooldownTicks + 60); t++)
        {
            engine.StepMicroTick(t, in calmInput, ref health, anatomy, ReadOnlySpan<OrbRescueCandidate>.Empty, out _, out _);
        }
        Assert.True(engine.OrbRegenActive);
        Assert.True(health.PartHealth[(int)PawnBodyPartIndex.Torso] > damagedTorsoHp);

        // 4. Dead body never self-revives via NonCombatRegen or StabilizeWound, while bleeds are stabilized
        health.IsDead = true;
        health.BloodLoss = 0.65f;
        anatomy.GetPart(PawnBodyPartIndex.Torso).CurrentBleedRateMlPerTick = 0.05f;

        float healedDead = engine.NonCombatRegen(ref health, anatomy, isOutOfCombat: true, isJumping: false, healBudgetHp: 10.0f);
        Assert.Equal(0.0f, healedDead);
        Assert.True(health.IsDead);

        for (int i = 0; i < 600; i++)
        {
            engine.StabilizeWound(ref health, anatomy, engine.Settings.StabilizeBleedDecayPerTick, engine.Settings.StabilizeBloodLossCeiling);
        }
        Assert.True(engine.WoundStabilized);
        Assert.True(anatomy.ActiveBleedMlPerTick <= 1e-6f);
        Assert.True(health.IsDead, "Orb wound stabilization must NOT self-revive a dead body.");
    }

    [Fact]
    public void ReqOrb06_ImageOnlyOrbCommunication_EmitsTextForbiddenMotifsAndRespectsTimers()
    {
        var engine = new OrbRegenAndRescueEngine();
        engine.Reset(0xABCD1234UL, Vector3.Zero);

        var health = PawnHealthSet.CreateFresh();
        var anatomy = new HumanoidCombatAnatomy();
        health.InflictDamage(PawnBodyPartIndex.LeftArm, 15.0f);

        var calmInput = new OrbRescueTickInput
        {
            HeroPosition = Vector3.Zero,
            IsGrounded = true,
            TicksSinceLastStrike = engine.Settings.CombatCooldownTicks + 30,
            HasOrbBond = true
        };

        engine.StepMicroTick(10UL, in calmInput, ref health, anatomy, ReadOnlySpan<OrbRescueCandidate>.Empty, out _, out _);

        Assert.True(engine.TryDequeueImageCommRequest(out OrbImageCommRequest req));
        Assert.True(req.IsTextForbidden);
        Assert.Equal(OrbSpeechImageId.GentleMending, req.ImageId);
        Assert.NotEqual(0UL, req.DeterministicPromptSeed);
        Assert.False(engine.TryDequeueImageCommRequest(out _), "Dequeued image request must not repeat.");

        // Entering combat emits CombatWarning image motif
        var combatInput = calmInput;
        combatInput.ActivelyAttacking = true;
        combatInput.TicksSinceLastStrike = 0;
        engine.StepMicroTick(11UL, in combatInput, ref health, anatomy, ReadOnlySpan<OrbRescueCandidate>.Empty, out _, out _);
        Assert.True(engine.TryDequeueImageCommRequest(out OrbImageCommRequest warnReq));
        Assert.Equal(OrbSpeechImageId.CombatWarning, warnReq.ImageId);
        Assert.True(warnReq.IsTextForbidden);
    }

    [Fact]
    public unsafe void ReqOrb07_FetchHealerMonkRevive_AndFallbackPossessOrFastForwardBoundary()
    {
        var settings = new OrbRegenAndRescueSettings(
            orbRegenHpPerSecond: 1.0f,
            combatCooldownSeconds: 1.0f,
            stabilizeBleedDecayPerSecond: 5.0f,
            stabilizeBloodLossCeiling: 0.25f,
            imageDisplaySeconds: 2.0f,
            imageCooldownSeconds: 1.0f,
            leapRadiusM: 40.0f,
            rescueSeekSpeedMs: 120.0f,
            healerReachM: 2.5f,
            monkRevivePartFloor: 0.45f);
        var engine = new OrbRegenAndRescueEngine(in settings);
        engine.Reset(4444UL, Vector3.Zero);

        var heroHealth = PawnHealthSet.CreateFresh();
        var heroAnatomy = new HumanoidCombatAnatomy();
        heroHealth.InflictDamage(PawnBodyPartIndex.Torso, 100.0f);
        heroHealth.IsDead = true;

        Vector3 monkPos = new(18.0f, 0.0f, 0.0f);
        Span<OrbRescueCandidate> candidates = stackalloc OrbRescueCandidate[2];
        candidates[0] = new OrbRescueCandidate(0, 200UL, OrbCandidateKind.Humanoid, new Vector3(10.0f, 0.0f, 0.0f), 10.0f, true, true, false, false);
        candidates[1] = new OrbRescueCandidate(1, 300UL, OrbCandidateKind.HealerMonk, monkPos, 50.0f, true, true, true, true);

        var deadInput = new OrbRescueTickInput
        {
            HeroPosition = Vector3.Zero,
            IsGrounded = true,
            HasOrbBond = true
        };

        bool monkFetched = false;
        bool revived = false;
        for (ulong t = 1; t <= 120; t++)
        {
            engine.StepMicroTick(t, in deadInput, ref heroHealth, heroAnatomy, candidates, out Vector3 escortTarget, out int escortSlot);
            if (engine.HealerFetched)
            {
                monkFetched = true;
                // Simulate monk walking toward escortTarget
                if (escortSlot == 1)
                {
                    monkPos = Vector3.Lerp(monkPos, escortTarget, 0.25f);
                    candidates[1] = new OrbRescueCandidate(1, 300UL, OrbCandidateKind.HealerMonk, monkPos, 50.0f, true, true, true, true);
                }
            }
            if (engine.HeroRevivedByMonk)
            {
                revived = true;
                break;
            }
        }

        Assert.True(monkFetched, "Orb must prioritize fetching HealerMonk within 40m.");
        Assert.True(revived, "Fetched monk reaching fallen hero must revive the hero.");
        Assert.False(heroHealth.IsDead);

        // Decapitated hero cannot be revived by Monk
        var decapHealth = PawnHealthSet.CreateFresh();
        var decapAnatomy = new HumanoidCombatAnatomy();
        decapHealth.AmputatePart(PawnBodyPartIndex.Head);
        decapAnatomy.GetPart(PawnBodyPartIndex.Head).IsAmputated = true;
        Assert.False(engine.ApplyMonkRevive(ref decapHealth, decapAnatomy));

        // No monk/friend: living creature within 40m triggers OrbPossessOnDeath
        engine.Reset(4445UL, Vector3.Zero);
        heroHealth.IsDead = true;
        Span<OrbRescueCandidate> slugOnly = stackalloc OrbRescueCandidate[1];
        slugOnly[0] = new OrbRescueCandidate(4, 900UL, OrbCandidateKind.Creature, new Vector3(5.0f, 0.0f, 0.0f), 0.0f, true, true, false, false);

        for (ulong t = 1; t <= 60; t++)
        {
            engine.StepMicroTick(t, in deadInput, ref heroHealth, heroAnatomy, slugOnly, out _, out _);
        }
        Assert.True(engine.TryConsumePossessOnDeath(out int possessSlot, out ulong possessId, out OrbCandidateKind possessKind));
        Assert.Equal(4, possessSlot);
        Assert.Equal(900UL, possessId);
        Assert.Equal(OrbCandidateKind.Creature, possessKind);

        // Candidate > 40m away triggers AwaitingTimelineFastForward
        engine.Reset(4446UL, Vector3.Zero);
        Span<OrbRescueCandidate> outOfRange = stackalloc OrbRescueCandidate[1];
        outOfRange[0] = new OrbRescueCandidate(5, 901UL, OrbCandidateKind.HealerMonk, new Vector3(45.0f, 0.0f, 0.0f), 80.0f, true, true, true, true);
        engine.StepMicroTick(1UL, in deadInput, ref heroHealth, heroAnatomy, outOfRange, out _, out _);
        Assert.True(engine.NoHostWithinLeapRadius);
        Assert.Equal(OrbRescuePhase.AwaitingTimelineFastForward, engine.Phase);
    }

    [Fact]
    public void ReqOrb07_OrbRegenAndRescue_SteadyState_ZeroHeapAllocations()
    {
        var engine = new OrbRegenAndRescueEngine();
        engine.Reset(999UL, Vector3.Zero);
        var health = PawnHealthSet.CreateFresh();
        var anatomy = new HumanoidCombatAnatomy();
        health.InflictDamage(PawnBodyPartIndex.Torso, 10.0f);
        var snap = default(OrbRescueSnapshot);

        Span<OrbRescueCandidate> candidates = stackalloc OrbRescueCandidate[2];
        candidates[0] = new OrbRescueCandidate(0, 10UL, OrbCandidateKind.HealerMonk, new Vector3(15.0f, 0.0f, 0.0f), 20.0f, true, true, true, true);
        candidates[1] = new OrbRescueCandidate(1, 11UL, OrbCandidateKind.Creature, new Vector3(8.0f, 0.0f, 0.0f), 0.0f, true, true, false, false);

        var input = new OrbRescueTickInput
        {
            HeroPosition = Vector3.Zero,
            IsGrounded = true,
            TicksSinceLastStrike = 500,
            HasOrbBond = true
        };

        for (int i = 0; i < 60; i++)
        {
            engine.StepMicroTick((ulong)i, in input, ref health, anatomy, candidates, out _, out _);
            engine.CopySnapshotTo(ref snap, (ulong)i);
        }

        ForceGcBeforeMeasure();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 60; i < 1060; i++)
        {
            engine.StepMicroTick((ulong)i, in input, ref health, anatomy, candidates, out _, out _);
            engine.CopySnapshotTo(ref snap, (ulong)i);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-ORB-08..11: TimelineAndHostLockEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqOrb08_LeapOriginHardLeash_AndCommander25DFastForward_PullsToSkyTimeline()
    {
        var settings = new TimelineAndHostLockSettings(
            leapRadiusM: 40.0f,
            hardLeashM: 60.0f,
            hostlessTimeoutSeconds: 10.0f,
            fastForwardMinHours: 1.0f,
            fastForwardMaxYears: 2000.0f,
            fastForwardTicksPerFrame: 3600.0f,
            hostLockSec: 120.0f,
            hostLockPromptWindowSec: 5.0f,
            soulTrailHistorySamples: 12,
            soulTrailPredictionSeconds: 4.0f,
            forgetRandomRarityBias: 0.25f,
            existingCharCollapseSec: 1.0f);
        var engine = new TimelineAndHostLockEngine(in settings);
        Vector3 origin = new(10.0f, 0.0f, 10.0f);
        engine.Reset(1010UL, origin);

        // Hostless seeking with 0 candidates within 40m enters 2.5D Commander Fast-Forward
        Span<TrackedOrbEntityInput> farEntity = stackalloc TrackedOrbEntityInput[1];
        farEntity[0] = new TrackedOrbEntityInput(50UL, 0, (ushort)CreatureSpeciesId.Dwarf, new Vector3(100.0f, 0.0f, 10.0f), Vector3.Zero, 0.0f, true, true, false);

        var seekingInput = new TimelineAndHostLockTickInput
        {
            OrbPosition = origin + new Vector3(5.0f, 0.0f, 0.0f),
            HasActiveHost = false,
            IsHostlessSeeking = true
        };

        engine.StepMicroTick(1UL, in seekingInput, farEntity);
        Assert.Equal(TimelineControlMode.Commander25DFastForward, engine.Mode);
        Assert.Equal(3600UL, engine.AcceleratedWorldTicksTotal);
        Assert.True(engine.FastForwardElapsedHours > 0.0f);
        Assert.False(engine.SkyTimelinePullTriggered);

        // Exceeding HardLeashM (60m) triggers SkyTimelinePull
        seekingInput.OrbPosition = origin + new Vector3(65.0f, 0.0f, 0.0f);
        engine.StepMicroTick(2UL, in seekingInput, farEntity);
        Assert.True(engine.SkyTimelinePullTriggered);
        Assert.Equal(TimelineControlMode.SkyTimelinePull, engine.Mode);

        // Possessing a new host resets LeapOrigin to host position
        Vector3 newHostPos = new(200.0f, 5.0f, -30.0f);
        engine.OnHostPossessed(51UL, 1, (ushort)CreatureSpeciesId.Human, newHostPos, 3UL);
        Assert.Equal(newHostPos, engine.LeapOrigin);
        Assert.Equal(TimelineControlMode.EmbodiedInWorld, engine.Mode);
    }

    [Fact]
    public void ReqOrb09_HostLockAutoEject_PrimaryHostLockConfirm_AndResurrectionRip()
    {
        var settings = new TimelineAndHostLockSettings(
            leapRadiusM: 40.0f,
            hardLeashM: 60.0f,
            hostlessTimeoutSeconds: 2400.0f,
            fastForwardMinHours: 1.0f,
            fastForwardMaxYears: 2000.0f,
            fastForwardTicksPerFrame: 3600.0f,
            hostLockSec: 5.0f,
            hostLockPromptWindowSec: 2.0f,
            soulTrailHistorySamples: 12,
            soulTrailPredictionSeconds: 4.0f,
            forgetRandomRarityBias: 0.25f,
            existingCharCollapseSec: 1.0f);
        var engine = new TimelineAndHostLockEngine(in settings);
        engine.Reset(2020UL, Vector3.Zero);

        var hostInput = new TimelineAndHostLockTickInput
        {
            OrbPosition = Vector3.Zero,
            ActiveHostPosition = Vector3.Zero,
            ActiveHostEntityId = 777UL,
            ActiveHostSlot = 2,
            ActiveHostSpeciesId = (ushort)CreatureSpeciesId.Dwarf,
            HasActiveHost = true
        };

        // Step 5s (300 ticks) -> StayAsHostPromptPending
        for (ulong t = 1; t <= 301; t++)
        {
            engine.StepMicroTick(t, in hostInput, ReadOnlySpan<TrackedOrbEntityInput>.Empty);
        }
        Assert.Equal(HostLockPhase.StayAsHostPromptPending, engine.HostLockPhase);

        // Ignore prompt for >2s (121 ticks) -> AutoEjected
        for (ulong t = 302; t <= 430; t++)
        {
            engine.StepMicroTick(t, in hostInput, ReadOnlySpan<TrackedOrbEntityInput>.Empty);
        }
        Assert.Equal(HostLockPhase.AutoEjected, engine.HostLockPhase);
        Assert.True(engine.TryConsumeAutoEject(out ulong ejectedId, out int ejectedSlot));
        Assert.Equal(777UL, ejectedId);
        Assert.Equal(2, ejectedSlot);

        // Re-possessing ejected host prompts PrimaryHostLock confirmation
        engine.OnHostPossessed(777UL, 2, (ushort)CreatureSpeciesId.Dwarf, Vector3.Zero, 431UL);
        Assert.Equal(HostLockPhase.PrimaryHostLockConfirmPending, engine.HostLockPhase);
        Assert.True(engine.ConfirmPrimaryHostLock(acceptLock: true));
        Assert.Equal(HostLockPhase.LockedAsPrimaryHost, engine.HostLockPhase);
        Assert.True(engine.IsPrimaryHostLocked);

        // Register a dead reincarnation body, then resurrect it -> immediate ResurrectionRip
        engine.RegisterReincarnationBody(888UL, 5, (ushort)CreatureSpeciesId.Human, new Vector3(30.0f, 0.0f, 0.0f), wasDead: true);
        Span<TrackedOrbEntityInput> revivedSpan = stackalloc TrackedOrbEntityInput[1];
        revivedSpan[0] = new TrackedOrbEntityInput(888UL, 5, (ushort)CreatureSpeciesId.Human, new Vector3(30.0f, 0.0f, 0.0f), Vector3.Zero, 0.0f, isAlive: true, isConscious: true, isPlayerControlled: false);

        engine.StepMicroTick(432UL, in hostInput, revivedSpan);
        Assert.True(engine.TryConsumeResurrectionRip(out ulong ripId, out int ripSlot, out Vector3 ripPos));
        Assert.Equal(888UL, ripId);
        Assert.Equal(5, ripSlot);
        Assert.Equal(new Vector3(30.0f, 0.0f, 0.0f), ripPos);
    }

    [Fact]
    public void ReqOrb10_FirstSoulOrbVisibility_RedToBlueTrail_AndKillAbsorbNewerIncarnation()
    {
        var engine = new TimelineAndHostLockEngine();
        engine.Reset(3030UL, Vector3.Zero);
        var frame = new TimelineAndHostLockSnapshotFrame();

        Span<TrackedOrbEntityInput> entities = stackalloc TrackedOrbEntityInput[2];
        entities[0] = new TrackedOrbEntityInput(1UL, 0, (ushort)CreatureSpeciesId.Dwarf, new Vector3(0.0f, 0.0f, 0.0f), new Vector3(2.0f, 0.0f, 0.0f), 0.0f, true, true, isPlayerControlled: true);
        entities[1] = new TrackedOrbEntityInput(2UL, 1, (ushort)CreatureSpeciesId.Goblin, new Vector3(6.0f, 0.0f, 0.0f), new Vector3(0.0f, 0.0f, 1.5f), 0.0f, true, true, isPlayerControlled: false);

        var tickInput = new TimelineAndHostLockTickInput
        {
            OrbPosition = new Vector3(0.0f, 1.5f, 0.0f),
            ActiveHostPosition = Vector3.Zero,
            ActiveHostEntityId = 1UL,
            ActiveHostSlot = 0,
            ActiveHostSpeciesId = (ushort)CreatureSpeciesId.Dwarf,
            HasActiveHost = true
        };

        engine.RecordKillAbsorbOrb(999UL, (ushort)CreatureSpeciesId.RedLizardApex, new Vector3(4.0f, 0.0f, 0.0f), 10UL);
        Assert.True(engine.TryDequeueKillAbsorbEvent(out KillAbsorbOrbEvent absorbEvt));
        Assert.Equal(2U, absorbEvt.NewerIncarnationIndex);
        Assert.Equal(1, engine.AbsorbedOrbCount);
        Assert.Equal(2U, engine.CurrentSoulGeneration);

        engine.StepMicroTick(12UL, in tickInput, entities);
        engine.CopySnapshotTo(frame, 12UL);

        Assert.True(frame.Data.FirstSoulLoreActive);
        Assert.Equal(2, frame.Data.TrackedOrbCount);
        Assert.True(frame.Orbs[0].IsPlayerFirstSoulOrb);
        Assert.True(frame.Orbs[0].VisibleToPlayer);
        Assert.True(frame.Orbs[0].VisibleToWorldObservers);
        Assert.Equal(2U, frame.Orbs[0].IncarnationIndex);

        Assert.False(frame.Orbs[1].IsPlayerFirstSoulOrb);
        Assert.False(frame.Orbs[1].VisibleToPlayer);
        Assert.False(frame.Orbs[1].VisibleToWorldObservers);

        // Red (past) -> Pinky-Purple (present) -> Blue (future)
        Vector3 red = TimelineAndHostLockEngine.EvaluateRedToBlueTrailColor(0.0f);
        Vector3 pinkPurple = TimelineAndHostLockEngine.EvaluateRedToBlueTrailColor(0.5f);
        Vector3 blue = TimelineAndHostLockEngine.EvaluateRedToBlueTrailColor(1.0f);
        Assert.True(red.X > red.Z);
        Assert.True(pinkPurple.X > 0.7f && pinkPurple.Z > 0.6f);
        Assert.True(blue.Z > blue.X);
        Assert.True(frame.TrailNodes[0].IsActive);
    }

    [Fact]
    public void ReqOrb11_TimelineRespawn_AllThreeModesBehaveCorrectly()
    {
        var settings = new TimelineAndHostLockSettings(
            40.0f, 60.0f, 2400.0f, 1.0f, 2000.0f, 3600.0f,
            2400.0f, 20.0f, 12, 4.0f, forgetRandomRarityBias: 1.0f, existingCharCollapseSec: 0.5f);
        var engine = new TimelineAndHostLockEngine(in settings);
        engine.Reset(4040UL, Vector3.Zero);

        Span<TrackedOrbEntityInput> candidates = stackalloc TrackedOrbEntityInput[1];
        candidates[0] = new TrackedOrbEntityInput(88UL, 0, (ushort)CreatureSpeciesId.HighElf, new Vector3(12.0f, 0.0f, 4.0f), Vector3.Zero, 0.0f, true, true, false);

        // 1. Baby mode
        engine.EnterSkyTimelineScreen();
        engine.SelectTimelineRespawnMode(TimelineRespawnMode.Baby, 1UL, candidates);
        Assert.Equal(TimelineControlMode.AwaitingBirthSlideshow, engine.Mode);
        Assert.Equal(0.0f, engine.RespawnSpawnAgeYears);

        // 2. Existing Character mode: 3rd-person live thought -> Spacebar -> 1st-person blackout/collapse -> RememberEverything
        engine.EnterSkyTimelineScreen();
        engine.SelectTimelineRespawnMode(TimelineRespawnMode.ExistingCharacter, 2UL, candidates);
        Assert.Equal(TimelineControlMode.ExistingCharThirdPersonPreview, engine.Mode);
        Assert.NotEqual(StagedThoughtDefId.None, engine.LivePreviewThought);

        Assert.True(engine.TriggerExistingCharacterSpacebarAwaken());
        Assert.Equal(TimelineControlMode.ExistingCharBlackoutCollapse, engine.Mode);

        var blankInput = new TimelineAndHostLockTickInput();
        for (ulong t = 3; t <= 40; t++)
        {
            engine.StepMicroTick(t, in blankInput, candidates);
        }
        Assert.True(engine.RememberEverythingAwakened);
        Assert.False(engine.MemoriesErased);
        Assert.Equal(TimelineControlMode.EmbodiedInWorld, engine.Mode);

        // 3. Forget Everything mode: erases memories and spawns as random 18-year-old (rare bias = 1.0)
        engine.RecordKillAbsorbOrb(100UL, (ushort)CreatureSpeciesId.Goblin, Vector3.Zero, 41UL);
        Assert.Equal(1, engine.AbsorbedOrbCount);
        engine.EnterSkyTimelineScreen();
        engine.SelectTimelineRespawnMode(TimelineRespawnMode.ForgetEverything, 42UL, candidates);
        Assert.Equal(TimelineControlMode.ForgetEverythingAwakened, engine.Mode);
        Assert.True(engine.MemoriesErased);
        Assert.Equal(0, engine.AbsorbedOrbCount);
        Assert.Equal(1U, engine.CurrentSoulGeneration);
        Assert.Equal(18.0f, engine.RespawnSpawnAgeYears);
        Assert.NotEqual(CreatureSpeciesId.None, engine.ForgetRespawnSpecies);
    }

    [Fact]
    public void ReqOrb08To11_TimelineAndHostLock_SteadyState_ZeroHeapAllocations()
    {
        var engine = new TimelineAndHostLockEngine();
        engine.Reset(5050UL, Vector3.Zero);
        var frame = new TimelineAndHostLockSnapshotFrame();

        Span<TrackedOrbEntityInput> entities = stackalloc TrackedOrbEntityInput[2];
        entities[0] = new TrackedOrbEntityInput(1UL, 0, (ushort)CreatureSpeciesId.Dwarf, Vector3.Zero, Vector3.UnitX, 0.0f, true, true, true);
        entities[1] = new TrackedOrbEntityInput(2UL, 1, (ushort)CreatureSpeciesId.Goblin, new Vector3(10.0f, 0.0f, 0.0f), Vector3.UnitZ, 0.0f, true, true, false);

        var input = new TimelineAndHostLockTickInput
        {
            OrbPosition = Vector3.Zero,
            ActiveHostPosition = Vector3.Zero,
            ActiveHostEntityId = 1UL,
            ActiveHostSlot = 0,
            ActiveHostSpeciesId = (ushort)CreatureSpeciesId.Dwarf,
            HasActiveHost = true
        };

        for (int i = 0; i < 60; i++)
        {
            engine.StepMicroTick((ulong)i, in input, entities);
            engine.CopySnapshotTo(frame, (ulong)i);
        }

        ForceGcBeforeMeasure();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 60; i < 1060; i++)
        {
            engine.StepMicroTick((ulong)i, in input, entities);
            engine.CopySnapshotTo(frame, (ulong)i);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-ORB-12: CreatureCodexEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqOrb12_CreatureCodex_SequentialIdsImmutable_KillAbsorbs_30DiscoveriesUnlockRedeemBecame()
    {
        var codex = new CreatureCodexEngine();
        var settings = CreatureCodexSettings.Default; // CodexRedeemMin = 30
        Assert.Equal(30, settings.CodexRedeemMin);

        // Verify canonical IDs and strict append-at-end behavior
        Assert.True(codex.TryGetEntryBySpecies(CreatureSpeciesId.Dwarf, out CreatureCodexEntry dwarfEntry));
        Assert.Equal((ushort)1, dwarfEntry.SequentialCodexId);
        int initialCount = codex.TotalRegisteredCount;

        ushort customId1 = codex.AppendNewSpecies(90001U, CodexBecamePathMask.All, 1.0f, 1UL);
        ushort customId2 = codex.AppendNewSpecies(90002U, CodexBecamePathMask.All, 1.0f, 2UL);
        Assert.Equal((ushort)(initialCount + 1), customId1);
        Assert.Equal((ushort)(initialCount + 2), customId2);
        Assert.True(codex.TryGetEntryBySpecies(CreatureSpeciesId.Dwarf, out CreatureCodexEntry dwarfAfter));
        Assert.Equal((ushort)1, dwarfAfter.SequentialCodexId);

        // Killing unlocks absorbed (not became)
        Assert.True(codex.RecordKillAbsorbed(CreatureSpeciesId.Goblin, 10UL));
        Assert.True(codex.TryGetEntryBySpecies(CreatureSpeciesId.Goblin, out CreatureCodexEntry goblinEntry));
        Assert.True(goblinEntry.Discovered);
        Assert.True(goblinEntry.Absorbed);
        Assert.False(goblinEntry.Became);

        // Earn all 3 became conditions on 3 distinct species before reaching 30 discoveries
        Assert.True(codex.RecordLifecycleOrOffspring(CreatureSpeciesId.Batfly, 1.0f, spawnedOffspring: true, in settings, 11UL));
        Assert.True(codex.RecordPossessionLockIn(CreatureSpeciesId.Dwarf, 12UL));
        Assert.True(codex.RecordEmpathyInteraction(CreatureSpeciesId.GreenLizard, 1.0f, in settings, 13UL));

        // Redeem MUST remain locked under 30 discoveries
        Assert.False(codex.IsRedeemUnlocked(in settings));
        Assert.False(codex.TryRedeemBecame(dwarfEntry.SequentialCodexId, in settings, 14UL));

        // Discover remaining canonical species + appended species until DiscoveredCount >= 30
        for (int s = 1; s <= initialCount; s++)
        {
            codex.TryGetEntry((ushort)s, out CreatureCodexEntry e);
            codex.RecordDiscovery(e.SpeciesId, (ulong)(20 + s));
        }
        uint extraCode = 90001U;
        while (codex.DiscoveredCount < 30)
        {
            codex.RecordCustomDiscovery(extraCode++, 100UL);
        }

        Assert.True(codex.IsRedeemUnlocked(in settings));
        int redeemed = codex.TryRedeemAllEligible(in settings, 200UL);
        Assert.Equal(3, redeemed);

        Assert.True(codex.TryGetEntryBySpecies(CreatureSpeciesId.Batfly, out CreatureCodexEntry batflyAfter));
        Assert.True(codex.TryGetEntryBySpecies(CreatureSpeciesId.Dwarf, out CreatureCodexEntry dwarfRedeemed));
        Assert.True(codex.TryGetEntryBySpecies(CreatureSpeciesId.GreenLizard, out CreatureCodexEntry lizardRedeemed));
        Assert.True(batflyAfter.Became);
        Assert.True(dwarfRedeemed.Became);
        Assert.True(lizardRedeemed.Became);
    }

    [Fact]
    public void ReqOrb12_CreatureCodex_SteadyState_ZeroHeapAllocations()
    {
        var codex = new CreatureCodexEngine();
        var settings = CreatureCodexSettings.Default;
        var snap = default(CreatureCodexSnapshot);

        for (int i = 0; i < 40; i++)
        {
            codex.RecordEmpathyInteraction(CreatureSpeciesId.GreenLizard, 0.1f, in settings, (ulong)i);
            codex.CopySnapshotTo(ref snap, in settings, (ulong)i);
        }

        ForceGcBeforeMeasure();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 40; i < 1040; i++)
        {
            codex.RecordEmpathyInteraction(CreatureSpeciesId.GreenLizard, 0.01f, in settings, (ulong)i);
            codex.CopySnapshotTo(ref snap, in settings, (ulong)i);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-ORB-13: ConspiracyDirectorEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqOrb13_ConspiracyDirector_DormantFor2HoursPostBond_ThenInjectsEscalatingSecretHostileGoals()
    {
        var director = new ConspiracyDirectorEngine();
        director.Reset(7070UL);

        // Verify WorldConfig default is 7200s (2 hours)
        var defaultSettings = ConspiracyDirectorSettings.FromWorld(WorldConfig.Default);
        Assert.Equal(7200.0f, defaultSettings.ConspiracyDelaySec, 3);

        // Use shortened delay for fast deterministic test, plus verify 7200s gating explicitly
        Span<ConspiracyNpcCandidate> npcs = stackalloc ConspiracyNpcCandidate[2];
        npcs[0] = new ConspiracyNpcCandidate(0, 1001UL, CreatureSpeciesId.Goblin, isAlive: true, isRaiderOrGoblin: true, isSettlementOrCastleNpc: false, opinionOfHero: -40.0f, paranoia01: 0.6f);
        npcs[1] = new ConspiracyNpcCandidate(1, 1002UL, CreatureSpeciesId.Human, isAlive: true, isRaiderOrGoblin: false, isSettlementOrCastleNpc: true, opinionOfHero: -20.0f, paranoia01: 0.4f);

        // Dormant while unbonded
        Assert.False(director.StepMicroTick(1UL, isOrbBonded: false, hostAlive: true, in defaultSettings, npcs, out _));

        // Bond at tick 10: must remain dormant prior to 7200s (432,000 ticks)
        director.NotifyOrbBonded(10UL, in defaultSettings);
        for (ulong t = 11; t <= 1000; t++)
        {
            Assert.False(director.StepMicroTick(t, isOrbBonded: true, hostAlive: true, in defaultSettings, npcs, out _));
        }

        // Now test active injection + compounding escalation after delay elapses (using 2s delay setting)
        director.Reset(7071UL);
        var fastSettings = new ConspiracyDirectorSettings(
            conspiracyDelaySec: 2.0f,
            escalationDoublingHours: 0.25f,
            baseInjectionIntervalTicks: 60,
            minInjectionIntervalTicks: 60,
            baseThreatBudget: 100.0f,
            maxEscalationMultiplier: 24.0f);

        director.NotifyOrbBonded(0UL, in fastSettings);
        int injectionsSeen = 0;
        float firstEscalation = 0.0f;
        float lastEscalation = 0.0f;

        // Run ~20 minutes of post-bond ticks (72,000 ticks) so activeHours grows and compounds escalation
        for (ulong t = 1; t <= 72000; t++)
        {
            if (director.StepMicroTick(t, isOrbBonded: true, hostAlive: true, in fastSettings, npcs, out HostileGoalInjection inj))
            {
                injectionsSeen++;
                Assert.True(inj.IsSecretFromPlayer);
                Assert.NotEqual(ConspiracyGoalKind.None, inj.GoalKind);
                if (injectionsSeen == 1) firstEscalation = inj.EscalationMultiplier;
                lastEscalation = inj.EscalationMultiplier;
            }
        }

        Assert.True(injectionsSeen >= 2);
        Assert.True(lastEscalation > firstEscalation, $"Escalation must compound over survival time (first={firstEscalation:F3}, last={lastEscalation:F3}).");
    }

    [Fact]
    public void ReqOrb13_ConspiracyDirector_SteadyState_ZeroHeapAllocations()
    {
        var director = new ConspiracyDirectorEngine();
        director.Reset(8080UL);
        var settings = new ConspiracyDirectorSettings(conspiracyDelaySec: 1.0f, baseInjectionIntervalTicks: 60, minInjectionIntervalTicks: 60);
        director.NotifyOrbBonded(0UL, in settings);
        var snap = default(ConspiracyDirectorSnapshot);

        Span<ConspiracyNpcCandidate> npcs = stackalloc ConspiracyNpcCandidate[2];
        npcs[0] = new ConspiracyNpcCandidate(0, 1UL, CreatureSpeciesId.Goblin, true, true, false, -10.0f);
        npcs[1] = new ConspiracyNpcCandidate(1, 2UL, CreatureSpeciesId.Dwarf, true, false, true, 10.0f);

        for (int i = 1; i <= 120; i++)
        {
            director.StepMicroTick((ulong)i, true, true, in settings, npcs, out _);
            while (director.TryDequeueHostileGoalInjection(out _)) { }
            director.CopySnapshotTo(ref snap, in settings, (ulong)i);
        }

        ForceGcBeforeMeasure();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 121; i <= 1120; i++)
        {
            director.StepMicroTick((ulong)i, true, true, in settings, npcs, out _);
            while (director.TryDequeueHostileGoalInjection(out _)) { }
            director.CopySnapshotTo(ref snap, in settings, (ulong)i);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    // -------------------------------------------------------------------------
    // REQ-ORB-14: BiologicalImperativeTraceEngine
    // -------------------------------------------------------------------------

    [Fact]
    public void ReqOrb14_BiologicalImperativeTrace_ResolvesAllActionsToCoreCausesAndPreservesOneWayBoundary()
    {
        var engine = new BiologicalImperativeTraceEngine();
        engine.Reset();
        Assert.True(engine.SimulationStateImmutableByJustification);

        var neutralBrain = new BrainBubbleState { DominantWant = BrainWantKind.None };
        var cleanAlch = PawnAlchemicalState.CreateClean();

        // 1. Fire hazard bucket mitigation
        NpcActionKind fireAction = BiologicalImperativeTraceEngine.MapJobToActionKind(
            PawnJobKind.HaulToStockpile, fireHazardActive: true, in cleanAlch, ConspiracyGoalKind.None);
        Assert.Equal(NpcActionKind.TakeBucketDuringFire, fireAction);

        ulong fireTraceId = engine.RecordActionTrace(
            entityId: 501UL,
            actionTick: 100UL,
            fireAction,
            in neutralBrain,
            in cleanAlch,
            PawnJobKind.HaulToStockpile,
            ConspiracyGoalKind.None,
            fireHazardActive: true);

        Assert.True(engine.TryGetTraceById(fireTraceId, out GoalToJustificationRequest fireReq));
        Assert.Equal(BiologicalImperativeKind.HazardMitigation, fireReq.Imperative);
        Assert.True(fireReq.FireHazardActive);

        // 2. Addiction withdrawal drive
        var addictedAlch = PawnAlchemicalState.CreateClean();
        addictedAlch.IsAddicted = true;
        addictedAlch.AddictionSeverity = 0.80f;
        addictedAlch.WithdrawalProgress = 0.65f;
        NpcActionKind addictAction = BiologicalImperativeTraceEngine.MapJobToActionKind(
            PawnJobKind.Idle, fireHazardActive: false, in addictedAlch, ConspiracyGoalKind.None);
        Assert.Equal(NpcActionKind.IngestAddictiveSubstance, addictAction);

        ulong addictTraceId = engine.RecordActionTrace(
            entityId: 502UL,
            actionTick: 101UL,
            addictAction,
            in neutralBrain,
            in addictedAlch,
            PawnJobKind.Idle);

        Assert.True(engine.TryGetLatestTraceForEntity(502UL, out GoalToJustificationRequest addictReq));
        Assert.Equal(BiologicalImperativeKind.WithdrawalRelief, addictReq.Imperative);
        Assert.True(addictReq.IsAddictionDriven);
        Assert.Equal(1UL, engine.AddictionDrivenCount);

        // 3. Conspiracy directive
        ulong conspiracyTraceId = engine.RecordActionTrace(
            entityId: 503UL,
            actionTick: 102UL,
            NpcActionKind.PoisonCastleSupply,
            in neutralBrain,
            in cleanAlch,
            PawnJobKind.HaulToStockpile,
            ConspiracyGoalKind.CastlePoisoning);

        Assert.True(engine.TryGetTraceById(conspiracyTraceId, out GoalToJustificationRequest conspReq));
        Assert.Equal(BiologicalImperativeKind.ConspiracyDirective, conspReq.Imperative);
        Assert.True(conspReq.IsConspiracyDriven);
        Assert.Equal(1UL, engine.ConspiracyDrivenCount);

        // 4. Marking post-hoc utterance recorded never alters the Core imperative or drive intensity
        Assert.True(engine.MarkPostHocUtteranceRecorded(addictTraceId));
        Assert.True(engine.TryGetTraceById(addictTraceId, out GoalToJustificationRequest afterUtterance));
        Assert.Equal(addictReq.Imperative, afterUtterance.Imperative);
        Assert.Equal(addictReq.DriveIntensity01, afterUtterance.DriveIntensity01);
        Assert.Equal(addictReq.ActionKind, afterUtterance.ActionKind);
    }

    [Fact]
    public void ReqOrb14_BiologicalImperativeTrace_SteadyState_ZeroHeapAllocations()
    {
        var engine = new BiologicalImperativeTraceEngine();
        engine.Reset();
        var brain = new BrainBubbleState { DominantWant = BrainWantKind.Eat, WantEat01 = 0.8f };
        var alch = PawnAlchemicalState.CreateClean();
        var snap = default(BiologicalImperativeTraceSnapshot);

        for (int i = 0; i < 60; i++)
        {
            ulong id = engine.RecordActionTrace(10UL, (ulong)i, NpcActionKind.EatMeal, in brain, in alch, PawnJobKind.SeekFood);
            engine.TryGetLatestTraceForEntity(10UL, out _);
            engine.MarkPostHocUtteranceRecorded(id);
            engine.CopySnapshotTo(ref snap, (ulong)i);
        }

        ForceGcBeforeMeasure();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 60; i < 1060; i++)
        {
            ulong id = engine.RecordActionTrace(10UL, (ulong)i, NpcActionKind.EatMeal, in brain, in alch, PawnJobKind.SeekFood);
            engine.TryGetLatestTraceForEntity(10UL, out _);
            engine.MarkPostHocUtteranceRecorded(id);
            engine.CopySnapshotTo(ref snap, (ulong)i);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }
}
