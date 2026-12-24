using System;
using System.Numerics;
using Chimera.Core.Combat;
using Chimera.Core.Common;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Combat;
using Chimera.Core.Micro.Magic;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Traversal;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class PhaseEPillars567Tests
{
    private sealed class FlatFloorVoxelVolume : IVoxelVolume
    {
        private readonly int _floorY;
        private readonly Voxel _floorVoxel;

        public FlatFloorVoxelVolume(int floorY = 10, MaterialId material = MaterialId.RockLimestone)
        {
            _floorY = floorY;
            _floorVoxel = Voxel.CreateSolid(material);
        }

        public Voxel GetVoxel(int x, int y, int z) => y <= _floorY ? _floorVoxel : Voxel.Air;
    }

    // =========================================================================
    // 1. HeroTraversalCombatEngine (Pillar 7A: CD-1..CD-4 & R1..R3)
    // =========================================================================

    [Fact]
    public void HeroTraversalCombat_CD1_VoxelAnchorShearRetention_HoldsGraniteAndTearsOutOfSand()
    {
        var engine = new HeroTraversalCombatEngine();
        var granite = Voxel.CreateSolid(MaterialId.RockGranite);
        var sand = Voxel.CreateSolid(MaterialId.SoilSand);

        var graniteGrapple = new GrappleHookState
        {
            Phase = GrapplePhase.Anchored,
            BiteDepthM = 0.045f,
            HoldStrengthN = 20000.0f,
            AnchorMaterial = MaterialId.RockGranite,
        };
        var graniteRes = engine.EvaluateVoxelAnchorShearRetention(in granite, ref graniteGrapple, appliedTensionN: 180.0f);
        Assert.Equal((byte)1, graniteRes.Retained);
        Assert.Equal((byte)0, graniteRes.ToreOut);
        Assert.True(graniteGrapple.IsAnchored);

        var sandGrapple = new GrappleHookState
        {
            Phase = GrapplePhase.Anchored,
            BiteDepthM = 0.025f,
            HoldStrengthN = 20000.0f,
            AnchorMaterial = MaterialId.SoilSand,
        };
        var sandRes = engine.EvaluateVoxelAnchorShearRetention(in sand, ref sandGrapple, appliedTensionN: 1500.0f);
        Assert.Equal((byte)0, sandRes.Retained);
        Assert.Equal((byte)1, sandRes.ToreOut);
        Assert.False(sandGrapple.IsAnchored);

        var telemetry = engine.BuildTelemetry(1UL, in sandGrapple, ClimberState.Fresh, ClimbOutcome.NotClimbing);
        Assert.Equal(1, telemetry.GrappleShearRipOutCount);
    }

    [Fact]
    public void HeroTraversalCombat_CD2_SkyStoneDiscoveryAndAltitudeLockedSpringLift()
    {
        var engine = new HeroTraversalCombatEngine();
        var world = new VoxelWorld();
        var probeOrigin = new Vector3(12.0f, 36.0f, 12.0f);

        bool found = engine.ScanOrSeedSubterraneanSkyStoneVein(
            world,
            probeOrigin,
            surfaceElevationY: 36,
            worldSeed: 0x3249654f4f44954UL,
            seedProceduralVeinIfMissing: true);

        Assert.True(found);
        Assert.Equal((byte)1, engine.SkyStoneState.VeinLocated);
        var veinVoxel = world.GetVoxel(
            engine.SkyStoneState.NearestVeinX,
            engine.SkyStoneState.NearestVeinY,
            engine.SkyStoneState.NearestVeinZ);
        Assert.Equal(MaterialId.OreSkyStone, veinVoxel.Material);

        // Before unlock, spring force must be 0 even with shutter open
        engine.ConfigureGliderAndSkyStone(deployed: true, shutterOpen01: 1.0f, equilibriumY: 60.0f);
        Assert.Equal(0.0f, HeroTraversalCombatEngine.EvaluateAltitudeLockedSkyStoneForceY(in engine.SkyStoneState, 40.0f, 1.0f));

        // Partial discovery does not unlock; reaching 1.0 unlocks harness
        Assert.False(engine.RecordSkyStoneOreDiscovery(3.5f, 0.5f, equilibriumAltitudeY: 60.0f));
        Assert.True(engine.RecordSkyStoneOreDiscovery(4.0f, 0.5f, equilibriumAltitudeY: 60.0f));
        Assert.Equal((byte)1, engine.SkyStoneState.HarnessUnlocked);

        // F_y = k_mag * (Y_eq - y) * shutter
        float forceBelow = HeroTraversalCombatEngine.EvaluateAltitudeLockedSkyStoneForceY(in engine.SkyStoneState, 45.0f, 0.5f);
        float forceAbove = HeroTraversalCombatEngine.EvaluateAltitudeLockedSkyStoneForceY(in engine.SkyStoneState, 75.0f, 1.0f);
        float forceClosed = HeroTraversalCombatEngine.EvaluateAltitudeLockedSkyStoneForceY(in engine.SkyStoneState, 45.0f, 0.0f);

        Assert.True(forceBelow > 0.0f);
        Assert.True(forceAbove < 0.0f);
        Assert.Equal(0.0f, forceClosed);

        var env = new EnvironmentalRenderState(290.0f, 0.0f, 0.0f, 0.0f, false, 0.0f, ThermalUpdraftVelocityY: 2.0f);
        engine.StepGliderAndSkyStone(world, in env, new Vector3(12.0f, 45.0f, 12.0f), new Vector3(8.0f, 0.0f, 0.0f), HeroTraversalCombatEngine.TickSeconds);
        Assert.True(engine.SkyStoneState.LastMagneticForceYNewtons > 0.0f);
    }

    [Fact]
    public void HeroTraversalCombat_CD3_CombatGrappleWallSlamAndBossGauntletParryFinisher()
    {
        var engine = new HeroTraversalCombatEngine();
        engine.Reset(new Vector3(8.0f, 10.0f, 8.0f));
        var world = new VoxelWorld();

        // Build a sandstone wall at x = 14 (vulnerable to high-momentum body slam fracture)
        for (int y = 8; y <= 14; y++)
        {
            for (int z = 5; z <= 11; z++)
            {
                world.SetVoxel(14, y, z, Voxel.CreateSolid(MaterialId.RockSandstone));
            }
        }

        engine.RespawnCombatTarget(new Vector3(11.0f, 10.5f, 8.0f), maxHp: 180.0f, massKg: 85.0f);
        Assert.True(engine.TryAttachCombatGrapple());
        Assert.Equal((byte)1, engine.CombatTarget.IsGrappled);

        bool thrown = engine.ReleaseCombatGrappleThrow(Vector3.UnitX, throwImpulseNs: 1400.0f, out Vector3 recoil);
        Assert.True(thrown);
        Assert.True(recoil.X < 0.0f);
        Assert.Equal((byte)1, engine.CombatTarget.IsThrown);

        int totalMutations = 0;
        for (int t = 0; t < 40; t++)
        {
            totalMutations += engine.StepCombatGrappleTarget(world, new Vector3(8.0f, 10.0f, 8.0f), Vector3.Zero, HeroTraversalCombatEngine.TickSeconds);
            if (engine.CombatTarget.IsThrown == 0)
            {
                break;
            }
        }

        Assert.True(totalMutations > 0 || engine.CombatTarget.WallSlamFractureCount > 0, "Wall-slam should fracture/deform voxel wall.");
        Assert.True(engine.CombatTarget.LastWallSlamDamage > 0.0f);
        Assert.True(engine.CombatTarget.Hp < engine.CombatTarget.MaxHp);

        // Boss Gauntlet: advance to Windup -> ActiveStrike, parry cleanly, execute counter/finisher
        int parryCountBefore = 0;
        bool executedCounterOrFinisher = false;
        for (ulong tick = 1; tick <= 320; tick++)
        {
            if (engine.BossArena.ActionPhase == BossGauntletActionPhase.Windup && engine.BossArena.PhaseTimerTicks <= 2)
            {
                engine.TriggerHeroParry(tick);
            }

            engine.StepBossGauntlet(tick, new Vector3(8.0f, 10.0f, 8.0f), HeroTraversalCombatEngine.TickSeconds);

            var tel = engine.BuildTelemetry(tick, default, ClimberState.Fresh, ClimbOutcome.NotClimbing);
            parryCountBefore = Math.Max(parryCountBefore, tel.TotalParriesSucceeded);

            if (tel.CounterWindowTicksRemaining > 0 || tel.BossFinisherVulnerable != 0)
            {
                if (engine.ExecuteHeroCounterOrFinisher(tick, baseWeaponDamage: 75.0f))
                {
                    executedCounterOrFinisher = true;
                }
            }
        }

        Assert.True(parryCountBefore >= 1, "At least one boss swing should be parried.");
        Assert.True(executedCounterOrFinisher, "Parry counter window or finisher should execute.");
        Assert.True(engine.BossArena.Core.CurrentHp < engine.BossArena.Core.MaxHp);
    }

    [Fact]
    public void HeroTraversalCombat_CD4_WindDeflectedCryoRuneFreezesWaterAndInjectsPhysicsLattice()
    {
        var engine = new HeroTraversalCombatEngine();
        engine.Reset(new Vector3(4.0f, 12.0f, 4.0f));

        var primary = new SimRuneCoreRecord
        {
            RuneCoreId = 1,
            Element = ElementalInjectionKind.Cryo,
            DeliveryShape = RuneDeliveryShape.Projectile,
            BasePower = 45.0f,
            EnergyCost = 10.0f,
            RangeMeters = 40.0f,
            CastDurationTicks = 12,
        };
        var modifier = new SimRuneCoreRecord
        {
            RuneCoreId = 2,
            Element = ElementalInjectionKind.Fire,
            DeliveryShape = RuneDeliveryShape.Arc,
            BasePower = 30.0f,
            EnergyCost = 8.0f,
            RangeMeters = 32.0f,
            CastDurationTicks = 10,
        };
        var catalyst = new SimRuneCoreRecord
        {
            RuneCoreId = 3,
            Element = ElementalInjectionKind.Lightning,
            DeliveryShape = RuneDeliveryShape.Nova,
            BasePower = 40.0f,
            EnergyCost = 6.0f,
            RangeMeters = 50.0f,
            CastDurationTicks = 8,
        };

        engine.SetRuneLoadout(in primary, in modifier, in catalyst);
        Assert.Equal(RuneSynergyKind.SteamShock, engine.RuneLoadout.LastMerged.Synergy);

        // Place a water pool ahead along +Z at y = 7..9, z = 18..28 so the bolt flies long enough for clear crosswind deflection
        var world = new VoxelWorld();
        for (int x = 2; x <= 12; x++)
        {
            for (int z = 18; z <= 28; z++)
            {
                world.SetVoxel(x, 7, z, Voxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 255, temperatureK: 293));
                world.SetVoxel(x, 8, z, Voxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 255, temperatureK: 293));
                world.SetVoxel(x, 9, z, Voxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 255, temperatureK: 293));
            }
        }

        // Seed matching UniversalPhysicsEngine lattice with liquid water cells
        var lattice = new UniversalPhysicsEngine(16, 16, 16);
        Vector3 latticeOrigin = new(0.0f, 0.0f, 16.0f);
        for (int y = 5; y <= 12; y++)
        {
            for (int z = 0; z <= 15; z++)
            {
                for (int x = 2; x <= 12; x++)
                {
                    lattice.SetCell(x, y, z, new UniversalCellState((ushort)MaterialId.LiquidWater, UniversalCellPhase.Liquid, 4, 293));
                }
            }
        }

        // Pure Cryo+Cryo cast so Cryo freezes water without Fire secondary re-melting it
        engine.SetRuneLoadout(in primary, in primary, in catalyst);
        Assert.True(engine.TryCastMergedRuneProjectile(
            muzzlePosition: new Vector3(4.5f, 16.0f, 2.0f),
            aimDirection: Vector3.Normalize(new Vector3(0.0f, -0.18f, 1.0f)),
            muzzleSpeedMs: 24.0f));

        // Apply strong +X crosswind so projectile visibly deflects in X while descending onto water
        var env = new EnvironmentalRenderState(285.0f, 0.0f, 0.0f, 0.0f, false, 0.0f, WindVelocityX: 28.0f, WindVelocityZ: 0.0f);
        Span<ElementalProjectileRenderItem> projRender = stackalloc ElementalProjectileRenderItem[4];

        float maxObservedX = 4.5f;
        int mutations = 0;
        for (ulong t = 1; t <= 75; t++)
        {
            int count = engine.CopyActiveProjectiles(projRender);
            if (count > 0)
            {
                maxObservedX = MathF.Max(maxObservedX, projRender[0].Position.X);
            }

            mutations += engine.StepElementalProjectiles(world, lattice, latticeOrigin, in env, t, HeroTraversalCombatEngine.TickSeconds);
        }

        Assert.True(maxObservedX > 4.65f, $"Strong crosswind should deflect projectile in +X (maxX={maxObservedX:F3}).");
        Assert.True(mutations > 0, "Cryo projectile should mutate water cells into ice.");

        var tel = engine.BuildTelemetry(75UL, default, ClimberState.Fresh, ClimbOutcome.NotClimbing);
        Assert.True(tel.FrozenWaterCellsTotal > 0);
        Assert.True(tel.LatticeInjectionsTotal > 0);

        bool foundIceInWorld = false;
        for (int x = 2; x <= 12 && !foundIceInWorld; x++)
        {
            for (int z = 18; z <= 28 && !foundIceInWorld; z++)
            {
                if (world.GetVoxel(x, 7, z).Material == MaterialId.SolidIce ||
                    world.GetVoxel(x, 8, z).Material == MaterialId.SolidIce ||
                    world.GetVoxel(x, 9, z).Material == MaterialId.SolidIce)
                {
                    foundIceInWorld = true;
                }
            }
        }
        Assert.True(foundIceInWorld, "Cryo bolt must freeze LiquidWater voxels into walkable SolidIce.");
    }

    [Fact]
    public void HeroTraversalCombat_SteadyState_ZeroHeapAllocations()
    {
        var engine = new HeroTraversalCombatEngine();
        engine.Reset(new Vector3(16.0f, 20.0f, 16.0f));
        engine.RecordSkyStoneOreDiscovery(10.0f, 1.0f, 30.0f);
        engine.ConfigureGliderAndSkyStone(true, 0.75f, 30.0f);

        var world = new VoxelWorld();
        var lattice = new UniversalPhysicsEngine(8, 8, 8);
        var env = new EnvironmentalRenderState(290.0f, 0.0f, 0.0f, 0.0f, false, 0.0f, WindVelocityX: 4.0f);
        var grapple = new GrappleHookState();
        var climber = ClimberState.Fresh;
        Span<ElementalProjectileRenderItem> renderBuf = stackalloc ElementalProjectileRenderItem[8];

        for (ulong i = 0; i < 60; i++)
        {
            _ = engine.StepTick(i, world, lattice, Vector3.Zero, in env, new Vector3(16.0f, 20.0f, 16.0f), Vector3.UnitZ);
            _ = engine.CopyActiveProjectiles(renderBuf);
            _ = engine.BuildTelemetry(i, in grapple, in climber, ClimbOutcome.NotClimbing);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong i = 60; i < 560; i++)
        {
            _ = engine.StepTick(i, world, lattice, Vector3.Zero, in env, new Vector3(16.0f, 20.0f, 16.0f), Vector3.UnitZ);
            _ = engine.CopyActiveProjectiles(renderBuf);
            _ = engine.BuildTelemetry(i, in grapple, in climber, ClimbOutcome.NotClimbing);
        }

        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        Assert.Equal(0, allocDelta);
    }

    // =========================================================================
    // 2. MobileCrabPlatformEngine (Pillar 5)
    // =========================================================================

    [Fact]
    public void MobileCrabPlatform_BuildSculptTransformAndArticulatedRoaming()
    {
        var world = new FlatFloorVoxelVolume(floorY: 10, MaterialId.RockLimestone);
        var startPos = new Vector3(20.0f, 14.0f, 20.0f);
        var crab = new MobileCrabPlatformEngine(
            seed: 0x3249654f4f44954UL,
            startBodyCenterWorld: startPos,
            startHeadingRad: 0.25f,
            world: world);

        Assert.InRange(crab.LegCount, 4, MobileCrabPlatformEngine.MaxLegs);
        Assert.True(crab.CarapaceChunk.NonAirCount > 0);
        Assert.True(crab.TotalCarapaceMassKg > 0.0f);

        // Rigid transform round-trip
        var localSample = new Vector3(3.25f, 2.5f, 4.75f);
        Vector3 worldSample = crab.LocalToWorld(localSample);
        Vector3 roundTrip = crab.WorldToLocal(worldSample);
        Assert.True(Vector3.Distance(localSample, roundTrip) < 1e-4f);

        // Voxel placement and base spine removal protection
        float massBeforePlace = crab.TotalCarapaceMassKg;
        int versionBeforePlace = crab.EditVersion;
        Assert.False(crab.TryRemoveCarapaceVoxel(2, MobileCrabPlatformEngine.CarapaceFloorY, 2));
        Assert.True(crab.TryPlaceCarapaceVoxel(3, MobileCrabPlatformEngine.CarapaceFloorY + 1, 3, MaterialId.RockGranite));
        Assert.True(crab.TotalCarapaceMassKg > massBeforePlace);
        Assert.True(crab.EditVersion > versionBeforePlace);

        // 12.5 cm micro-voxel sculpting & pool sync
        Assert.True(crab.TrySetCarapaceMicroVoxel(3, MobileCrabPlatformEngine.CarapaceFloorY + 1, 3, 2, 3, 4, solid: false));
        Assert.True(crab.TryGetCarapaceMicroBrick(3, MobileCrabPlatformEngine.CarapaceFloorY + 1, 3, out var brick));
        Assert.False(brick.GetSubVoxel(2, 3, 4));
        Assert.Equal(1, crab.CarvedBrickCount);

        var brickPool = new CopyOnWriteMicroBrickPool();
        crab.SyncCarvedBricksToPool(brickPool);
        Assert.True(brickPool.TryGetBrick(3, MobileCrabPlatformEngine.CarapaceFloorY + 1, 3, out var syncedBrick, out var syncedMat));
        Assert.False(syncedBrick.GetSubVoxel(2, 3, 4));
        Assert.Equal(MaterialId.RockGranite, syncedMat);

        // Articulated roaming toward a target
        crab.SetRoamingTarget(new Vector3(45.0f, 14.0f, 35.0f));
        bool sawSwingLeg = false;
        for (ulong tick = 0; tick < 240; tick++)
        {
            crab.Step(tick, world);
            var legs = crab.Legs;
            for (int i = 0; i < legs.Length; i++)
            {
                if (legs[i].IsPlanted == 0)
                {
                    sawSwingLeg = true;
                }
            }
        }

        Assert.True(sawSwingLeg, "Crab gait should cycle legs through swing phase while roaming.");
        Assert.True(Vector3.Distance(crab.BodyCenterWorld, startPos) > 1.0f, "Crab should translate toward target.");
        Assert.Equal(240UL, crab.CurrentSnapshot.MicroTick);
        Assert.Equal(crab.LegCount, crab.CurrentSnapshot.LegCount);
        Assert.True(crab.TryRemoveCarapaceVoxel(3, MobileCrabPlatformEngine.CarapaceFloorY + 1, 3));
    }

    [Fact]
    public void MobileCrabPlatform_Step_SteadyState_ZeroHeapAllocations()
    {
        var world = new FlatFloorVoxelVolume(floorY: 10);
        var crab = new MobileCrabPlatformEngine(0x1234UL, new Vector3(10.0f, 14.0f, 10.0f), world: world);
        crab.SetRoamingTarget(new Vector3(80.0f, 14.0f, 80.0f));

        for (ulong tick = 0; tick < 60; tick++)
        {
            crab.Step(tick, world);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong tick = 60; tick < 560; tick++)
        {
            crab.Step(tick, world);
            _ = crab.CurrentSnapshot;
        }

        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        Assert.Equal(0, allocDelta);
    }

    // =========================================================================
    // 3. FlyingMountEngine (Pillar 5/7)
    // =========================================================================

    [Fact]
    public void FlyingMount_MountDismountThermalSoaringAndAerodynamicSteering()
    {
        var anchor = new Vector3(0.0f, 80.0f, 0.0f);
        var engine = new FlyingMountEngine(0x3249654f4f44954UL, anchor);
        var world = new FlatFloorVoxelVolume(floorY: 10);
        var weather = new DfAtmosphericWeatherEngine(16, 16);

        int rayIdx = engine.SpawnMount(FlyingMountKind.NomadSkyRay, new Vector3(0.0f, 95.0f, 0.0f), headingRad: 0.0f);
        int wyvernIdx = engine.SpawnMount(FlyingMountKind.CavernWyvern, new Vector3(20.0f, 100.0f, 0.0f), headingRad: 1.0f);
        int gliderIdx = engine.SpawnMount(FlyingMountKind.ThermalGlider, new Vector3(-20.0f, 95.0f, 0.0f), headingRad: 0.5f);

        Assert.Equal(0, rayIdx);
        Assert.Equal(1, wyvernIdx);
        Assert.Equal(2, gliderIdx);
        Assert.Equal(3, engine.MountCount);
        Assert.True(engine.ThermalCount > 0);
        Assert.Equal(rayIdx, engine.FindNearestMount(new Vector3(1.0f, 95.0f, 1.0f), 10.0f));

        // Verify thermal updraft column produces positive vertical airflow inside column
        ref readonly var thermal0 = ref engine.Thermals[0];
        Vector3 inThermalPos = new(thermal0.CenterXZ.X, (thermal0.BaseY + thermal0.CeilingY) * 0.5f, thermal0.CenterXZ.Y);
        float updraft = engine.SampleThermalUpdraft(inThermalPos, stratigraphy: null, weather: weather, microTick: 10UL, out _);
        Assert.True(updraft > 0.5f, $"Expected positive updraft inside thermal column, got {updraft:F3}.");

        // Rider mounting increases total mass and transfers steering to PlayerInput
        float unmountedMass = engine.Mounts[rayIdx].TotalMassKg;
        Assert.True(engine.TryMountRider(rayIdx, riderEntityId: 42u, riderMassKg: 80.0f));
        Assert.Equal((byte)1, engine.Mounts[rayIdx].HasRider);
        Assert.Equal(FlyingMountSteeringMode.PlayerInput, engine.Mounts[rayIdx].SteeringMode);
        Assert.Equal(unmountedMass + 80.0f, engine.Mounts[rayIdx].TotalMassKg, precision: 3);

        // Active flapping + right yaw turn builds lift, banks, turns, and drains stamina
        float initialHeading = engine.Mounts[rayIdx].HeadingRad;
        float initialStamina = engine.Mounts[rayIdx].Stamina01;
        engine.SetMountInput(rayIdx, new FlyingMountInput { SteerYaw = 0.8f, Pitch = 0.35f, Flap = 1, Boost = 1 });
        for (ulong t = 0; t < 90; t++)
        {
            engine.Step(t, world, stratigraphy: null, weather: weather);
        }

        ref readonly var mountedAfterFlap = ref engine.Mounts[rayIdx];
        Assert.True(mountedAfterFlap.LiftForceN > 0.0f);
        Assert.True(MathF.Abs(mountedAfterFlap.BankRad) > 0.05f);
        Assert.NotEqual(initialHeading, mountedAfterFlap.HeadingRad);
        Assert.True(mountedAfterFlap.Stamina01 < initialStamina);

        // Folded dive recovers stamina and lowers lift
        float staminaBeforeDive = mountedAfterFlap.Stamina01;
        engine.SetMountInput(rayIdx, new FlyingMountInput { FoldWings = 1 });
        for (ulong t = 90; t < 150; t++)
        {
            engine.Step(t, world, stratigraphy: null, weather: weather);
        }
        Assert.True(engine.Mounts[rayIdx].Stamina01 > staminaBeforeDive);
        Assert.Equal(0.0f, engine.Mounts[rayIdx].LiftForceN);

        // Waypoint & dismount restore
        Assert.True(engine.SetWaypoint(wyvernIdx, new Vector3(120.0f, 115.0f, 80.0f)));
        Assert.Equal(FlyingMountSteeringMode.Waypoint, engine.Mounts[wyvernIdx].SteeringMode);

        Vector3 seatPos = engine.GetRiderSeatWorldPosition(rayIdx);
        Assert.True(engine.TryDismountRider(rayIdx, out Vector3 dismountPos));
        Assert.Equal((byte)0, engine.Mounts[rayIdx].HasRider);
        Assert.True(dismountPos.Y > seatPos.Y);
    }

    [Fact]
    public void FlyingMount_Step_SteadyState_ZeroHeapAllocations()
    {
        var engine = new FlyingMountEngine(0x999UL, new Vector3(0.0f, 80.0f, 0.0f));
        var world = new FlatFloorVoxelVolume(floorY: 10);
        var weather = new DfAtmosphericWeatherEngine(8, 8);
        engine.SpawnMount(FlyingMountKind.NomadSkyRay, new Vector3(0.0f, 95.0f, 0.0f));
        engine.SpawnMount(FlyingMountKind.CavernWyvern, new Vector3(15.0f, 100.0f, 0.0f));

        for (ulong t = 0; t < 60; t++)
        {
            engine.Step(t, world, stratigraphy: null, weather: weather);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 60; t < 560; t++)
        {
            engine.Step(t, world, stratigraphy: null, weather: weather);
        }

        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        Assert.Equal(0, allocDelta);
    }

    // =========================================================================
    // 4. QuantumFoveatedLodScorer (Pillar 6)
    // =========================================================================

    [Fact]
    public void QuantumFoveatedLodScorer_GazeConeSaccadeSuppressionAndBatchSorting()
    {
        var observer = QuantumFoveatedObserverState.Create(
            position: new Vector3(8.0f, 8.0f, 8.0f),
            forward: new Vector3(0.0f, 0.0f, 1.0f),
            angularVelocityRadPerSec: 0.0f);

        Assert.True(observer.FovealConeHalfAngleDeg < 5.0f);

        // Dead-ahead close chunk (coord 0,0,2 -> center z=40m, ahead along +Z)
        var fovealCoord = new ChunkCoord(0, 0, 2);
        // Mid-periphery (edge eccentricity ~19.8 deg: center (40,8,56), dist=57.7m, half-angle=13.9 deg)
        var midCoord = new ChunkCoord(2, 0, 3);
        // Outer periphery (behind observer: z=-40m)
        var peripheralCoord = new ChunkCoord(0, 0, -3);

        var fovealRes = QuantumFoveatedLodScorer.ScoreChunk(in observer, fovealCoord);
        var midRes = QuantumFoveatedLodScorer.ScoreChunk(in observer, midCoord);
        var peripheralRes = QuantumFoveatedLodScorer.ScoreChunk(in observer, peripheralCoord);

        Assert.Equal(FoveatedLodTier.FovealFullQef, fovealRes.Tier);
        Assert.Equal((byte)1, fovealRes.IsInFovealCone);
        Assert.Equal((byte)1, fovealRes.EnableMicroVoxelDetail);
        Assert.Equal((byte)0, fovealRes.EnableLevel2OctreeCollapse);
        Assert.Equal(1.0f, fovealRes.CollapseResidualMultiplier);

        Assert.Equal(FoveatedLodTier.Mid, midRes.Tier);
        Assert.Equal((byte)0, midRes.IsInFovealCone);

        Assert.Equal(FoveatedLodTier.PeripheralCoarse, peripheralRes.Tier);
        Assert.Equal((byte)1, peripheralRes.EnableLevel2OctreeCollapse);
        Assert.Equal((byte)2, QuantumFoveatedLodScorer.ToDetailLevel(peripheralRes.Tier));
        Assert.True(fovealRes.PriorityScore > midRes.PriorityScore);
        Assert.True(midRes.PriorityScore > peripheralRes.PriorityScore);

        // Rapid saccadic head turn demotes even the dead-ahead chunk out of FovealFullQef
        float saccadeVel = QuantumFoveatedLodScorer.ComputeAngularVelocityRadPerSec(
            new Vector3(0.0f, 0.0f, 1.0f),
            Vector3.Normalize(new Vector3(0.15f, 0.0f, 1.0f)),
            deltaMicroTicks: 1UL);
        Assert.True(saccadeVel > QuantumFoveatedLodScorer.DefaultSaccadeAngularThresholdRadPerSec);

        var saccadeObserver = QuantumFoveatedObserverState.Create(
            position: new Vector3(8.0f, 8.0f, 8.0f),
            forward: new Vector3(0.0f, 0.0f, 1.0f),
            angularVelocityRadPerSec: saccadeVel);
        var saccadeRes = QuantumFoveatedLodScorer.ScoreChunk(in saccadeObserver, fovealCoord);
        Assert.NotEqual(FoveatedLodTier.FovealFullQef, saccadeRes.Tier);
        Assert.True(saccadeRes.PriorityScore < fovealRes.PriorityScore);
        Assert.True(saccadeRes.AngularVelocityPenalty > 0.5f);

        // Batch scoring sorts strictly descending by PriorityScore
        Span<ChunkCoord> batchCoords = stackalloc ChunkCoord[3] { peripheralCoord, midCoord, fovealCoord };
        Span<QuantumFoveatedLodResult> batchResults = stackalloc QuantumFoveatedLodResult[3];
        Span<int> sortedOrder = stackalloc int[3];
        Span<ulong> sortScratch = stackalloc ulong[3];

        int scored = QuantumFoveatedLodScorer.ScoreChunksBatch(in observer, batchCoords, batchResults, sortedOrder, sortScratch);
        Assert.Equal(3, scored);
        Assert.Equal(2, sortedOrder[0]); // fovealCoord
        Assert.Equal(1, sortedOrder[1]); // midCoord
        Assert.Equal(0, sortedOrder[2]); // peripheralCoord

        // QEF octant collapse scales residual threshold by FoveatedLodTier
        Span<QefOctreeCell> octant = stackalloc QefOctreeCell[8];
        Vector3 n0 = Vector3.Normalize(new Vector3(0.0f, 1.0f, 0.0f));
        Vector3 n1 = Vector3.Normalize(new Vector3(0.18f, 1.0f, 0.0f));
        for (int i = 0; i < 4; i++) octant[i].AddPlane(new Vector3(i & 1, 0.0f, (i >> 1) & 1), in n0);
        for (int i = 4; i < 8; i++) octant[i].AddPlane(new Vector3(i & 1, 0.12f, (i >> 1) & 1), in n1);

        bool fovealCollapsed = QuantumFoveatedLodScorer.TryCollapseOctantForTier(
            octant, FoveatedLodTier.FovealFullQef, baseResidualThreshold: 0.004f, coarseResidualScale: 8.0f, out _, out _, out float resFoveal);
        bool coarseCollapsed = QuantumFoveatedLodScorer.TryCollapseOctantForTier(
            octant, FoveatedLodTier.PeripheralCoarse, baseResidualThreshold: 0.004f, coarseResidualScale: 8.0f, out _, out _, out float resCoarse);

        Assert.Equal(resFoveal, resCoarse, precision: 5);
        Assert.False(fovealCollapsed);
        Assert.True(coarseCollapsed);
    }

    [Fact]
    public void QuantumFoveatedLodScorer_SteadyState_ZeroHeapAllocations()
    {
        var observer = QuantumFoveatedObserverState.Create(new Vector3(8.0f, 8.0f, 8.0f), Vector3.UnitZ);
        Span<ChunkCoord> coords = stackalloc ChunkCoord[8];
        for (int i = 0; i < coords.Length; i++)
        {
            coords[i] = new ChunkCoord(i - 4, 0, i + 1);
        }
        Span<QuantumFoveatedLodResult> results = stackalloc QuantumFoveatedLodResult[8];
        Span<int> sortedOrder = stackalloc int[8];
        Span<ulong> sortScratch = stackalloc ulong[8];

        for (int i = 0; i < 100; i++)
        {
            _ = QuantumFoveatedLodScorer.ScoreChunksBatch(in observer, coords, results, sortedOrder, sortScratch);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            _ = QuantumFoveatedLodScorer.ScoreChunksBatch(in observer, coords, results, sortedOrder, sortScratch);
            _ = QuantumFoveatedLodScorer.ComputeAngularVelocityRadPerSec(Vector3.UnitZ, Vector3.UnitX, 1UL);
        }

        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        Assert.Equal(0, allocDelta);
    }
}
