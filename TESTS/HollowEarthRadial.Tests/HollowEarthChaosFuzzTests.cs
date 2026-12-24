using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Staging.HollowEarthRadial;
using Xunit;

namespace HollowEarthRadial.Tests;

public sealed class HollowEarthChaosFuzzTests
{
    [Fact]
    public void HollowEarth_MiningPlacementCombatAndEcology_WorkOnFloorWallAndCeiling()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 20.0f,
            outerRadius: 28.0f,
            reliefAmplitude: 0.0f,
            soilLayerThickness: 2.0f,
            bedrockLayerThickness: 2.5f,
            cavernThreshold: 0.0f);

        (Vector3 dir, int mineX, int mineY, int mineZ, int placeX, int placeY, int placeZ, int outStepX, int outStepY, int outStepZ)[] hemispheres =
        {
            // -Y Floor: shell starts around y = -20..-21; outward is -Y
            (-Vector3.UnitY, 0, -21, 0, 2, -19, 0, 0, -1, 0),
            // +X Wall: shell starts around x = +20; outward is +X
            (Vector3.UnitX, 20, 0, 0, 19, 2, 0, 1, 0, 0),
            // +Y Ceiling: shell starts around y = +20; outward is +Y
            (Vector3.UnitY, 0, 20, 0, 2, 19, 0, 0, 1, 0)
        };

        var weakStriker = new StrikerGeometry(
            massKg: 0.05f,
            velocityMs: 1.0f,
            contactAreaMm2: 200.0f,
            sharpnessRatio: 0.05f,
            strikerMaterial: MaterialId.MetalCopper);

        var heavyPickaxe = StrikerGeometry.CreatePickaxe(
            massKg: 3.5f,
            velocityMs: 22.0f,
            tipAreaMm2: 1.5f,
            sharpnessRatio: 1.15f,
            strikerMaterial: MaterialId.MetalSteel);

        foreach (var h in hemispheres)
        {
            var loop = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: h.dir);

            // 1. Mining check: no magical deletion on weak striker against Granite, and RockSlade is indestructible.
            Assert.True(loop.World.SetVoxel(h.mineX, h.mineY, h.mineZ, Voxel.CreateSolid(MaterialId.RockGranite)));
            loop.FluidSimulator.SetSolid(h.mineX, h.mineY, h.mineZ, MaterialId.RockGranite);

            bool weakMined = loop.TryMineVoxel(h.mineX, h.mineY, h.mineZ, in weakStriker, out VoxelExcavationOutcome weakOutcome, out _);
            Assert.False(weakMined, $"Weak striker must NOT magically delete RockGranite on {h.dir}.");
            Assert.Equal(DfStrikeResultType.Deflected, weakOutcome.StrikeType);
            Assert.True(loop.World.GetVoxel(h.mineX, h.mineY, h.mineZ).IsSolid);

            // Indestructible bedrock check
            int bedrockX = h.mineX + (h.outStepX * 6);
            int bedrockY = h.mineY + (h.outStepY * 6);
            int bedrockZ = h.mineZ + (h.outStepZ * 6);
            Assert.Equal(MaterialId.RockSlade, loop.World.GetVoxel(bedrockX, bedrockY, bedrockZ).Material);
            Assert.False(loop.TryMineVoxel(bedrockX, bedrockY, bedrockZ, in heavyPickaxe, out _, out _),
                $"RockSlade bedrock must remain indestructible on {h.dir}.");

            // Heavy pickaxe fractures RockGranite (within <= 8 kinetic strikes) and updates FluidSimulator.
            bool excavated = false;
            for (int strike = 0; strike < 8 && !excavated; strike++)
            {
                excavated = loop.TryMineVoxel(h.mineX, h.mineY, h.mineZ, in heavyPickaxe, out _, out MaterialId minedMat);
                if (excavated)
                {
                    Assert.Equal(MaterialId.RockGranite, minedMat);
                }
            }
            Assert.True(excavated, $"Heavy pickaxe should excavate RockGranite on {h.dir}.");
            Assert.False(loop.World.GetVoxel(h.mineX, h.mineY, h.mineZ).IsSolid);
            Assert.False(loop.FluidSimulator.GetCell(h.mineX, h.mineY, h.mineZ).IsSolid);

            // 2. Placement + structural scanner check:
            // Place a Limestone block on the shell surface, then build an unsupported 3-voxel SoilLoam cantilever
            // along a tangent axis so Tick() wakes RadialStructuralScanner and collapses the over-span overhang radially outward.
            Assert.True(loop.TryPlaceVoxel(h.placeX, h.placeY, h.placeZ, MaterialId.RockLimestone));
            Assert.Equal(MaterialId.RockLimestone, loop.World.GetVoxel(h.placeX, h.placeY, h.placeZ).Material);

            int anchorX = h.placeX - h.outStepX;
            int anchorY = h.placeY - h.outStepY;
            int anchorZ = h.placeZ - h.outStepZ;
            Assert.True(loop.TryPlaceVoxel(anchorX, anchorY, anchorZ, MaterialId.RockGranite));
            // Extend 3 voxels tangentially along +Z (exceeds SoilLoam MaxUnsupportedSpan ~1.46).
            Assert.True(loop.TryPlaceVoxel(anchorX, anchorY, anchorZ + 1, MaterialId.SoilLoam));
            Assert.True(loop.TryPlaceVoxel(anchorX, anchorY, anchorZ + 2, MaterialId.SoilLoam));
            Assert.True(loop.TryPlaceVoxel(anchorX, anchorY, anchorZ + 3, MaterialId.SoilLoam));

            // 3. Ecology + Combat check on this hemisphere:
            // Spawn a ManaGrazer and a Predator nearby on the same hemisphere.
            Vector3 grazerDir = Vector3.Normalize(h.dir + new Vector3(0.0f, 0.0f, -0.15f));
            Vector3 predDir = Vector3.Normalize(h.dir + new Vector3(0.0f, 0.0f, -0.32f));
            if (MathF.Abs(Vector3.Dot(h.dir, Vector3.UnitZ)) > 0.9f)
            {
                grazerDir = Vector3.Normalize(h.dir + new Vector3(0.15f, 0.0f, 0.0f));
                predDir = Vector3.Normalize(h.dir + new Vector3(0.32f, 0.0f, 0.0f));
            }

            int grazerIdx = loop.SpawnEntity(HollowEarthEntityRole.ManaGrazer, grazerDir, health: 100.0f, massKg: 55.0f);
            int predIdx = loop.SpawnEntity(HollowEarthEntityRole.Predator, predDir, health: 120.0f, massKg: 85.0f);
            Assert.True(grazerIdx >= 0 && predIdx >= 0);

            Vector3 initialPredPos = loop.GetEntity(predIdx).Body.Position;
            float initialSeparation = (loop.GetEntity(grazerIdx).Body.Position - initialPredPos).Length();

            int totalCaveIns = 0;
            for (ulong t = 0; t < 90; t++)
            {
                HollowEarthTickSummary summary = loop.Tick(t, HollowEarthPlayerInput.Idle);
                totalCaveIns += summary.CaveInCount;
            }

            Assert.True(totalCaveIns >= 1, $"Expected structural overhang on {h.dir} to trigger radial cave-in.");
            Assert.True(loop.PlayerBody.IsGrounded, $"Expected player to settle grounded on {h.dir}.");

            ref readonly var grazerAfter = ref loop.GetEntity(grazerIdx);
            ref readonly var predAfter = ref loop.GetEntity(predIdx);
            Assert.True(grazerAfter.Alive != 0);
            Assert.True(predAfter.Alive != 0);
            Assert.True(grazerAfter.LastSunDot > 0.0f, $"Expected grazer DragonSun dot > 0 on {h.dir}, got {grazerAfter.LastSunDot:F3}.");

            float finalPredTravel = (predAfter.Body.Position - initialPredPos).Length();
            float finalSeparation = (grazerAfter.Body.Position - predAfter.Body.Position).Length();
            Assert.True(finalPredTravel > 0.5f, $"Expected predator to move radially across {h.dir}, moved {finalPredTravel:F2}m.");
            Assert.True(finalSeparation < initialSeparation || predAfter.CooldownUntilTick > 0,
                $"Expected predator to close in on grazer on {h.dir}.");

            // 4. Kinetic Combat check: strike grazer with pickaxe/weapon and verify HP loss + radial inward lift & tangential knockback.
            float hpBefore = grazerAfter.Health;
            Vector3 posBefore = grazerAfter.Body.Position;
            Vector3 strikeOrigin = posBefore - (grazerAfter.Body.Forward * 1.5f);
            Vector3 strikeDir = grazerAfter.Body.Forward;

            bool struck = loop.TryStrikeEntity(
                grazerIdx,
                strikeOrigin,
                strikeDir,
                in heavyPickaxe,
                microTickIndex: 91,
                out float dmg,
                out Vector3 impulse);

            Assert.True(struck);
            Assert.True(dmg > 0.0f);
            Assert.True(impulse.LengthSquared() > 1.0f);

            ref readonly var grazerStruck = ref loop.GetEntity(grazerIdx);
            Assert.True(grazerStruck.Health < hpBefore, $"Expected HP drop on {h.dir}.");
            Assert.False(grazerStruck.Body.IsGrounded, $"Expected kinetic strike to launch entity off {h.dir}.");
            Assert.True(Vector3.Dot(grazerStruck.Body.Velocity, grazerStruck.Body.Up) > 1.0f,
                $"Expected positive radial lift along local Up on {h.dir}.");

            // Advance 10 ticks and confirm airborne knockback displacement.
            for (ulong t = 91; t < 101; t++)
            {
                loop.Tick(t, HollowEarthPlayerInput.Idle);
            }
            float knockbackDist = (loop.GetEntity(grazerIdx).Body.Position - posBefore).Length();
            Assert.True(knockbackDist > 0.35f, $"Expected knockback displacement on {h.dir}, got {knockbackDist:F2}m.");
        }
    }

    [Fact]
    public void HollowEarth_1000TickChaosFuzz_ZeroNaN_ZeroOOB_ZeroSteadyStateGC()
    {
        AssertUnmanaged<HollowEarthEntityState>();
        AssertUnmanaged<HollowEarthPlayerInput>();
        AssertUnmanaged<HollowEarthTickSummary>();

        const ulong chaosSeed = HollowEarthSeedMirror.CanonicalTestSeed ^ 0xA5A5_5A5A_F00D_BEEFUL;

        ChaosRunResult run1 = ExecuteChaosFuzzRun(chaosSeed, measureGc: true);
        ChaosRunResult run2 = ExecuteChaosFuzzRun(chaosSeed, measureGc: false);

        // 1. Zero steady-state GC allocation across all 1,000 chaos ticks!
        Assert.Equal(0L, run1.GcAllocatedBytes);

        // 2. 100% deterministic replay across identical seeds.
        Assert.Equal(run1.FinalHash, run2.FinalHash);
        Assert.Equal(run1.TotalMined, run2.TotalMined);
        Assert.Equal(run1.TotalPlaced, run2.TotalPlaced);
        Assert.Equal(run1.TotalStrikes, run2.TotalStrikes);
        Assert.Equal(run1.TotalCaveIns, run2.TotalCaveIns);
        Assert.Equal(run1.FinalWaterVolume, run2.FinalWaterVolume);

        // 3. Verify chaos harness actually exercised all subsystems meaningfully.
        Assert.True(run1.TotalMined > 0, "Chaos fuzz should excavate at least one voxel.");
        Assert.True(run1.TotalPlaced > 0, "Chaos fuzz should place at least one voxel.");
        Assert.True(run1.TotalStrikes > 0, "Chaos fuzz should execute at least one kinetic combat strike.");
        Assert.True(run1.TotalCaveIns > 0, "Chaos fuzz should trigger at least one radial cave-in.");
        Assert.True(run1.MaxObservedWaterVolume > 0, "Chaos fuzz should inject and simulate radial water.");
    }

    private readonly struct ChaosRunResult
    {
        public readonly ulong FinalHash;
        public readonly long GcAllocatedBytes;
        public readonly int TotalMined;
        public readonly int TotalPlaced;
        public readonly int TotalStrikes;
        public readonly int TotalCaveIns;
        public readonly int FinalWaterVolume;
        public readonly int MaxObservedWaterVolume;

        public ChaosRunResult(
            ulong finalHash,
            long gcAllocatedBytes,
            int totalMined,
            int totalPlaced,
            int totalStrikes,
            int totalCaveIns,
            int finalWaterVolume,
            int maxObservedWaterVolume)
        {
            FinalHash = finalHash;
            GcAllocatedBytes = gcAllocatedBytes;
            TotalMined = totalMined;
            TotalPlaced = totalPlaced;
            TotalStrikes = totalStrikes;
            TotalCaveIns = totalCaveIns;
            FinalWaterVolume = finalWaterVolume;
            MaxObservedWaterVolume = maxObservedWaterVolume;
        }
    }

    private static ChaosRunResult ExecuteChaosFuzzRun(ulong seed, bool measureGc)
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 22.0f,
            outerRadius: 30.0f,
            reliefAmplitude: 1.5f,
            soilLayerThickness: 2.0f,
            bedrockLayerThickness: 2.5f,
            cavernThreshold: 0.06f);

        var loop = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: Vector3.UnitX);
        loop.SetPlayerStriker(StrikerGeometry.CreatePickaxe(
            massKg: 3.5f,
            velocityMs: 24.0f,
            tipAreaMm2: 1.5f,
            sharpnessRatio: 1.2f,
            strikerMaterial: MaterialId.MetalSteel));

        loop.SpawnDefaultEcology(grazersPerHemisphere: 2, predatorsPerHemisphere: 1);

        // Warmup all paths (locomotion, jump, mine, place, water, cave-in scan, combat, ecology)
        // so JIT & static registries settle before measuring steady-state GC.
        for (ulong w = 0; w < 32; w++)
        {
            var warmInput = new HollowEarthPlayerInput(
                moveDirection: new Vector2(0.4f, 0.9f),
                jump: w == 10,
                mineRequested: w == 12,
                placeRequested: w == 14,
                strikeRequested: w == 16,
                injectWaterRequested: w == 18,
                forceStructuralScan: w == 20,
                useExplicitTarget: w >= 12 && w <= 20,
                targetX: 22,
                targetY: 0,
                targetZ: 0,
                placeX: 19,
                placeY: 1,
                placeZ: 1,
                placeMaterial: MaterialId.SoilLoam,
                strikeTargetIndex: 0,
                aimDirection: Vector3.UnitX,
                waterDepth: 7);

            HollowEarthTickSummary warmSummary = loop.Tick(w, in warmInput);
            AssertFiniteState(loop, in warmSummary);
        }

        ulong prng = seed;
        int maxWaterObserved = loop.FluidSimulator.TotalWaterVolume;
        HollowEarthTickSummary lastSummary = default;

        // Pre-resolve deterministic chaos target coordinates across floor, wall, and ceiling.
        // Note: use stackalloc/local arrays before GC window so zero heap allocations occur in the loop.
        ReadOnlySpan<int> targetCoords =
        [
            0, -22, 0,
            22, 0, 0,
            0, 22, 0,
            0, 0, -22,
            18, 2, 0,
            0, 18, 2,
            0, -18, 2,
            -18, 0, 2
        ];

        long gcBefore = measureGc ? GC.GetAllocatedBytesForCurrentThread() : 0L;

        for (ulong tick = 32; tick < 1032; tick++)
        {
            prng = HollowEarthSeedMirror.SplitMix64(prng);
            ulong r0 = prng;
            prng = HollowEarthSeedMirror.SplitMix64(prng);
            ulong r1 = prng;

            float mx = ((int)(r0 & 0xFFFFUL) / 32767.5f) - 1.0f;
            float my = ((int)((r0 >> 16) & 0xFFFFUL) / 32767.5f) - 1.0f;

            // Inject occasional malformed/extreme fuzz inputs (NaN, Infinity, extreme speed, OOB target indices).
            bool injectExtremeFloat = (tick % 127UL) == 0UL;
            if (injectExtremeFloat)
            {
                mx = float.NaN;
                my = float.PositiveInfinity;
            }

            bool jump = ((r0 >> 32) & 0x7UL) == 0UL;
            bool mine = ((r0 >> 35) & 0x3UL) == 0UL;
            bool place = ((r0 >> 37) & 0x3UL) == 0UL;
            bool strike = ((r0 >> 39) & 0x7UL) == 0UL;
            bool injectWater = ((r0 >> 42) & 0xFUL) == 0UL;
            bool forceScan = ((r0 >> 46) & 0x1FUL) == 0UL;
            bool explicitTarget = ((r0 >> 51) & 0x1UL) == 0UL;

            int coordIdx = (int)((r1 & 0x7UL) * 3UL);
            int jitterX = (int)((r1 >> 4) & 0x3UL) - 1;
            int jitterY = (int)((r1 >> 6) & 0x3UL) - 1;
            int jitterZ = (int)((r1 >> 8) & 0x3UL) - 1;

            int tx = targetCoords[coordIdx] + jitterX;
            int ty = targetCoords[coordIdx + 1] + jitterY;
            int tz = targetCoords[coordIdx + 2] + jitterZ;

            // Periodically place an unsupported SoilLoam overhang in mid-air near +X/+Y/-Y to trigger real cave-ins.
            int px = (int)((r1 >> 10) % 5UL) - 2 + (coordIdx < 12 ? targetCoords[coordIdx] : 15);
            int py = (int)((r1 >> 13) % 5UL) - 2 + (coordIdx < 12 ? targetCoords[coordIdx + 1] : 0);
            int pz = (int)((r1 >> 16) % 5UL) - 2 + (coordIdx < 12 ? targetCoords[coordIdx + 2] : 0);

            if ((tick % 50UL) == 0UL)
            {
                // Guaranteed mid-cavity floating/overhang block to stress RadialStructuralScanner during chaos run.
                px = 14;
                py = (int)((tick / 50UL) % 3UL) - 1;
                pz = 0;
                place = true;
                explicitTarget = true;
                forceScan = true;
            }

            // Include occasional out-of-bounds coordinates and invalid entity index (-1 or 999).
            if ((tick % 173UL) == 0UL)
            {
                tx = 9999;
                ty = -9999;
                tz = 5000;
                explicitTarget = true;
            }

            int strikeIdx = ((r1 >> 20) & 0x7UL) == 0UL
                ? 999
                : (int)((r1 >> 24) % (ulong)Math.Max(1, loop.EntityCount));

            MaterialId placeMat = ((r1 >> 28) & 0x1UL) == 0UL ? MaterialId.SoilLoam : MaterialId.RockLimestone;

            Vector3 aimDir = injectExtremeFloat
                ? new Vector3(float.NegativeInfinity, float.NaN, 0.0f)
                : new Vector3(
                    ((int)((r1 >> 32) & 0xFFUL) / 127.5f) - 1.0f,
                    ((int)((r1 >> 40) & 0xFFUL) / 127.5f) - 1.0f,
                    ((int)((r1 >> 48) & 0xFFUL) / 127.5f) - 1.0f);

            var chaosInput = new HollowEarthPlayerInput(
                moveDirection: new Vector2(mx, my),
                jump: jump,
                mineRequested: mine,
                placeRequested: place,
                strikeRequested: strike,
                injectWaterRequested: injectWater,
                forceStructuralScan: forceScan,
                useExplicitTarget: explicitTarget,
                targetX: tx,
                targetY: ty,
                targetZ: tz,
                placeX: px,
                placeY: py,
                placeZ: pz,
                placeMaterial: placeMat,
                strikeTargetIndex: strikeIdx,
                aimDirection: aimDir,
                waterDepth: (byte)(1 + ((r1 >> 56) % 7UL)),
                moveSpeed: injectExtremeFloat ? 99999.0f : RadialInput.DefaultMoveSpeed * 1.5f,
                jumpSpeed: injectExtremeFloat ? -500.0f : RadialInput.DefaultJumpSpeed);

            lastSummary = loop.Tick(tick, in chaosInput);
            if (lastSummary.TotalWaterVolume > maxWaterObserved)
            {
                maxWaterObserved = lastSummary.TotalWaterVolume;
            }

            AssertFiniteState(loop, in lastSummary);
        }

        long gcAfter = measureGc ? GC.GetAllocatedBytesForCurrentThread() : 0L;

        return new ChaosRunResult(
            lastSummary.StateHash,
            gcAfter - gcBefore,
            loop.TotalVoxelsMined,
            loop.TotalVoxelsPlaced,
            loop.TotalKineticStrikes,
            loop.TotalCaveInsTriggered,
            loop.FluidSimulator.TotalWaterVolume,
            maxWaterObserved);
    }

    private static void AssertFiniteState(HollowEarthSimulationLoop loop, in HollowEarthTickSummary summary)
    {
        if (!float.IsFinite(summary.MaxFluidPressureKPa) || !float.IsFinite(summary.PlayerSunDot))
        {
            Assert.Fail("Non-finite fluid pressure or sun dot in HollowEarthTickSummary.");
        }

        ref readonly RadialBodyState player = ref loop.PlayerBody;
        if (!IsFiniteVec3(player.Position) ||
            !IsFiniteVec3(player.Velocity) ||
            !IsFiniteVec3(player.Up) ||
            !IsFiniteVec3(player.Forward) ||
            !IsFiniteVec3(player.Right))
        {
            Assert.Fail("Non-finite player radial body state.");
        }

        ReadOnlySpan<HollowEarthEntityState> entities = loop.Entities;
        for (int i = 0; i < entities.Length; i++)
        {
            ref readonly HollowEarthEntityState e = ref entities[i];
            if (!IsFiniteVec3(e.Body.Position) ||
                !IsFiniteVec3(e.Body.Velocity) ||
                !IsFiniteVec3(e.Body.Up) ||
                !IsFiniteVec3(e.Body.Forward) ||
                !IsFiniteVec3(e.Body.Right) ||
                !float.IsFinite(e.Health) ||
                !float.IsFinite(e.ManaEnergy) ||
                !float.IsFinite(e.LastSunDot) ||
                !float.IsFinite(e.LastSolarIrradiance))
            {
                Assert.Fail("Non-finite NPC entity state.");
            }
        }
    }

    private static bool IsFiniteVec3(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static void AssertUnmanaged<T>() where T : unmanaged
    {
        Assert.True(Marshal.SizeOf<T>() > 0);
    }
}
