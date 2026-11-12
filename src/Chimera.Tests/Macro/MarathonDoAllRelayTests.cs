using System;
using System.Numerics;
using Xunit;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Kinematics;

namespace Chimera.Tests.Macro;

public sealed class MarathonDoAllRelayTests
{
    [Fact]
    public void Marathon1_MinecartTrackLaying_FirstPersonBoarding_AndMagmaForgeSmelting_WorkEndToEnd()
    {
        var engine = new MinecartTrackNetworkAndForgeEngine(forgeX: 3, forgeY: 0, forgeZ: 0);

        // 1. Place custom 3D rail segments
        Assert.True(engine.PlaceOrUpdateTrack(1, 0, 0, DfTrackType.PoweredRollerEast, isPowered: true));
        Assert.True(engine.PlaceOrUpdateTrack(2, 0, 0, DfTrackType.FlatEastWest, isPowered: false));
        Assert.Equal(2, engine.TrackCount);
        Assert.Equal(DfTrackType.PoweredRollerEast, engine.GetTrackAt(1, 0, 0, out bool powered));
        Assert.True(powered);

        // 2. First-Person Minecart Boarding & Rider Kinematics Sync
        var cart = new DfMinecart(
            cartId: 1,
            materialCode: 201,
            emptyMassKg: 60.0f,
            cargoMassKg: 100.0f,
            position: new Vector3(1.0f, 0.0f, 0.0f),
            velocity: new Vector3(6.0f, 0.0f, 0.0f));

        Vector3 heroPos = new Vector3(1.2f, 0.0f, 0.2f);
        Vector3 heroVel = Vector3.Zero;

        Assert.True(engine.TryBoardCart(ref cart, riderEntityId: 999UL, heroPos));
        Assert.True(cart.IsOccupiedByRider);
        Assert.Equal(999UL, engine.ActiveRiderEntityId);

        engine.SyncRiderKinematics(in cart, ref heroPos, ref heroVel);
        Assert.Equal(6.0f, heroVel.X, 2);

        // 3. Move cart to Magma Forge Crucible at (3, 0, 0) and smelt ore payload into ingots
        var powerGrid = new DfMechanicalPowerGrid();
        var wheel = new DfMachineComponent(1, DfMachineComponentType.Waterwheel, 0, 0, 0) { IsInFlowingWater = true };
        var pump = new DfMachineComponent(2, DfMachineComponentType.ScrewPump, 2, 0, 0, isMagmaSafe: true);
        powerGrid.TryAddComponent(in wheel);
        powerGrid.TryAddComponent(in pump);

        cart.Position = new Vector3(2.8f, 0.0f, 0.0f);
        for (int tick = 0; tick < 120; tick++)
        {
            engine.StepMagmaForge(powerGrid, ref cart, dt: 0.1f);
        }

        Assert.True(engine.ForgeState.IsSmeltingReady);
        Assert.False(cart.HasPayload);
        Assert.Equal(4, engine.ForgeState.RefinedIngotsProduced); // 100 kg ore / 25 kg per ingot = 4 ingots

        // 4. Dismount cart
        Assert.True(engine.TryDismountCart(ref cart, out Vector3 dismountPos, out Vector3 dismountVel));
        Assert.False(cart.IsOccupiedByRider);
        Assert.True(dismountVel.Y > 0.0f);
    }

    [Fact]
    public void Marathon2_SurgicalOperatingTheatre_AndBallisticAlchemicalFlasks_WorkEndToEnd()
    {
        var engine = new AlchemicalFlaskAndSurgeryEngine();

        // 1. Begin and complete a Mythril Runic Spine surgical graft
        engine.BeginSurgicalGraft(
            patientId: 201UL,
            surgeonId: 202UL,
            graftKind: RunicAugmentationKind.MythrilRunicSpine,
            anesthetic: FantasySubstanceKind.Dreamweed);

        for (int i = 0; i < 200; i++)
        {
            if (engine.StepSurgery(surgeonSkillMultiplier: 1.5f))
                break;
        }

        Assert.True(engine.ActiveSurgery.IsComplete);
        Assert.Equal(1, engine.TotalSuccessfulSurgeries);
        Assert.Equal(1.15f, engine.ActiveSurgery.ResultingPartEfficiency, 2);

        // 2. Throw a ballistic Cinder Flask and step until floor detonation
        engine.ThrowFlask(
            AlchemicalFlaskKind.CinderFlask,
            startPosition: new Vector3(0.0f, 2.0f, 0.0f),
            launchVelocity: new Vector3(5.0f, 3.0f, 0.0f),
            blastRadius: 4.0f);

        Assert.True(engine.ActiveFlask.IsInFlight);
        for (int tick = 0; tick < 180; tick++)
        {
            if (engine.StepFlaskBallistics(voxelWorld: null, floorElevationY: 0.0f))
                break;
        }

        Assert.True(engine.ActiveFlask.HasDetonated);
        Assert.False(engine.ActiveFlask.IsInFlight);
        Assert.Equal(1, engine.TotalFlaskDetonations);
        Assert.True(engine.ActiveFlask.ImpactPoint.X > 2.0f);
        Assert.Equal(680.0f, engine.ActiveFlask.PeakThermalDeltaCelsius, 1);
    }

    [Fact]
    public void Marathon3_ScavengerTollOutpost_PearlBarter_AndKingVultureHarpoonSevering_WorkEndToEnd()
    {
        var tribe = new ScavengerTribeAndBallisticsEngine(initialKarma: 0.0f);
        var outpostEngine = new ScavengerTollOutpostAndHarpoonCombatEngine(
            outpostOrigin: new Vector3(10.0f, 0.0f, 10.0f),
            tollRadius: 5.0f,
            initialPearls: 2,
            initialSpears: 4,
            initialBombs: 2);

        // 1. Unpaid trespass into toll radius triggers transgression & Kill-Squad alert
        var stanceAfterTrespass = outpostEngine.EvaluateTollBoundaryPassage(tribe, new Vector3(11.0f, 0.0f, 10.0f));
        Assert.True(outpostEngine.Outpost.IsKillSquadDispatched);
        Assert.True(tribe.TribalKarmaScore < 0.0f);

        // 2. Bartering two Data Pearls restores karma, clears Kill-Squad alert, and awards an Explosive Bomb
        Assert.True(outpostEngine.TryBarterPearlForTool(tribe, requestExplosiveBomb: true, out var bombTool));
        Assert.True(bombTool.IsExplosive);
        Assert.True(outpostEngine.TryBarterPearlForTool(tribe, requestExplosiveBomb: false, out var spearTool));
        Assert.True(spearTool.IsSpear);
        Assert.False(outpostEngine.Outpost.IsKillSquadDispatched);
        Assert.True(outpostEngine.Outpost.IsPassagePaidForCurrentCycle);
        Assert.Equal(4, outpostEngine.Outpost.TreasuryPearlCount);

        // 3. King Vulture Harpoon cable severing with sharp vs dull blade
        var vulture = new VultureKinematicsAndHarpoonEngine(new Vector3(0, 10, 0));
        vulture.TryFireHarpoon(new Vector3(0, 0, 5), targetId: 101UL, useLeftPylon: true);
        Assert.True(vulture.LeftHarpoon.IsFired);

        // Dull tool (sharpness 0.5) fails to sever cable
        Assert.False(outpostEngine.TrySeverHarpoonCable(ref vulture.LeftHarpoon, bladeSharpnessRatio: 0.5f));
        Assert.True(vulture.LeftHarpoon.IsFired);

        // Sharp blade (sharpness 1.6) cleanly severs the harpoon cable
        Assert.True(outpostEngine.TrySeverHarpoonCable(ref vulture.LeftHarpoon, bladeSharpnessRatio: 1.6f));
        Assert.False(vulture.LeftHarpoon.IsFired);
        Assert.Equal(1, outpostEngine.TotalHarpoonCablesSevered);
    }
}
