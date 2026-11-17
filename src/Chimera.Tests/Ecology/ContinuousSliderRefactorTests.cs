using System;
using System.Numerics;
using Chimera.Core.Ecology.Combat;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Staging.RimWorldPsychology.Spatial;
using Xunit;

namespace Chimera.Tests.Ecology;

public class ContinuousSliderRefactorTests
{
    [Fact]
    public void LizardGraspKineticEngine_MuscleFatigue_AccumulatesOnBiteAndDecaysContinuously()
    {
        var engine = new LizardGraspKineticEngine
        {
            MaxTongueReach = 8.0f,
            TensileStrength = 500.0f
        };

        Assert.Equal(0.0f, engine.MuscleFatigueSlider);

        Vector3 mouthPos = new Vector3(0, 1.5f, 0);
        Vector3 preyPos = new Vector3(0, 1.5f, 3.0f);
        Vector3 preyVel = Vector3.Zero;
        float preyMass = 5.0f;

        // Shoot and latch
        Assert.True(engine.TryShootTongue(mouthPos, preyPos, targetEntityId: 42UL, currentTick: 0));

        bool bit = false;
        float damageFresh = 0.0f;

        for (ulong tick = 1; tick <= 50; tick++)
        {
            engine.StepTongueTick(tick, mouthPos, ref preyPos, ref preyVel, preyMass, volume: null, out bit, out damageFresh);
            if (bit) break;
        }

        Assert.True(bit);
        Assert.True(damageFresh > 0.0f);
        Assert.True(engine.MuscleFatigueSlider >= 0.5f, $"Expected fatigue >= 0.5f, got {engine.MuscleFatigueSlider}");

        // Set high fatigue manually and test bite attenuation
        engine.MuscleFatigueSlider = 0.90f;
        float fatigueAtten = MathF.Max(0.15f, 1.0f - engine.MuscleFatigueSlider);
        float damageFatigued = 0.40f * engine.BiteDamageMultiplier * fatigueAtten;
        Assert.True(damageFatigued < damageFresh);

        // Step 40 ticks with no latch: fatigue recovers at 0.015/tick
        float initialFatigue = engine.MuscleFatigueSlider;
        for (ulong tick = 51; tick <= 90; tick++)
        {
            engine.StepTongueTick(tick, mouthPos, ref preyPos, ref preyVel, preyMass, volume: null, out _, out _);
        }

        Assert.True(engine.MuscleFatigueSlider < initialFatigue);
    }

    [Fact]
    public void CyanLizardJetImpulseEngine_ChamberPressure_BuildsDuringCharge_ExpendsOnLeap_ReaccumulatesInCooldown()
    {
        var jet = new CyanLizardJetImpulseEngine { LeapSpeed = 16.0f };
        Assert.Equal(CyanLizardJetImpulseEngine.MaxChamberPressure, jet.ChamberPressure);

        Vector3 startPos = new Vector3(0, 1.0f, 0);
        Vector3 targetPos = new Vector3(0, 4.0f, 8.0f);

        Assert.True(jet.TryInitiateLeap(startPos, targetPos, currentTick: 0));
        Vector3 vel = Vector3.Zero;

        // Step charging for 14 ticks
        for (ulong tick = 1; tick < 15; tick++)
        {
            jet.StepJetTick(tick, ref vel, isGrounded: true, out _);
        }

        // Tick 15: Explosive impulse release
        bool launched = jet.StepJetTick(15, ref vel, isGrounded: false, out Vector3 impulse);
        Assert.True(launched);
        Assert.True(impulse.Length() >= 15.0f);

        // Pressure should be expended
        Assert.True(jet.ChamberPressure < CyanLizardJetImpulseEngine.MaxChamberPressure);

        // Land at tick 25 to enter cooldown
        for (ulong tick = 16; tick <= 25; tick++)
        {
            jet.StepJetTick(tick, ref vel, isGrounded: tick == 25, out _);
        }
        Assert.Equal(JetLeapState.Cooldown, jet.State);

        // Cooldown ticks re-accumulate chamber pressure
        float pressureBefore = jet.ChamberPressure;
        for (ulong tick = 26; tick <= 60; tick++)
        {
            jet.StepJetTick(tick, ref vel, isGrounded: true, out _);
        }
        Assert.True(jet.ChamberPressure > pressureBefore, "Chamber pressure should continuously re-accumulate in cooldown");
    }

    [Fact]
    public void SubterraneanPsychologyEngine_CircadianMelatonin_AccumulatesInDarkAndDecaysUnderSky()
    {
        var profile = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Human);
        Assert.Equal(0.0f, profile.CircadianMelatoninLevel);

        var darkScan = new EnclosureVoxelScan
        {
            HasSkyAccess = false,
            HasOverheadSolid = true,
            HeadroomY = 8.0f,
            ClearanceWest = 8.0f,
            ClearanceEast = 8.0f,
            ClearanceSouth = 8.0f,
            ClearanceNorth = 8.0f,
            SpanX = 17,
            SpanZ = 17,
            HorizontalArea = 289
        };

        // Advance 600 ticks in dark cavern
        SubterraneanPsychologyEngine.UpdatePsychology(in darkScan, ref profile, tickDelta: 600);
        Assert.True(profile.CircadianMelatoninLevel > 0.0f, "Melatonin should accumulate in underground darkness");
        Assert.True(profile.CircadianMelatoninLevel <= 1.0f);

        float darkMelatonin = profile.CircadianMelatoninLevel;

        var skyScan = new EnclosureVoxelScan
        {
            HasSkyAccess = true,
            HasOverheadSolid = false,
            HeadroomY = 256.0f,
            ClearanceWest = 32.0f,
            ClearanceEast = 32.0f,
            ClearanceSouth = 32.0f,
            ClearanceNorth = 32.0f,
            SpanX = 65,
            SpanZ = 65,
            HorizontalArea = 4225
        };

        // Advance 200 ticks under open sky
        SubterraneanPsychologyEngine.UpdatePsychology(in skyScan, ref profile, tickDelta: 200);
        Assert.True(profile.CircadianMelatoninLevel < darkMelatonin, "Melatonin should decay continuously under open sky photons");
    }
}
