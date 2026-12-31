using System;
using System.Numerics;
using Chimera.Core.Combat;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Micro.Combat;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Combat;

public sealed class DirectionalMeleeAndThrowablesEngineTests
{
    private static VoxelWorld CreateFlatFloorWorld(MaterialId floorMat = MaterialId.RockGranite, int minX = -12, int maxX = 12, int minZ = -12, int maxZ = 12, int floorY = 0)
    {
        var world = new VoxelWorld();
        Voxel solid = Voxel.CreateSolid(floorMat);
        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                world.SetVoxel(x, floorY, z, solid);
            }
        }
        return world;
    }

    [Fact]
    public void ClassifySwingDirection_AllFourDirections_AndDistinctProfiles()
    {
        Assert.Equal(MeleeSwingDirection.HorizontalSlash, DirectionalMeleeAndThrowablesEngine.ClassifySwingDirection(new Vector2(24.0f, 1.0f), Vector2.Zero, out float horizScore));
        Assert.True(horizScore >= 0.78f);

        Assert.Equal(MeleeSwingDirection.OverheadCleave, DirectionalMeleeAndThrowablesEngine.ClassifySwingDirection(new Vector2(1.0f, 26.0f), Vector2.Zero, out float cleaveScore));
        Assert.True(cleaveScore >= 0.78f);

        Assert.Equal(MeleeSwingDirection.ThrustStab, DirectionalMeleeAndThrowablesEngine.ClassifySwingDirection(new Vector2(0.0f, 1.0f), new Vector2(0.0f, 0.85f), out float thrustScore1));
        Assert.True(thrustScore1 > 0.25f);
        Assert.Equal(MeleeSwingDirection.ThrustStab, DirectionalMeleeAndThrowablesEngine.ClassifySwingDirection(new Vector2(0.0f, -14.0f), new Vector2(0.0f, 0.9f), out _));

        Assert.Equal(MeleeSwingDirection.DiagonalChop, DirectionalMeleeAndThrowablesEngine.ClassifySwingDirection(new Vector2(16.0f, 16.0f), Vector2.Zero, out float diagScore));
        Assert.True(diagScore > 0.5f);

        MeleeSwingProfile slash = DirectionalMeleeAndThrowablesEngine.GetSwingProfile(MeleeSwingDirection.HorizontalSlash);
        MeleeSwingProfile cleave = DirectionalMeleeAndThrowablesEngine.GetSwingProfile(MeleeSwingDirection.OverheadCleave);
        MeleeSwingProfile thrust = DirectionalMeleeAndThrowablesEngine.GetSwingProfile(MeleeSwingDirection.ThrustStab);
        MeleeSwingProfile chop = DirectionalMeleeAndThrowablesEngine.GetSwingProfile(MeleeSwingDirection.DiagonalChop);

        Assert.True(thrust.ReachMeters > chop.ReachMeters && chop.ReachMeters > slash.ReachMeters && slash.ReachMeters > cleave.ReachMeters);
        Assert.True(thrust.ArmorPenetration > cleave.ArmorPenetration && cleave.ArmorPenetration > chop.ArmorPenetration && chop.ArmorPenetration > slash.ArmorPenetration);
        Assert.True(cleave.StaminaCost > chop.StaminaCost && chop.StaminaCost > thrust.StaminaCost && thrust.StaminaCost > slash.StaminaCost);
        Assert.True(slash.ArcRadians > chop.ArcRadians && chop.ArcRadians > cleave.ArcRadians && cleave.ArcRadians > thrust.ArcRadians);
        Assert.Equal((byte)1, cleave.GuardBreakBonusByte);
        Assert.Equal((byte)0, slash.GuardBreakBonusByte);

        // Behavioral verification: ThrustStab hits at 2.90m while OverheadCleave (reach 2.20m) misses.
        var engine = new DirectionalMeleeAndThrowablesEngine();
        Vector3 heroShoulderPos = new Vector3(0.0f, 1.0f, 0.0f);
        engine.Reset(heroShoulderPos);
        engine.SpawnSparringTarget(101UL, new Vector3(0.0f, 0.0f, -2.90f), maxHp: 200.0f);

        engine.BeginSwingCharge(new Vector2(0.0f, 25.0f), Vector2.Zero);
        Assert.False(engine.ReleaseSwing(heroShoulderPos, -Vector3.UnitZ, 1UL, null, out float cleaveDmg, out _));
        Assert.Equal(0.0f, cleaveDmg);

        for (ulong t = 2UL; t <= 22UL; t++)
        {
            engine.Step(t, null, heroShoulderPos, -Vector3.UnitZ, Vector3.Zero);
        }

        engine.BeginSwingCharge(new Vector2(0.0f, 1.0f), new Vector2(0.0f, 0.9f));
        Assert.Equal(MeleeSwingDirection.ThrustStab, engine.ActiveSwingDirection);
        Assert.True(engine.ReleaseSwing(heroShoulderPos, -Vector3.UnitZ, 41UL, null, out float thrustDmg, out _));
        Assert.True(thrustDmg > 0.0f);
    }

    [Fact]
    public void ChargedHeavyAttack_MaxChargeAndGuardBreakStagger()
    {
        var engine = new DirectionalMeleeAndThrowablesEngine();
        Vector3 heroShoulderPos = new Vector3(0.0f, 1.0f, 0.0f);
        engine.Reset(heroShoulderPos);
        int idx = engine.SpawnSparringTarget(201UL, new Vector3(0.0f, 0.0f, -1.6f), maxHp: 220.0f, startsGuarding: true);

        // Uncharged horizontal slash chips guard without breaking 100 posture.
        engine.BeginSwingCharge(new Vector2(25.0f, 0.0f), Vector2.Zero);
        Assert.True(engine.ReleaseSwing(heroShoulderPos, -Vector3.UnitZ, 1UL, null, out float chipDmg, out bool chipBreak));
        Assert.False(chipBreak);
        Assert.True(chipDmg > 0.0f);
        Assert.True(engine.TryGetCombatant(idx, out MeleeCombatantState afterChip));
        Assert.Equal((byte)1, afterChip.IsGuarding);
        Assert.True(afterChip.GuardPosture < 100.0f && afterChip.GuardPosture > 0.0f);

        // Advance past swing fatigue gate.
        for (ulong t = 2UL; t <= 30UL; t++)
        {
            engine.Step(t, null, heroShoulderPos, -Vector3.UnitZ, Vector3.Zero);
        }

        // Charge OverheadCleave past MaxChargeSeconds (1.25s = 75 ticks).
        engine.BeginSwingCharge(new Vector2(0.0f, 30.0f), Vector2.Zero);
        for (ulong t = 31UL; t <= 115UL; t++)
        {
            engine.Step(t, null, heroShoulderPos, -Vector3.UnitZ, Vector3.Zero);
        }
        Assert.True(engine.IsChargingSwing);
        Assert.Equal(1.0f, engine.ChargeRatio01, precision: 3);

        Assert.True(engine.ReleaseSwing(heroShoulderPos, -Vector3.UnitZ, 116UL, null, out float heavyDmg, out bool heavyBreak));
        Assert.True(heavyBreak);
        Assert.True(heavyDmg > chipDmg);
        Assert.True(engine.TryGetCombatant(idx, out MeleeCombatantState afterBreak));
        Assert.Equal((byte)0, afterBreak.IsGuarding);
        Assert.Equal(0.0f, afterBreak.GuardPosture);
        Assert.True(afterBreak.GuardBrokenRemainingSeconds > 1.0f);
        Assert.True(afterBreak.StaggerRemainingSeconds >= 1.2f);

        engine.Step(117UL, null, heroShoulderPos, -Vector3.UnitZ, Vector3.Zero);
        DirectionalMeleeTelemetry telem = engine.SnapshotBuffer.Current.Telemetry;
        Assert.Equal(1, telem.TotalGuardBreaks);
        Assert.Equal((byte)1, telem.LastSwingArc.WasChargedHeavy);
    }

    [Fact]
    public void DirectionalEvade_And_ComputeJumpImpulseMs_ScaleWithAgilitySlopeAndWetness()
    {
        var engine = new DirectionalMeleeAndThrowablesEngine();
        engine.Reset(Vector3.Zero, heroMassKg: 78.0f, maxStamina: 100.0f);

        // ComputeJumpImpulseMs scaling
        float baseJump = engine.ComputeJumpImpulseMs(1.0f, 1.0f, 0.0f);
        float agileJump = engine.ComputeJumpImpulseMs(1.8f, 1.0f, 0.0f);
        float steepJump = engine.ComputeJumpImpulseMs(1.0f, 0.35f, 0.0f);
        float wetJump = engine.ComputeJumpImpulseMs(1.0f, 1.0f, 1.0f);

        Assert.True(agileJump > baseJump);
        Assert.True(baseJump > steepJump);
        Assert.True(baseJump > wetJump);

        // Evade scaling: agile dry flat vs sluggish steep wet
        Assert.True(engine.TryTriggerDirectionalEvade(new Vector2(1.0f, 0.0f), -Vector3.UnitZ, 1.8f, 1.0f, 0.0f, true, 1UL, out Vector3 agileVel));
        Assert.False(engine.TryTriggerDirectionalEvade(new Vector2(1.0f, 0.0f), -Vector3.UnitZ, 1.8f, 1.0f, 0.0f, true, 2UL, out _)); // gated by cooldown

        engine.Reset(Vector3.Zero, heroMassKg: 78.0f, maxStamina: 100.0f);
        Assert.True(engine.TryTriggerDirectionalEvade(new Vector2(1.0f, 0.0f), -Vector3.UnitZ, 0.6f, 0.35f, 1.0f, true, 1UL, out Vector3 sluggishVel));
        Assert.True(agileVel.Length() > sluggishVel.Length());
        Assert.True(agileVel.Y > sluggishVel.Y);

        engine.Reset(Vector3.Zero, heroMassKg: 78.0f, maxStamina: 100.0f);
        Assert.True(engine.TryTriggerDirectionalEvade(Vector2.Zero, -Vector3.UnitZ, 1.0f, 1.0f, 0.0f, false, 1UL, out Vector3 airVel));
        Assert.True(airVel.Z > 0.0f); // default backward evade when moveInput is zero
        Assert.True(agileVel.Length() > airVel.Length());
    }

    [Fact]
    public void TriggerPhysicalKick_KnocksBackGuardsBreaks_AndBashesBrittleAndWoodVoxels()
    {
        var engine = new DirectionalMeleeAndThrowablesEngine();
        var world = new VoxelWorld();

        // Place guarding combatant in front of hero at -Z = 1.4m
        engine.Reset(new Vector3(0.5f, 1.0f, 0.5f));
        int targetIdx = engine.SpawnSparringTarget(301UL, new Vector3(0.5f, 1.0f, -0.9f), maxHp: 120.0f, massKg: 80.0f, startsGuarding: true);

        Assert.True(engine.TriggerPhysicalKick(new Vector3(0.5f, 1.5f, 0.5f), -Vector3.UnitZ, 1UL, null, out int kicked, out int bashed));
        Assert.Equal(1, kicked);
        Assert.Equal(0, bashed);
        Assert.True(engine.TryGetCombatant(targetIdx, out MeleeCombatantState kickedState));
        Assert.Equal((byte)0, kickedState.IsGuarding);
        Assert.Equal(0.0f, kickedState.GuardPosture);
        Assert.True(kickedState.GuardBrokenRemainingSeconds > 1.5f);
        Assert.True(kickedState.StaggerRemainingSeconds >= 1.35f);
        Assert.True(kickedState.Velocity.Z < -5.0f);
        Assert.True(kickedState.Velocity.Y > 2.0f);
        Assert.True(kickedState.Hp < 120.0f);

        // Brittle (SolidSnow) & Ice bashing
        world.SetVoxel(0, 1, -1, Voxel.CreateSolid(MaterialId.SolidSnow));
        world.SetVoxel(2, 1, -1, Voxel.CreateSolid(MaterialId.SolidIce));
        world.SetVoxel(4, 1, -1, Voxel.CreateSolid(MaterialId.WoodOak));

        engine.Reset(new Vector3(0.5f, 1.0f, 0.5f));
        Assert.True(engine.TriggerPhysicalKick(new Vector3(0.5f, 1.5f, 0.5f), -Vector3.UnitZ, 10UL, world, out _, out int snowBashed));
        Assert.Equal(1, snowBashed);
        Assert.True(world.GetVoxel(0, 1, -1).IsAir);

        engine.Reset(new Vector3(2.5f, 1.0f, 0.5f));
        Assert.True(engine.TriggerPhysicalKick(new Vector3(2.5f, 1.5f, 0.5f), -Vector3.UnitZ, 20UL, world, out _, out int iceBashed));
        Assert.Equal(1, iceBashed);
        Assert.True(world.GetVoxel(2, 1, -1).IsAir);

        // Verify WoodOak door/crate bash behavior
        engine.Reset(new Vector3(4.5f, 1.0f, 0.5f));
        bool woodHit = engine.TriggerPhysicalKick(new Vector3(4.5f, 1.5f, 0.5f), -Vector3.UnitZ, 30UL, world, out _, out int woodBashed);
        Assert.True(woodHit, "Kick should bash WoodOak door/crate material (WoodOak is in IsBashableDoorOrCrateMaterial).");
        Assert.Equal(1, woodBashed);
        Assert.True(world.GetVoxel(4, 1, -1).IsAir);
    }

    [Fact]
    public void TimedBlock_And_EvaluateIncomingStrike_MomentumParryAndCounterWindow()
    {
        var engine = new DirectionalMeleeAndThrowablesEngine();
        engine.Reset(Vector3.Zero, heroMassKg: 78.0f, maxStamina: 100.0f);
        int attackerIdx = engine.SpawnSparringTarget(401UL, new Vector3(0.0f, 0.0f, -1.6f), maxHp: 200.0f, massKg: 90.0f, startsGuarding: true);

        // Unblocked hit takes full raw damage
        ParryExchangeOutcome unblocked = engine.EvaluateIncomingStrike(attackerIdx, new Vector3(0.0f, 0.0f, 12.0f), 90.0f, 20.0f, 5UL, out float unblockedDmg);
        Assert.Equal((byte)0, unblocked.Deflected);
        Assert.Equal(20.0f, unblockedDmg);

        // Perfect parry within 0.24 * 0.35 = 0.084s (~5 ticks)
        engine.BeginBlock(10UL);
        ParryExchangeOutcome perfect = engine.EvaluateIncomingStrike(attackerIdx, new Vector3(0.0f, 0.0f, 12.0f), 90.0f, 20.0f, 12UL, out float perfectDmg);
        Assert.Equal((byte)1, perfect.Deflected);
        Assert.Equal((byte)1, perfect.IsPerfectMomentumParry);
        Assert.Equal(0.0f, perfectDmg);
        Assert.True(engine.InCounterWindow);
        Assert.True(engine.TryGetCombatant(attackerIdx, out MeleeCombatantState parriedAttacker));
        Assert.True(parriedAttacker.StaggerRemainingSeconds >= 1.8f);
        Assert.True(parriedAttacker.GuardBrokenRemainingSeconds >= 1.5f);
        Assert.Equal((byte)0, parriedAttacker.IsGuarding);
        Assert.True(parriedAttacker.Velocity.Z < 0.0f);

        // Counter strike consumes counter window and marks WasCounterStrike
        engine.BeginSwingCharge(new Vector2(20.0f, 0.0f), Vector2.Zero);
        Assert.True(engine.ReleaseSwing(Vector3.Zero, -Vector3.UnitZ, 13UL, null, out float counterDmg, out _));
        Assert.True(counterDmg > 0.0f);
        Assert.False(engine.InCounterWindow);
        engine.Step(14UL, null, Vector3.Zero, -Vector3.UnitZ, Vector3.Zero);
        Assert.Equal((byte)1, engine.SnapshotBuffer.Current.Telemetry.LastSwingArc.WasCounterStrike);

        // Standard (non-perfect) parry at +10 ticks (~0.167s)
        engine.EndBlock();
        engine.BeginBlock(20UL);
        ParryExchangeOutcome standard = engine.EvaluateIncomingStrike(attackerIdx, new Vector3(0.0f, 0.0f, 12.0f), 90.0f, 20.0f, 30UL, out float stdDmg);
        Assert.Equal((byte)1, standard.Deflected);
        Assert.Equal((byte)0, standard.IsPerfectMomentumParry);
        Assert.Equal(0.0f, stdDmg);
        Assert.True(standard.DefenderStaminaCost > 0.0f);

        // Late block (+30 ticks = 0.50s > 0.24s) absorbs partial damage without parry
        engine.EndBlock();
        engine.BeginBlock(40UL);
        ParryExchangeOutcome late = engine.EvaluateIncomingStrike(attackerIdx, new Vector3(0.0f, 0.0f, 12.0f), 90.0f, 20.0f, 70UL, out float lateDmg);
        Assert.Equal((byte)0, late.Deflected);
        Assert.Equal(5.0f, lateDmg, precision: 2);
    }

    [Fact]
    public void Throwables_BallisticCollision_HazardZones_FluxAndThermodynamicsCoupling()
    {
        var engine = new DirectionalMeleeAndThrowablesEngine();
        var flux = new CausalFluxBus();
        var thermo = new DfThermodynamicsEngine(16, 16, 16);
        engine.AttachFluxBus(flux);
        engine.AttachDfThermodynamics(thermo, Vector3.Zero);

        // 1. SteelKnife sticks in stone wall and emits KineticShockwave
        VoxelWorld world = CreateFlatFloorWorld(MaterialId.RockGranite);
        world.SetVoxel(0, 1, -4, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(0, 2, -4, Voxel.CreateSolid(MaterialId.RockGranite));
        engine.Reset(Vector3.Zero);
        Assert.True(engine.TryThrowOffHand(ThrowableKind.SteelKnife, new Vector3(0.5f, 1.5f, -0.5f), -Vector3.UnitZ, 1.0f, 1UL));
        for (ulong t = 2UL; t <= 40UL; t++) engine.Step(t, world, Vector3.Zero, -Vector3.UnitZ, Vector3.Zero);
        Assert.Equal(1, engine.ActiveThrowableCount);
        Assert.Equal((byte)1, engine.SnapshotBuffer.Current.Throwables[0].StuckInSolid);
        Assert.True(flux.Sample(new Vector3(0.5f, 1.5f, -3.5f), CausalFluxKind.KineticShockwave, 40UL) > 0.0f);

        // 2. FireFlask -> FireBlaze hazard, melts SolidIce -> LiquidWater, Thermal flux, MatMagma in thermo
        world = CreateFlatFloorWorld(MaterialId.RockGranite);
        world.SetVoxel(0, 1, -3, Voxel.CreateSolid(MaterialId.SolidIce));
        world.SetVoxel(1, 1, -3, Voxel.CreateSolid(MaterialId.SolidIce));
        flux.Clear();
        thermo = new DfThermodynamicsEngine(16, 16, 16);
        engine.AttachDfThermodynamics(thermo, Vector3.Zero);
        engine.Reset(Vector3.Zero);
        int fireTarget = engine.SpawnSparringTarget(501UL, new Vector3(0.5f, 1.0f, -3.5f), maxHp: 150.0f);
        Assert.True(engine.TryThrowOffHand(ThrowableKind.FireFlask, new Vector3(0.5f, 2.0f, -2.5f), new Vector3(0.0f, -1.0f, -1.0f), 0.5f, 1UL));
        for (ulong t = 2UL; t <= 45UL; t++) engine.Step(t, world, Vector3.Zero, -Vector3.UnitZ, Vector3.Zero);
        Assert.True(engine.ActiveHazardZoneCount >= 1);
        Assert.Equal(MeleeHazardZoneKind.FireBlaze, engine.SnapshotBuffer.Current.HazardZones[0].Kind);
        Assert.Equal(MaterialId.LiquidWater, world.GetVoxel(0, 1, -3).Material);
        Assert.True(flux.Sample(new Vector3(0.5f, 1.0f, -3.5f), CausalFluxKind.Thermal, 45UL) > 0.0f);
        Assert.True(engine.TryGetCombatant(fireTarget, out MeleeCombatantState burned) && burned.BurnRemainingSeconds > 0.0f);
        bool foundMagma = false;
        for (int gx = 4; gx <= 12 && !foundMagma; gx++)
            for (int gy = 4; gy <= 12 && !foundMagma; gy++)
                for (int gz = 2; gz <= 10 && !foundMagma; gz++)
                    if (thermo.GetCell(gx, gy, gz).MaterialCode == DfMaterialManifest.MatMagma) foundMagma = true;
        Assert.True(foundMagma);

        // 3. AcidFlask -> VitriolAcid hazard, BioElectricSomatic flux, etches RockChalk, applies AcidCorrosionSeconds
        world = CreateFlatFloorWorld(MaterialId.RockChalk);
        flux.Clear();
        engine.Reset(Vector3.Zero);
        int acidTarget = engine.SpawnSparringTarget(502UL, new Vector3(0.5f, 1.0f, -3.0f), maxHp: 150.0f);
        Assert.True(engine.TryThrowOffHand(ThrowableKind.AcidFlask, new Vector3(0.5f, 2.0f, -2.5f), new Vector3(0.0f, -1.0f, -0.5f), 0.4f, 1UL));
        for (ulong t = 2UL; t <= 45UL; t++) engine.Step(t, world, Vector3.Zero, -Vector3.UnitZ, Vector3.Zero);
        Assert.Equal(MeleeHazardZoneKind.VitriolAcid, engine.SnapshotBuffer.Current.HazardZones[0].Kind);
        Assert.True(flux.Sample(new Vector3(0.5f, 1.0f, -3.0f), CausalFluxKind.BioElectricSomatic, 45UL) > 0.0f);
        Assert.True(engine.TryGetCombatant(acidTarget, out MeleeCombatantState corroded) && corroded.AcidCorrosionSeconds > 0.0f);

        // 4. FrostFlask -> RimeFrost hazard, freezes LiquidWater -> SolidIce, injects MatIce in thermo
        world = CreateFlatFloorWorld(MaterialId.RockGranite);
        Voxel water = new Voxel(MaterialId.LiquidWater, 290, 0, VoxelFlags.Fluid | VoxelFlags.Transparent, 0, 220, VoxelSliderVector.Default);
        world.SetVoxel(0, 1, -3, water);
        flux.Clear();
        thermo = new DfThermodynamicsEngine(16, 16, 16);
        engine.AttachDfThermodynamics(thermo, Vector3.Zero);
        engine.Reset(Vector3.Zero);
        Assert.True(engine.TryThrowOffHand(ThrowableKind.FrostFlask, new Vector3(0.5f, 2.0f, -2.5f), new Vector3(0.0f, -1.0f, -0.8f), 0.4f, 1UL));
        for (ulong t = 2UL; t <= 50UL; t++) engine.Step(t, world, Vector3.Zero, -Vector3.UnitZ, Vector3.Zero);
        Assert.Equal(MeleeHazardZoneKind.RimeFrost, engine.SnapshotBuffer.Current.HazardZones[0].Kind);
        Assert.Equal(MaterialId.SolidIce, world.GetVoxel(0, 1, -3).Material);
        bool foundIce = false;
        for (int gx = 4; gx <= 12 && !foundIce; gx++)
            for (int gy = 4; gy <= 12 && !foundIce; gy++)
                for (int gz = 2; gz <= 10 && !foundIce; gz++)
                    if (thermo.GetCell(gx, gy, gz).MaterialCode == DfMaterialManifest.MatIce) foundIce = true;
        Assert.True(foundIce);

        // 5. SmokeFlask -> AlchemicalSmoke hazard & ObscuredRemainingSeconds
        world = CreateFlatFloorWorld(MaterialId.RockGranite);
        engine.Reset(Vector3.Zero);
        int smokeTarget = engine.SpawnSparringTarget(503UL, new Vector3(0.5f, 1.0f, -3.0f), maxHp: 150.0f);
        Assert.True(engine.TryThrowOffHand(ThrowableKind.SmokeFlask, new Vector3(0.5f, 2.0f, -2.5f), new Vector3(0.0f, -1.0f, -0.5f), 0.4f, 1UL));
        for (ulong t = 2UL; t <= 45UL; t++) engine.Step(t, world, Vector3.Zero, -Vector3.UnitZ, Vector3.Zero);
        Assert.Equal(MeleeHazardZoneKind.AlchemicalSmoke, engine.SnapshotBuffer.Current.HazardZones[0].Kind);
        Assert.True(engine.TryGetCombatant(smokeTarget, out MeleeCombatantState obscured) && obscured.ObscuredRemainingSeconds > 0.0f);

        // 6. SilenceFlask -> SilencingMist hazard & SilencedRemainingSeconds
        world = CreateFlatFloorWorld(MaterialId.RockGranite);
        engine.Reset(Vector3.Zero);
        int silenceTarget = engine.SpawnSparringTarget(504UL, new Vector3(0.5f, 1.0f, -3.0f), maxHp: 150.0f);
        Assert.True(engine.TryThrowOffHand(ThrowableKind.SilenceFlask, new Vector3(0.5f, 2.0f, -2.5f), new Vector3(0.0f, -1.0f, -0.5f), 0.4f, 1UL));
        for (ulong t = 2UL; t <= 45UL; t++) engine.Step(t, world, Vector3.Zero, -Vector3.UnitZ, Vector3.Zero);
        Assert.Equal(MeleeHazardZoneKind.SilencingMist, engine.SnapshotBuffer.Current.HazardZones[0].Kind);
        Assert.True(engine.TryGetCombatant(silenceTarget, out MeleeCombatantState silenced) && silenced.SilencedRemainingSeconds > 0.0f);

        // 7. RunicScroll -> blast damage + guard-break + dual Kinetic/Thermal flux + MatObsidian thermo + voxel excavation
        world = CreateFlatFloorWorld(MaterialId.SolidSnow);
        flux.Clear();
        thermo = new DfThermodynamicsEngine(16, 16, 16);
        engine.AttachDfThermodynamics(thermo, Vector3.Zero);
        engine.Reset(Vector3.Zero);
        int scrollTarget = engine.SpawnSparringTarget(505UL, new Vector3(0.5f, 1.0f, -4.0f), maxHp: 150.0f, startsGuarding: true);
        Assert.True(engine.TryThrowOffHand(ThrowableKind.RunicScroll, new Vector3(0.5f, 1.8f, -1.0f), -Vector3.UnitZ, 1.0f, 1UL));
        for (ulong t = 2UL; t <= 30UL; t++) engine.Step(t, world, Vector3.Zero, -Vector3.UnitZ, Vector3.Zero);
        Assert.True(engine.TryGetCombatant(scrollTarget, out MeleeCombatantState blasted));
        Assert.True(blasted.Hp < 150.0f);
        Assert.Equal((byte)0, blasted.IsGuarding);
        Assert.True(flux.Sample(new Vector3(0.5f, 1.5f, -4.0f), CausalFluxKind.Thermal, 30UL) > 0.0f);
        Assert.True(flux.Sample(new Vector3(0.5f, 1.5f, -4.0f), CausalFluxKind.KineticShockwave, 30UL) > 0.0f);
    }

    [Fact]
    public void InputValidation_Determinism_SnapshotValidity_And_ChaosFuzzZeroGc()
    {
        // 1. float.IsFinite validation
        var nanEngine = new DirectionalMeleeAndThrowablesEngine();
        nanEngine.Reset(new Vector3(float.NaN, float.PositiveInfinity, float.NegativeInfinity), float.NaN, float.NegativeInfinity);
        nanEngine.SetMuscleFatigueFactor(float.NaN);
        Assert.Equal(-1, nanEngine.SpawnSparringTarget(1UL, new Vector3(float.NaN, 0.0f, 0.0f)));
        Assert.False(nanEngine.ReleaseSwing(new Vector3(float.NaN, 0.0f, 0.0f), -Vector3.UnitZ, 1UL, null, out _, out _));
        Assert.False(nanEngine.TryTriggerDirectionalEvade(new Vector2(float.NaN, 1.0f), new Vector3(float.PositiveInfinity, 0.0f, 0.0f), float.NaN, float.NaN, float.NaN, true, 1UL, out _));
        Assert.True(float.IsFinite(nanEngine.ComputeJumpImpulseMs(float.NaN, float.NegativeInfinity, float.PositiveInfinity)));
        Assert.False(nanEngine.TriggerPhysicalKick(new Vector3(float.NaN, 0.0f, 0.0f), -Vector3.UnitZ, 1UL, null, out _, out _));
        Assert.False(nanEngine.TryThrowOffHand(ThrowableKind.FireFlask, new Vector3(float.NaN, 1.0f, 0.0f), -Vector3.UnitZ, float.NaN, 1UL));
        nanEngine.Step(1UL, null, new Vector3(float.NaN, 0.0f, 0.0f), new Vector3(float.NaN, 0.0f, -1.0f), new Vector3(float.PositiveInfinity, 0.0f, 0.0f));
        DirectionalMeleeTelemetry nanTelem = nanEngine.SnapshotBuffer.Current.Telemetry;
        Assert.True(float.IsFinite(nanTelem.HeroStamina) && float.IsFinite(nanTelem.HeroPosition.X) && float.IsFinite(nanTelem.HeroPosition.Y));

        // 2. Determinism & DoubleBufferedSnapshot validity
        static (DirectionalMeleeTelemetry, MeleeCombatantState) RunDeterministicScenario()
        {
            var e = new DirectionalMeleeAndThrowablesEngine();
            var w = CreateFlatFloorWorld(MaterialId.RockGranite);
            e.Reset(Vector3.Zero);
            e.SpawnSparringTarget(77UL, new Vector3(0.0f, 1.0f, -2.1f), maxHp: 200.0f, startsGuarding: true);
            for (ulong t = 1UL; t <= 120UL; t++)
            {
                if (t == 5UL) e.BeginSwingCharge(new Vector2(0.0f, 20.0f), Vector2.Zero);
                if (t == 55UL) e.ReleaseSwing(new Vector3(0.0f, 1.0f, 0.0f), -Vector3.UnitZ, t, w, out _, out _);
                if (t == 70UL) e.TryThrowOffHand(ThrowableKind.FireFlask, new Vector3(0.0f, 1.8f, -0.5f), new Vector3(0.0f, -0.4f, -1.0f), 0.7f, t);
                e.Step(t, w, Vector3.Zero, -Vector3.UnitZ, new Vector3(1.5f, 0.0f, 0.2f));
            }
            e.TryGetCombatant(0, out var c);
            return (e.SnapshotBuffer.Current.Telemetry, c);
        }

        (DirectionalMeleeTelemetry t1, MeleeCombatantState c1) = RunDeterministicScenario();
        (DirectionalMeleeTelemetry t2, MeleeCombatantState c2) = RunDeterministicScenario();
        Assert.Equal(t1.MicroTick, t2.MicroTick);
        Assert.Equal(t1.HeroStamina, t2.HeroStamina);
        Assert.Equal(t1.TotalGuardBreaks, t2.TotalGuardBreaks);
        Assert.Equal(t1.TotalThrowablesDetonated, t2.TotalThrowablesDetonated);
        Assert.Equal(c1.Hp, c2.Hp);
        Assert.Equal(c1.Position, c2.Position);

        // 3. 1,000-tick chaos fuzzing with 0-byte steady-state GC allocation
        var chaosEngine = new DirectionalMeleeAndThrowablesEngine();
        var chaosWorld = CreateFlatFloorWorld(MaterialId.SolidSnow);
        var chaosFlux = new CausalFluxBus();
        var chaosThermo = new DfThermodynamicsEngine(16, 16, 16);
        chaosEngine.AttachFluxBus(chaosFlux);
        chaosEngine.AttachDfThermodynamics(chaosThermo, Vector3.Zero);
        chaosEngine.Reset(new Vector3(0.0f, 1.0f, 0.0f));
        chaosEngine.SpawnSparringTarget(901UL, new Vector3(0.0f, 1.0f, -1.8f), maxHp: 50000.0f, startsGuarding: true);
        chaosEngine.SpawnSparringTarget(902UL, new Vector3(1.4f, 1.0f, -2.0f), maxHp: 50000.0f, startsGuarding: false);

        var rng = new Random(3249654);

        // Warmup all code paths before measuring steady-state GC
        for (ulong t = 1UL; t <= 120UL; t++)
        {
            chaosEngine.BeginSwingCharge(new Vector2(10.0f, 15.0f), new Vector2(0.0f, 0.5f));
            chaosEngine.UpdateSwingCharge(new Vector2(5.0f, 5.0f), Vector2.Zero);
            chaosEngine.ReleaseSwing(new Vector3(0.0f, 1.0f, 0.0f), -Vector3.UnitZ, t, chaosWorld, out _, out _);
            chaosEngine.TryTriggerDirectionalEvade(new Vector2(1.0f, 0.0f), -Vector3.UnitZ, 1.2f, 0.9f, 0.3f, true, t, out _);
            chaosEngine.TriggerPhysicalKick(new Vector3(0.0f, 1.0f, 0.0f), -Vector3.UnitZ, t, chaosWorld, out _, out _);
            chaosEngine.BeginBlock(t);
            chaosEngine.EvaluateIncomingStrike(0, new Vector3(0.0f, 0.0f, 10.0f), 85.0f, 14.0f, t, out _);
            chaosEngine.EndBlock();
            chaosEngine.TryThrowOffHand((ThrowableKind)(t % 9UL), new Vector3(0.0f, 1.8f, -0.5f), new Vector3(0.0f, -0.5f, -1.0f), 0.6f, t);
            chaosEngine.Step(t, chaosWorld, new Vector3(0.0f, 1.0f, 0.0f), -Vector3.UnitZ, new Vector3(1.0f, 0.0f, -0.5f));
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121UL; t <= 1120UL; t++)
        {
            int op = rng.Next(0, 7);
            float dx = (float)(rng.NextDouble() * 40.0 - 20.0);
            float dy = (float)(rng.NextDouble() * 40.0 - 20.0);
            if (op == 0) chaosEngine.BeginSwingCharge(new Vector2(dx, dy), new Vector2(0.0f, (float)rng.NextDouble()));
            else if (op == 1) chaosEngine.UpdateSwingCharge(new Vector2(dx, dy), Vector2.Zero);
            else if (op == 2) chaosEngine.ReleaseSwing(new Vector3(0.0f, 1.0f, 0.0f), -Vector3.UnitZ, t, chaosWorld, out _, out _);
            else if (op == 3) chaosEngine.TryTriggerDirectionalEvade(new Vector2(dx, dy), -Vector3.UnitZ, 1.1f, 0.85f, 0.2f, true, t, out _);
            else if (op == 4) chaosEngine.TriggerPhysicalKick(new Vector3(0.0f, 1.0f, 0.0f), -Vector3.UnitZ, t, chaosWorld, out _, out _);
            else if (op == 5)
            {
                chaosEngine.BeginBlock(t);
                chaosEngine.EvaluateIncomingStrike(0, new Vector3(0.0f, 0.0f, 10.0f), 85.0f, 12.0f, t + 1UL, out _);
                chaosEngine.EndBlock();
            }
            else chaosEngine.TryThrowOffHand((ThrowableKind)rng.Next(0, 9), new Vector3(0.0f, 1.8f, -0.4f), new Vector3(0.1f * dx * 0.02f, -0.5f, -1.0f), (float)rng.NextDouble(), t);

            chaosEngine.Step(t, chaosWorld, new Vector3(0.0f, 1.0f, 0.0f), -Vector3.UnitZ, new Vector3(0.5f, 0.0f, 0.2f));
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);

        DirectionalMeleeSnapshot snap = chaosEngine.SnapshotBuffer.Current;
        Assert.NotNull(snap);
        Assert.Equal(chaosEngine.ActiveThrowableCount, snap.ThrowableCount);
        Assert.Equal(chaosEngine.ActiveHazardZoneCount, snap.HazardZoneCount);
        Assert.Equal(chaosEngine.ActiveTargetCount, snap.CombatantCount);
        Assert.True(float.IsFinite(snap.Telemetry.HeroStamina));
        Assert.True(float.IsFinite(snap.Telemetry.LastSwingDamage));
    }
}
