using System;
using System.IO;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Independent Milestone 2 verification suite (Invariant VI):
/// - <see cref="PhysicalSpellEngine"/> radial-gravity ballistics, swept voxel collision, and 0-byte steady-state stepping.
/// - <see cref="SuperJumpBuffEngine"/> / <see cref="SpellCastKind.AetherVault"/> 60s duration, charge suppression,
///   flat (+Y) and radial (inward) skyward launch, fall-damage immunity, and safe descent damping.
/// - Architectural wiring checks across MainWorld partials and ArcaneHotbarController.
/// </summary>
public sealed class HollowEarthMagicAndSuperJumpTests
{
    private sealed class RadialShellVolume : IVoxelVolume
    {
        private readonly Vector3 _center;
        private readonly float _shellInnerRadius;

        public RadialShellVolume(Vector3 center, float shellInnerRadius)
        {
            _center = center;
            _shellInnerRadius = shellInnerRadius;
        }

        public Voxel GetVoxel(int x, int y, int z)
        {
            Vector3 p = new(x + 0.5f, y + 0.5f, z + 0.5f);
            float dist = Vector3.Distance(p, _center);
            return dist >= _shellInnerRadius
                ? new Voxel(MaterialId.RockLimestone)
                : Voxel.Air;
        }
    }

    private static string FindRepoRoot()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8; i++)
        {
            if (File.Exists(Path.Combine(dir, "Chimera.sln")))
            {
                return dir;
            }

            DirectoryInfo? parent = Directory.GetParent(dir);
            if (parent == null)
            {
                break;
            }

            dir = parent.FullName;
        }

        throw new DirectoryNotFoundException("Could not locate Chimera.sln from test base directory.");
    }

    [Fact]
    public void PhysicalSpellEngine_RadialGravity_AcceleratesOutwardTowardOuterShell()
    {
        Vector3 radialCenter = new(120.0f, -40.0f, 80.0f);
        ReadOnlySpan<Vector3> radialDirs =
        [
            Vector3.UnitX,
            -Vector3.UnitY,
            Vector3.Normalize(new Vector3(1.0f, 1.0f, -1.0f))
        ];

        const float dt = 1.0f / 60.0f;

        for (int d = 0; d < radialDirs.Length; d++)
        {
            Vector3 radialDir = radialDirs[d];
            Vector3 tangentAim = MathF.Abs(radialDir.Y) < 0.9f
                ? Vector3.Normalize(Vector3.Cross(radialDir, Vector3.UnitY))
                : Vector3.Normalize(Vector3.Cross(radialDir, Vector3.UnitX));

            var engine = new PhysicalSpellEngine();
            Vector3 origin = radialCenter + radialDir * 50.0f;
            Assert.True(engine.CastSpell(SpellCastKind.PyreBolt, origin, tangentAim));

            Vector3 initialVel = engine.Projectiles[0].VelocityMs;
            float initialRadialSpeed = Vector3.Dot(initialVel, radialDir);

            // Step without solid hits so pure radial ballistic acceleration is measured.
            for (int step = 0; step < 30; step++)
            {
                int detonated = engine.Step(dt, (IVoxelVolume?)null, cpuField: null, useRadialGravity: true, radialCenter: radialCenter);
                Assert.Equal(0, detonated);
            }

            ActiveSpellProjectile proj = engine.Projectiles[0];
            Assert.True(proj.IsActive);
            Assert.True(float.IsFinite(proj.Position.X) && float.IsFinite(proj.Position.Y) && float.IsFinite(proj.Position.Z));
            Assert.True(float.IsFinite(proj.VelocityMs.X) && float.IsFinite(proj.VelocityMs.Y) && float.IsFinite(proj.VelocityMs.Z));

            Vector3 outwardDir = Vector3.Normalize(proj.Position - radialCenter);
            float finalRadialSpeed = Vector3.Dot(proj.VelocityMs, outwardDir);
            Assert.True(
                finalRadialSpeed > initialRadialSpeed + 0.5f,
                $"Expected outward radial velocity gain for dir {radialDir}, initial={initialRadialSpeed:F3}, final={finalRadialSpeed:F3}");

            // Outward radius from radialCenter must increase under outward shell gravity.
            float initialRadius = Vector3.Distance(origin + tangentAim * 0.65f, radialCenter);
            float finalRadius = Vector3.Distance(proj.Position, radialCenter);
            Assert.True(finalRadius > initialRadius, $"Expected outward radial displacement: {initialRadius:F3} -> {finalRadius:F3}");
        }
    }

    [Fact]
    public void PhysicalSpellEngine_RadialGravity_AtExactRadialCenter_RemainsFinite()
    {
        Vector3 radialCenter = new(10.0f, 20.0f, 30.0f);
        var engine = new PhysicalSpellEngine();
        Assert.True(engine.CastSpell(SpellCastKind.ConcussiveOrb, radialCenter, Vector3.Zero));

        // Force position to exact radialCenter to exercise zero-distance fallback guard.
        int detonated = engine.Step(1.0f / 60.0f, (IVoxelVolume?)null, useRadialGravity: true, radialCenter: radialCenter);
        Assert.Equal(0, detonated);
        ActiveSpellProjectile proj = engine.Projectiles[0];
        Assert.True(float.IsFinite(proj.Position.X) && float.IsFinite(proj.Position.Y) && float.IsFinite(proj.Position.Z));
        Assert.True(float.IsFinite(proj.VelocityMs.X) && float.IsFinite(proj.VelocityMs.Y) && float.IsFinite(proj.VelocityMs.Z));
    }

    [Fact]
    public void PhysicalSpellEngine_RadialGravity_CollidesWithOuterShellVoxels_AndEmitsImpact()
    {
        Vector3 radialCenter = new(0.0f, 0.0f, 0.0f);
        const float shellInnerRadius = 24.0f;
        var shellVolume = new RadialShellVolume(radialCenter, shellInnerRadius);

        var engine = new PhysicalSpellEngine();
        Vector3 origin = new(18.0f, 0.0f, 0.0f);
        Vector3 aimOutward = Vector3.UnitX;

        Assert.True(engine.CastSpell(SpellCastKind.ConcussiveOrb, origin, aimOutward));

        int totalDetonations = 0;
        for (int tick = 0; tick < 60; tick++)
        {
            totalDetonations += engine.Step(1.0f / 60.0f, shellVolume, cpuField: null, useRadialGravity: true, radialCenter: radialCenter);
            if (totalDetonations > 0)
            {
                break;
            }
        }

        Assert.Equal(1, totalDetonations);
        Assert.False(engine.Projectiles[0].IsActive);
        Assert.True(engine.TryDequeueSpellImpact(out SpellImpactEvent impact));
        Assert.True(impact.HitSolid);
        Assert.Equal(SpellCastKind.ConcussiveOrb, impact.Kind);
        Assert.True(Vector3.Distance(impact.Position, radialCenter) >= shellInnerRadius - 1.0f);

        Span<FluidVfxImpulseGpu> impulses = stackalloc FluidVfxImpulseGpu[PhysicalSpellEngine.MaxEmittedImpulsesPerTick];
        int impulseCount = engine.DrainImpulses(impulses);
        Assert.True(impulseCount >= 1);
    }

    [Fact]
    public void PhysicalSpellEngine_RadialGravity_DelegateCollision_AlsoDetonatesOnShell()
    {
        Vector3 radialCenter = new(50.0f, 50.0f, 50.0f);
        Func<int, int, int, bool> isShellSolid = (x, y, z) =>
        {
            Vector3 p = new(x + 0.5f, y + 0.5f, z + 0.5f);
            return Vector3.Distance(p, radialCenter) >= 20.0f;
        };

        var engine = new PhysicalSpellEngine();
        Assert.True(engine.CastSpell(SpellCastKind.RimeLance, radialCenter + new Vector3(0.0f, -12.0f, 0.0f), -Vector3.UnitY));

        int detonated = 0;
        for (int tick = 0; tick < 60 && detonated == 0; tick++)
        {
            detonated += engine.Step(1.0f / 60.0f, isShellSolid, cpuField: null, useRadialGravity: true, radialCenter: radialCenter);
        }

        Assert.Equal(1, detonated);
        Assert.True(engine.TryDequeueSpellImpact(out SpellImpactEvent impact));
        Assert.True(impact.HitSolid);
        Assert.Equal(SpellCastKind.RimeLance, impact.Kind);
    }

    [Fact]
    public void PhysicalSpellEngine_AndSuperJump_AllocateZeroBytesInSteadyStateRadialStepping()
    {
        Vector3 radialCenter = Vector3.Zero;
        var shellVolume = new RadialShellVolume(radialCenter, shellInnerRadius: 500.0f);
        var engine = new PhysicalSpellEngine();
        Span<FluidVfxImpulseGpu> drainBuf = stackalloc FluidVfxImpulseGpu[PhysicalSpellEngine.MaxEmittedImpulsesPerTick];

        // Warm up projectile array, impact ring, and SuperJump state prior to allocation measurement.
        Assert.True(engine.CastSpell(SpellCastKind.AetherVault, Vector3.Zero, Vector3.UnitZ));
        Assert.True(engine.CastSpell(SpellCastKind.GaleSurge, new Vector3(0.0f, 10.0f, 0.0f), Vector3.UnitX));
        Vector3 heroPos = new(0.0f, -100.0f, 0.0f);
        Vector3 heroVel = Vector3.Zero;

        for (int i = 0; i < 10; i++)
        {
            engine.Step(1.0f / 60.0f, shellVolume, cpuField: null, useRadialGravity: true, radialCenter: radialCenter);
            engine.DrainImpulses(drainBuf);
            engine.StepHeroSuperJump(1.0f / 60.0f, jumpHeld: i < 5, isGrounded: i < 5, heroPos, ref heroVel, 9.81f, 7.0f, useRadialGravity: true, radialCenter: radialCenter);
        }

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 120; i++)
        {
            engine.Step(1.0f / 60.0f, shellVolume, cpuField: null, useRadialGravity: true, radialCenter: radialCenter);
            engine.DrainImpulses(drainBuf);
            while (engine.TryDequeueSpellImpact(out _))
            {
            }

            engine.StepHeroSuperJump(
                1.0f / 60.0f,
                jumpHeld: (i % 20) < 10,
                isGrounded: true,
                heroPos,
                ref heroVel,
                9.81f,
                7.0f,
                useRadialGravity: true,
                radialCenter: radialCenter);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void AetherVaultCast_LastsExactly60Seconds_3600TicksAt60Hz()
    {
        var engine = new PhysicalSpellEngine();
        Assert.True(engine.CastSpell(SpellCastKind.AetherVault, Vector3.Zero, Vector3.UnitZ));

        // Self-buff does not occupy a ballistic projectile slot.
        for (int i = 0; i < PhysicalSpellEngine.MaxActiveProjectiles; i++)
        {
            Assert.False(engine.Projectiles[i].IsActive);
        }

        Assert.True(engine.HeroSuperJumpBuff.IsActive);
        Assert.True(engine.HeroSuperJumpBuff.IsLandingCushionActive);
        Assert.Equal(SuperJumpBuffEngine.DefaultDurationSeconds, engine.HeroSuperJumpBuff.RemainingSeconds, precision: 4);
        Assert.Equal(SuperJumpBuffEngine.DefaultDurationTicks, engine.HeroSuperJumpBuff.RemainingTicks);
        Assert.Equal(3600, engine.HeroSuperJumpBuff.RemainingTicks);
        Assert.Equal(0.0f, engine.HeroSuperJumpBuff.FallDamageMultiplier);

        Vector3 vel = Vector3.Zero;
        const float dt = 1.0f / 60.0f;

        for (int tick = 1; tick <= 3599; tick++)
        {
            SuperJumpStepResult step = engine.StepHeroSuperJump(
                dt,
                jumpHeld: false,
                isGrounded: true,
                Vector3.Zero,
                ref vel,
                gravityAccelMps2: 9.81f,
                baseJumpSpeedMps: 7.0f);

            Assert.True(engine.HeroSuperJumpBuff.IsActive, $"Expected active at tick {tick}");
            Assert.Equal(3600 - tick, engine.HeroSuperJumpBuff.RemainingTicks);
            Assert.Equal(0.0f, step.FallDamageMultiplier);
        }

        // Tick 3600 expires the 60s buff and restores normal fall damage multiplier when grounded.
        SuperJumpStepResult finalStep = engine.StepHeroSuperJump(
            dt,
            jumpHeld: false,
            isGrounded: true,
            Vector3.Zero,
            ref vel,
            gravityAccelMps2: 9.81f,
            baseJumpSpeedMps: 7.0f);

        Assert.False(engine.HeroSuperJumpBuff.IsActive);
        Assert.Equal(0, engine.HeroSuperJumpBuff.RemainingTicks);
        Assert.Equal(0.0f, engine.HeroSuperJumpBuff.RemainingSeconds);
        Assert.False(engine.HeroSuperJumpBuff.IsLandingCushionActive);
        Assert.Equal(1.0f, engine.HeroSuperJumpBuff.FallDamageMultiplier);
        Assert.Equal(1.0f, finalStep.FallDamageMultiplier);
    }

    [Fact]
    public void SuperJumpBuffEngine_HoldChargesZeroToOne_SuppressesNormalJump_AndBlastsAlongFlatPlusY()
    {
        var engine = new PhysicalSpellEngine();
        Assert.True(engine.CastSpell(SpellCastKind.AetherVault, Vector3.Zero, Vector3.UnitZ));

        const float dt = 1.0f / 60.0f;
        const float gravity = 18.0f;
        const float baseJump = 7.2f;
        Vector3 pos = new(12.0f, 32.0f, -8.0f);
        Vector3 vel = new(3.0f, 0.0f, -2.0f);

        // Hold Jump for half charge (~0.625s -> ~38 ticks) and verify progressive 0..1 charging + suppression.
        float prevCharge = -1.0f;
        for (int t = 0; t < 38; t++)
        {
            SuperJumpStepResult holdRes = engine.StepHeroSuperJump(
                dt,
                jumpHeld: true,
                isGrounded: true,
                pos,
                ref vel,
                gravity,
                baseJump,
                useRadialGravity: false);

            Assert.True(holdRes.SuppressNormalJump);
            Assert.False(holdRes.ShouldLaunch);
            Assert.True(engine.HeroSuperJumpBuff.IsCharging);
            Assert.InRange(holdRes.ChargeRatio, 0.0f, 1.0f);
            Assert.True(holdRes.ChargeRatio > prevCharge);
            Assert.Equal(0.0f, holdRes.FallDamageMultiplier);
            prevCharge = holdRes.ChargeRatio;
        }

        // Hold past full charge duration (1.25s = 75 ticks) to verify ChargeRatio clamps cleanly at 1.0f.
        for (int t = 38; t < 90; t++)
        {
            SuperJumpStepResult fullHold = engine.StepHeroSuperJump(
                dt,
                jumpHeld: true,
                isGrounded: true,
                pos,
                ref vel,
                gravity,
                baseJump,
                useRadialGravity: false);

            Assert.True(fullHold.SuppressNormalJump);
            Assert.InRange(fullHold.ChargeRatio, 0.0f, 1.0f);
        }

        Assert.Equal(1.0f, engine.HeroSuperJumpBuff.ChargeRatio, precision: 4);

        // Release Jump -> skyward blast along +Y while preserving horizontal velocity.
        SuperJumpStepResult launchRes = engine.StepHeroSuperJump(
            dt,
            jumpHeld: false,
            isGrounded: true,
            pos,
            ref vel,
            gravity,
            baseJump,
            useRadialGravity: false);

        float expectedLaunchSpeed = SuperJumpBuffEngine.ComputeLaunchSpeed(1.0f, gravity, baseJump);
        Assert.True(launchRes.ShouldLaunch);
        Assert.True(launchRes.SuppressNormalJump);
        Assert.Equal(Vector3.UnitY, launchRes.UpDirection);
        Assert.Equal(1.0f, launchRes.ChargeRatio, precision: 4);
        Assert.Equal(expectedLaunchSpeed, launchRes.LaunchSpeedMps, precision: 3);
        Assert.Equal(expectedLaunchSpeed, vel.Y, precision: 3);
        Assert.Equal(3.0f, vel.X, precision: 4);
        Assert.Equal(-2.0f, vel.Z, precision: 4);
        Assert.Equal(0.0f, launchRes.FallDamageMultiplier);
        Assert.True(engine.HeroSuperJumpBuff.IsBoostedAirborne);
        Assert.False(engine.HeroSuperJumpBuff.IsCharging);
    }

    [Fact]
    public void SuperJumpBuffEngine_RadialMode_LaunchesInwardAndDampsDescentSafely()
    {
        var engine = new PhysicalSpellEngine();
        Assert.True(engine.CastSpell(SpellCastKind.AetherVault, Vector3.Zero, Vector3.UnitZ));

        Vector3 radialCenter = new(20.0f, -15.0f, 40.0f);
        Vector3 radialOutward = Vector3.Normalize(new Vector3(2.0f, -1.0f, 3.0f));
        Vector3 heroPos = radialCenter + radialOutward * 350.0f;
        Vector3 expectedUp = Vector3.Normalize(radialCenter - heroPos);

        const float dt = 1.0f / 60.0f;
        const float gravity = 16.0f;
        const float baseJump = 7.0f;
        Vector3 vel = Vector3.Zero;

        // Charge for 45 ticks (~0.75s -> 0.60 charge).
        for (int t = 0; t < 45; t++)
        {
            SuperJumpStepResult charge = engine.StepHeroSuperJump(
                dt,
                jumpHeld: true,
                isGrounded: true,
                heroPos,
                ref vel,
                gravity,
                baseJump,
                useRadialGravity: true,
                radialCenter: radialCenter);
            Assert.True(charge.SuppressNormalJump);
        }

        float chargeAtRelease = engine.HeroSuperJumpBuff.ChargeRatio;
        Assert.InRange(chargeAtRelease, 0.55f, 0.65f);

        // Release -> launch inward toward radialCenter along expectedUp.
        SuperJumpStepResult launch = engine.StepHeroSuperJump(
            dt,
            jumpHeld: false,
            isGrounded: true,
            heroPos,
            ref vel,
            gravity,
            baseJump,
            useRadialGravity: true,
            radialCenter: radialCenter);

        Assert.True(launch.ShouldLaunch);
        Assert.True(Vector3.Dot(launch.UpDirection, expectedUp) > 0.9999f);
        Assert.True(Vector3.Dot(vel, expectedUp) > baseJump + 4.0f);
        Assert.Equal(0.0f, launch.FallDamageMultiplier);

        // Simulate high-speed outward fall toward the Hollow Earth shell (vUp << -MaxSafeDescentSpeedMps).
        vel = -expectedUp * 38.0f;
        for (int t = 0; t < 60; t++)
        {
            SuperJumpStepResult fallStep = engine.StepHeroSuperJump(
                dt,
                jumpHeld: false,
                isGrounded: false,
                heroPos,
                ref vel,
                gravity,
                baseJump,
                useRadialGravity: true,
                radialCenter: radialCenter);
            Assert.Equal(0.0f, fallStep.FallDamageMultiplier);
        }

        float vUpAfterDamp = Vector3.Dot(vel, expectedUp);
        Assert.True(
            vUpAfterDamp >= -(SuperJumpBuffEngine.MaxSafeDescentSpeedMps + 0.35f),
            $"Expected descent speed damped toward -{SuperJumpBuffEngine.MaxSafeDescentSpeedMps} m/s, got {vUpAfterDamp:F3}");

        // Landing from boosted vault triggers DidLandFromBoost, zeroes residual downward vUp, and keeps FallDamageMultiplier == 0.
        SuperJumpStepResult landStep = engine.StepHeroSuperJump(
            dt,
            jumpHeld: false,
            isGrounded: true,
            heroPos,
            ref vel,
            gravity,
            baseJump,
            useRadialGravity: true,
            radialCenter: radialCenter);

        Assert.True(landStep.DidLandFromBoost);
        Assert.Equal(0.0f, landStep.FallDamageMultiplier);
        Assert.True(Vector3.Dot(vel, expectedUp) >= -1e-4f);
    }

    [Fact]
    public void Architecture_HollowEarthMagicAndSuperJump_AreWiredAcrossPresentationFiles()
    {
        string root = FindRepoRoot();
        string worldDir = Path.Combine(root, "src", "Chimera.Presentation.Godot", "Scripts", "World");
        string magicDir = Path.Combine(root, "src", "Chimera.Presentation.Godot", "Scripts", "Magic");

        string inputCode = File.ReadAllText(Path.Combine(worldDir, "MainWorld.Input.cs"));
        string simWorkerCode = File.ReadAllText(Path.Combine(worldDir, "MainWorld.SimulationWorker.cs"));
        string radialCode = File.ReadAllText(Path.Combine(worldDir, "MainWorld.RadialHollowEarth.cs"));
        string radialStepCode = File.ReadAllText(Path.Combine(worldDir, "MainWorld.RadialHollowEarth.Step.cs"));
        string processCode = File.ReadAllText(Path.Combine(worldDir, "MainWorld.Process.cs"));
        string heroPhysicsCode = File.ReadAllText(Path.Combine(worldDir, "MainWorld.HeroPhysics.cs"));
        string spellsCode = File.ReadAllText(Path.Combine(worldDir, "MainWorld.Spells.cs"));
        string hotbarCode = File.ReadAllText(Path.Combine(magicDir, "ArcaneHotbarController.cs"));

        // 1. MainWorld.Input.cs: overworld super-jump input/filter hooks + hollow earth arcane RMB dispatch
        Assert.Contains("TryHandleHeroSuperJumpInput(@event)", inputCode);
        Assert.Contains("FilterOverworldHeroSuperJumpStep(", inputCode);
        Assert.Contains("ActivateHeroSuperJumpBuff(", inputCode);
        Assert.Contains("StepHeroSuperJump(", inputCode);
        Assert.Contains("hollowArcaneRightClick", inputCode);
        Assert.Contains("TryHandleArcaneSpellCastInput(origin, dir)", inputCode);

        // 2. MainWorld.SimulationWorker.cs: spells stepped in BOTH radial Hollow Earth and overworld loops
        int spellStepCalls = 0;
        int searchIndex = 0;
        while ((searchIndex = simWorkerCode.IndexOf("StepPhysicalSpellsOnWorker();", searchIndex, StringComparison.Ordinal)) >= 0)
        {
            spellStepCalls++;
            searchIndex += "StepPhysicalSpellsOnWorker();".Length;
        }
        Assert.True(spellStepCalls >= 2, $"Expected StepPhysicalSpellsOnWorker() in both radial and overworld worker loops, found {spellStepCalls}.");
        Assert.Contains("StepRadialHollowEarth(microTick);", simWorkerCode);

        // 3. MainWorld.RadialHollowEarth.cs: keep spell orbs & arcane emitters visible + yield RMB when arcane mode active
        Assert.Contains("_globalSpellOrbsInstance.Visible = true;", radialCode);
        Assert.Contains("_arcaneParticleEmitter.Visible = true;", radialCode);
        Assert.Contains("if (_arcaneHotbarController?.IsArcaneModeActive == true)", radialCode);

        // 4. MainWorld.RadialHollowEarth.Step.cs: radial super-jump charge/suppress/launch wiring
        Assert.Contains("jumpHeldReq = _radialPendingJumpHeld;", radialStepCode);
        Assert.Contains("StepHeroSuperJump(", radialStepCode);
        Assert.Contains("useRadialGravity: true", radialStepCode);
        Assert.Contains("if (sjRes.SuppressNormalJump)", radialStepCode);
        Assert.Contains("if (sjRes.ShouldLaunch)", radialStepCode);
        Assert.Contains("_radialPendingJumpHeld = rawJumpHeld;", radialStepCode);

        // 5. MainWorld.Process.cs: spell orbs remain visible in radial mode and UpdateGlobalSpellOrbs runs each frame
        Assert.Contains("_globalSpellOrbsInstance.Visible = true;", processCode);
        Assert.Contains("_arcaneParticleEmitter.Visible = true;", processCode);
        Assert.Contains("UpdateGlobalSpellOrbs((float)delta);", processCode);

        // 6. MainWorld.HeroPhysics.cs: overworld Aether-Vault jump filter wraps AabbVoxelCollider.Step
        Assert.Contains("FilterOverworldHeroSuperJumpStep(in intent, ref _heroKinematicBody, (float)delta);", heroPhysicsCode);

        // 7. ArcaneHotbarController.cs: Slot 9 (index 8) Aether-Vault tensor + buff telemetry updater
        Assert.Contains("public const int AetherVaultSlotIndex = 8;", hotbarCode);
        Assert.Contains("CreateAetherVaultTensor()", hotbarCode);
        Assert.Contains("IsAetherVaultTensor(", hotbarCode);
        Assert.Contains("IsActiveSpellAetherVault", hotbarCode);
        Assert.Contains("_spells[8] = CreateAetherVaultTensor();", hotbarCode);
        Assert.Contains("_spellNames[8] = \"Aether-Vault\";", hotbarCode);
        Assert.Contains("UpdateAetherVaultBuffStatus(bool isActive, float remainingSeconds, float chargeRatio)", hotbarCode);

        // 8. MainWorld.Spells.cs: radial gravity spell stepping + AetherVault spell kind mapping + HUD status sync
        Assert.Contains("bool useRadialGravity = IsRadialHollowEarthActive;", spellsCode);
        Assert.Contains("useRadialGravity: useRadialGravity", spellsCode);
        Assert.Contains("SpellCastKind.AetherVault", spellsCode);
        Assert.Contains("UpdateAetherVaultBuffStatus(", spellsCode);
    }
}
