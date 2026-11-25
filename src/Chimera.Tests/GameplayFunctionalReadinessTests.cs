using System;
using System.Numerics;
using Chimera.Core.Director;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Micro.Combat;
using Xunit;

namespace Chimera.Tests;

public class GameplayFunctionalReadinessTests
{
    [Fact]
    public void NarratorGuard_Enforces10MinuteCooldown_PerThemeAndText()
    {
        var guard = new NarratorDeduplicationAndSensoryGuard();
        string theme = "SubterraneanTremor";
        string text = "Support beams groan under immense shear stress.";
        ulong initialTick = 1000UL;

        // 1. First statement is off cooldown
        Assert.True(guard.IsOffCooldown(theme, text, initialTick));
        guard.RecordSpoken(theme, text, initialTick);

        // 2. 5 minutes later (18,000 micro-ticks) -> MUST BE SUPPRESSED
        ulong fiveMinutesLater = initialTick + 18000UL;
        Assert.False(guard.IsOffCooldown(theme, text, fiveMinutesLater));

        // 3. 9.5 minutes later (34,200 micro-ticks) -> MUST BE SUPPRESSED
        ulong nineHalfMinutesLater = initialTick + 34200UL;
        Assert.False(guard.IsOffCooldown(theme, text, nineHalfMinutesLater));

        // 4. Exactly 10 minutes later (initialTick + 36,000 micro-ticks) -> NOW ALLOWED
        ulong tenMinutesLater = initialTick + NarratorDeduplicationAndSensoryGuard.MinimumCooldownMicroTicks;
        Assert.True(guard.IsOffCooldown(theme, text, tenMinutesLater));
    }

    [Fact]
    public void NarratorGuard_ValidatesSensoryGrounding_RejectsDisembodiedOmniscientText()
    {
        var guard = new NarratorDeduplicationAndSensoryGuard();

        // Hero is indoors underground in dry air
        var indoorSensory = new CharacterSensoryPerception(
            healthFraction: 1.0f,
            staminaFraction: 1.0f,
            temperatureKelvin: 293.15f,
            isShivering: false,
            isOverheating: false,
            isSubmerged: false,
            waterHeadMeters: 0.0f,
            isBleeding: false,
            sufferedRecentImpact: false,
            isUnderground: true,
            cavernDepthMeters: 25.0f,
            skyVisible: false,
            rainHittingAvatar: false,
            targetedBlockMaterial: "Granite",
            visibleCreatureSpecies: "",
            nearestThreatDistanceMeters: 999.0f,
            inCombatEngagement: false
        );

        // A surface rainstorm theme must be REJECTED because rain is not hitting the avatar and sky is not visible!
        bool rainAccepted = guard.ValidateSensoryGrounding("SurfaceRain", in indoorSensory, out _);
        Assert.False(rainAccepted);

        // But deep cavern granite pressure IS accepted because hero is 25m underground!
        bool depthAccepted = guard.ValidateSensoryGrounding("GranitePressure", in indoorSensory, out string depthDesc);
        Assert.True(depthAccepted);
        Assert.Contains("granite looms", depthDesc, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NarratorGuard_SomaticSubmersionAndBleeding_TriggerSensoryNarration()
    {
        var guard = new NarratorDeduplicationAndSensoryGuard();

        var drowningSensory = new CharacterSensoryPerception(
            healthFraction: 0.6f,
            staminaFraction: 0.3f,
            temperatureKelvin: 280.0f,
            isShivering: true,
            isOverheating: false,
            isSubmerged: true,
            waterHeadMeters: 3.5f,
            isBleeding: true,
            sufferedRecentImpact: true,
            isUnderground: true,
            cavernDepthMeters: 10.0f,
            skyVisible: false,
            rainHittingAvatar: false,
            targetedBlockMaterial: "Water",
            visibleCreatureSpecies: "",
            nearestThreatDistanceMeters: 999.0f,
            inCombatEngagement: false
        );

        Assert.True(guard.ValidateSensoryGrounding("Submersion", in drowningSensory, out string subDesc));
        Assert.Contains("3.5m", subDesc);

        Assert.True(guard.ValidateSensoryGrounding("CombatWound", in drowningSensory, out string bleedDesc));
        Assert.Contains("arterial blood", bleedDesc, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DynamicTrackConnection_ResolvesInclineSlopes_WhenNeighborIsElevated()
    {
        // Setup a terrain mock where rail at (0,0,0) has an elevated rail at (+1, +1, 0)
        bool HasTrackMock(int x, int y, int z)
        {
            if (x == 0 && y == 0 && z == 0) return true;
            if (x == 1 && y == 1 && z == 0) return true; // 1 block East and 1 block up
            if (x == -1 && y == 0 && z == 0) return true; // flat to West
            return false;
        }

        DfTrackType resolved = DynamicTrackConnectionEngine.ResolveTrackTypeAt(0, 0, 0, HasTrackMock);

        // Because East neighbor is 1 block higher, track at (0,0,0) must slope DOWN towards West
        Assert.Equal(DfTrackType.SlopeDownWest, resolved);
    }

    [Fact]
    public void DynamicTrackConnection_CalculatesSmoothElevationY_AlongSlopeRamp()
    {
        // Test SlopeDownNorth (elevation rises towards South Z=1.0)
        float baseY = 60.0f;
        float yAtNorth = DynamicTrackConnectionEngine.CalculateCartElevationOnTrack(
            DfTrackType.SlopeDownNorth, baseY, relX: 0.5f, relZ: 0.0f, out Vector3 normalNorth);
        float yAtMid = DynamicTrackConnectionEngine.CalculateCartElevationOnTrack(
            DfTrackType.SlopeDownNorth, baseY, relX: 0.5f, relZ: 0.5f, out _);
        float yAtSouth = DynamicTrackConnectionEngine.CalculateCartElevationOnTrack(
            DfTrackType.SlopeDownNorth, baseY, relX: 0.5f, relZ: 1.0f, out Vector3 normalSouth);

        Assert.Equal(60.0f, yAtNorth, 2);
        Assert.Equal(60.5f, yAtMid, 2);
        Assert.Equal(61.0f, yAtSouth, 2);
        Assert.True(normalNorth.Y > 0.6f);
    }

    [Fact]
    public void ColonistCombat_ArmorDeflectsTroglodyteClaws_ZeroPenetration()
    {
        // Troglodyte strikes colonist wearing Bronze Cuirass
        var outcome = ColonistTacticalCombatEngine.ResolveTroglodyteClawStrike(
            isWearingArmor: true,
            isBracingWithShield: false,
            strikingAngleRelativeYaw: 0.0f);

        Assert.True(outcome.IsDeflected);
        Assert.False(outcome.IsPenetrated);
        Assert.False(outcome.BoneFractured);
        Assert.Equal(0.0f, outcome.BleedRateAdded);
        Assert.True(outcome.AppliedShearStressKpa < outcome.DefenseYieldKpa);
    }

    [Fact]
    public void ColonistCombat_UnarmoredFleshSuffersPenetrationAndBleeding()
    {
        // Troglodyte strikes unarmored target
        var outcome = ColonistTacticalCombatEngine.ResolveTroglodyteClawStrike(
            isWearingArmor: false,
            isBracingWithShield: false,
            strikingAngleRelativeYaw: 0.0f);

        Assert.False(outcome.IsDeflected);
        Assert.True(outcome.IsPenetrated);
        Assert.True(outcome.BleedRateAdded > 1.0f);
        Assert.True(outcome.HealthDamageDealt > 10.0f);
    }

    [Fact]
    public void ColonistCombat_BattleaxePenetratesTroglodyteScaledHide()
    {
        // Colonist strikes with 2.4kg Steel Battleaxe at 10.5 m/s, Sharpness 0.95
        var outcome = ColonistTacticalCombatEngine.ResolveColonistMeleeStrike(
            weaponMassKg: 2.4f,
            weaponVelocityMps: 10.5f,
            weaponSharpness: 0.95f,
            contactAreaMm2: 15.0f);

        Assert.False(outcome.IsDeflected);
        Assert.True(outcome.IsPenetrated);
        Assert.True(outcome.HealthDamageDealt > 50.0f);
        Assert.True(outcome.AppliedShearStressKpa > outcome.DefenseYieldKpa);
    }
}
