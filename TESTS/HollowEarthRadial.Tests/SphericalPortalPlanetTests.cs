using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Chimera.Staging.HollowEarthRadial;
using Xunit;

namespace HollowEarthRadial.Tests;

public sealed class SphericalPortalPlanetTests
{
    private static readonly Vector3[] SixCardinalDirs =
    {
        Vector3.UnitX,
        -Vector3.UnitX,
        Vector3.UnitY,
        -Vector3.UnitY,
        Vector3.UnitZ,
        -Vector3.UnitZ
    };

    [Fact]
    public void PlanetoidGenerator_Carves50mTo300mSphere_WithBiomesCavesAndOptionalCore()
    {
        // Radius clamping to [50m, 300m] and inward GravitySign = -1f.
        var tooSmall = new PlanetoidConfig(radius: 12.0f);
        var tooLarge = new PlanetoidConfig(radius: 900.0f);
        Assert.Equal(50.0f, tooSmall.Radius);
        Assert.Equal(300.0f, tooLarge.Radius);
        Assert.Equal(-1.0f, tooSmall.GravitySign);
        Assert.Equal(-1.0f, tooLarge.GravitySign);

        // 1. Eager 50m planetoid with solid RockSlade core.
        var solidCoreCfg = PlanetoidConfig.Default;
        PlanetoidWorld solidPlanet = PlanetoidGenerator.CreateCarvedWorld(in solidCoreCfg);

        Assert.True(solidPlanet.CarveReceipt.SolidVoxelCount > 0);
        Assert.True(solidPlanet.CarveReceipt.ExteriorAirVoxelCount > 0);
        Assert.True(solidPlanet.CarveReceipt.CaveVoxelCount > 0);
        Assert.True(solidPlanet.CarveReceipt.SurfaceBiomeVoxelCount > 0);
        Assert.True(solidPlanet.CarveReceipt.CoreVoxelCount > 0);

        // Solid core must be indestructible RockSlade at center.
        Voxel centerSolid = solidPlanet.World.GetVoxel(0, 0, 0);
        Assert.True(centerSolid.IsSolid);
        Assert.Equal(MaterialId.RockSlade, centerSolid.Material);

        // Exterior air outside EffectiveOuterRadius.
        float outsideR = solidCoreCfg.EffectiveOuterRadius + 2.0f;
        foreach (Vector3 dir in SixCardinalDirs)
        {
            int ax = (int)MathF.Round(dir.X * outsideR);
            int ay = (int)MathF.Round(dir.Y * outsideR);
            int az = (int)MathF.Round(dir.Z * outsideR);
            Assert.True(solidPlanet.World.GetVoxel(ax, ay, az).IsAir);
        }

        // Surface biomes: polar caps (+Y/-Y) must have SolidSnow/SolidIce; equatorial belt must contain Sand or SoilHumus/Loam.
        bool foundPolarSnowOrIce = false;
        foreach (float signY in new[] { 1.0f, -1.0f })
        {
            Vector3 poleDir = new(0.0f, signY, 0.0f);
            float poleR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in solidCoreCfg, poleDir);
            int py = (int)MathF.Floor(signY * (poleR - 0.8f));
            Voxel poleVoxel = solidPlanet.World.GetVoxel(0, py, 0);
            if (poleVoxel.Material == MaterialId.SolidSnow || poleVoxel.Material == MaterialId.SolidIce)
            {
                foundPolarSnowOrIce = true;
            }
        }
        Assert.True(foundPolarSnowOrIce, "Expected polar snow/ice biome near planetoid poles.");

        bool foundEquatorialSoilOrSand = false;
        for (int deg = 0; deg < 360; deg += 15)
        {
            float rad = deg * (MathF.PI / 180.0f);
            Vector3 eqDir = new(MathF.Cos(rad), 0.0f, MathF.Sin(rad));
            float eqR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in solidCoreCfg, eqDir);
            Vector3 samplePos = eqDir * (eqR - 0.8f);
            Voxel eqVoxel = solidPlanet.World.GetVoxel(
                (int)MathF.Floor(samplePos.X),
                (int)MathF.Floor(samplePos.Y),
                (int)MathF.Floor(samplePos.Z));

            if (eqVoxel.Material == MaterialId.SoilSand ||
                eqVoxel.Material == MaterialId.SoilLoam ||
                eqVoxel.Material == MaterialId.SoilHumus ||
                eqVoxel.Material == MaterialId.RockSandstone)
            {
                foundEquatorialSoilOrSand = true;
                break;
            }
        }
        Assert.True(foundEquatorialSoilOrSand, "Expected equatorial sand/loam/humus surface biomes.");

        // Verify DualContourMesher extracts valid triangles on a surface chunk.
        float northR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in solidCoreCfg, Vector3.UnitY);
        ChunkCoord northChunk = VoxelWorld.WorldToChunk(0, (int)MathF.Round(northR), 0, out _, out _, out _);
        var meshes = new List<ChunkMeshData>(16);
        solidPlanet.World.RemeshDirty(solidPlanet.Mesher, meshes, fogOfWar: null, streamer: null, meshPool: solidPlanet.MeshPool);
        Assert.True(meshes.Count > 0);
        int totalVerts = 0;
        for (int i = 0; i < meshes.Count; i++)
        {
            totalVerts += meshes[i].VertexCount;
            meshes[i].ReturnToPool();
        }
        Assert.True(totalVerts > 100);

        // Verify SDF convention (< 0 inside solid, > 0 outside in space, +radial outward normal).
        Assert.True(PlanetoidGenerator.EvaluateSdf(Vector3.UnitY * (northR + 2.0f), in solidCoreCfg) > 1.0f);
        Assert.True(PlanetoidGenerator.EvaluateSdf(Vector3.UnitY * (northR - 2.0f), in solidCoreCfg) < -1.0f);
        Vector3 nNorth = PlanetoidGenerator.EvaluateSdfNormal(Vector3.UnitY * northR, in solidCoreCfg);
        Assert.True(Vector3.Dot(nNorth, Vector3.UnitY) > 0.7f);

        // 2. 300m streaming planetoid with destructible core (HasSolidCore = false).
        var bigCfg = PlanetoidConfig.CreateDestructibleCore(radius: 300.0f);
        Assert.Equal(300.0f, bigCfg.Radius);
        Assert.False(bigCfg.HasSolidCore);
        Assert.Throws<InvalidOperationException>(() => PlanetoidGenerator.CreateCarvedWorld(in bigCfg));

        PlanetoidWorld bigStream = PlanetoidGenerator.CreateStreamingWorld(in bigCfg);
        ChunkCoord coreChunk = VoxelWorld.WorldToChunk(0, 0, 0, out _, out _, out _);
        PlanetoidGenerator.CarveChunk(bigStream.World, in bigCfg, coreChunk);
        Voxel bigCenter = bigStream.World.GetVoxel(0, 0, 0);
        Assert.True(bigCenter.IsSolid);
        Assert.NotEqual(MaterialId.RockSlade, bigCenter.Material);

        float bigNorthR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in bigCfg, Vector3.UnitY);
        ChunkCoord bigPoleChunk = VoxelWorld.WorldToChunk(0, (int)MathF.Round(bigNorthR), 0, out _, out _, out _);
        PlanetoidCarveReceipt poleReceipt = PlanetoidGenerator.CarveChunk(bigStream.World, in bigCfg, bigPoleChunk);
        Assert.True(poleReceipt.SolidVoxelCount > 0);
        Assert.True(poleReceipt.ExteriorAirVoxelCount > 0);
        _ = northChunk;
    }

    [Fact]
    public void Planetoid_Full360Circumnavigation_WithoutGimbalLockOrSnagging()
    {
        var config = new PlanetoidConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            radius: 50.0f,
            hasSolidCore: true,
            coreRadius: 8.0f,
            reliefAmplitude: 2.0f,
            reliefFrequency: 2.5f,
            soilLayerThickness: 3.0f,
            cavernThreshold: 0.0f,
            gravitySign: -1.0f);

        PlanetoidWorld planet = PlanetoidGenerator.CreateCarvedWorld(in config);
        Vector3 center = config.SphereCenter;

        // Start at +Y north pole; RadialBodyState computes Up = +Y, Forward = +X, Right = -Z.
        float startR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in config, Vector3.UnitY);
        Vector3 startPos = center + (Vector3.UnitY * (startR + 0.5f));
        var body = new RadialBodyState(startPos, center, gravitySign: config.GravitySign);

        // Settle onto north pole surface.
        for (int t = 0; t < 40; t++)
        {
            RadialGravityCollider.StepSmooth(planet.World, in config, ref body, RadialInput.Idle);
        }
        Assert.True(body.IsGrounded, "Body must settle grounded at +Y north pole.");
        Assert.True(Vector3.Dot(body.Up, Vector3.UnitY) > 0.99f);

        // Walk continuously along Forward (+Y -> +X equator -> -Y south pole -> -X equator -> +Y north pole).
        // Constant tangential input tests parallel-transport stability across BOTH +/-Y poles with zero steering hacks.
        const float walkSpeed = 12.0f;
        const int totalTicks = 1650; // ~330m arc > 314m circumference of 50m sphere
        var walkInput = new RadialInput(new Vector2(0.0f, 1.0f), jump: false, moveSpeed: walkSpeed);

        int groundedTicks = 0;
        bool visitedPlusXEquator = false;
        bool visitedSouthPole = false;
        bool visitedMinusXEquator = false;
        bool returnedNearNorthPole = false;
        float minStepForwardDot = 1.0f;
        float minStepUpDot = 1.0f;

        for (int tick = 0; tick < totalTicks; tick++)
        {
            Vector3 prevForward = body.Forward;
            Vector3 prevUp = body.Up;

            RadialGravityCollider.StepSmooth(planet.World, in config, ref body, in walkInput);

            AssertFiniteBody(in body);
            AssertOrthonormalFrame(in body);

            float fwdDot = Vector3.Dot(prevForward, body.Forward);
            float upDot = Vector3.Dot(prevUp, body.Up);
            if (fwdDot < minStepForwardDot) minStepForwardDot = fwdDot;
            if (upDot < minStepUpDot) minStepUpDot = upDot;

            if (body.IsGrounded)
            {
                groundedTicks++;
            }

            Vector3 dir = Vector3.Normalize(body.Position - center);
            if (dir.X > 0.92f) visitedPlusXEquator = true;
            if (visitedPlusXEquator && dir.Y < -0.92f) visitedSouthPole = true;
            if (visitedSouthPole && dir.X < -0.92f) visitedMinusXEquator = true;
            if (visitedMinusXEquator && dir.Y > 0.92f) returnedNearNorthPole = true;
        }

        Assert.True(visitedPlusXEquator, "Circumnavigation must cross +X equator.");
        Assert.True(visitedSouthPole, "Circumnavigation must cross -Y south pole without gimbal lock.");
        Assert.True(visitedMinusXEquator, "Circumnavigation must cross -X equator.");
        Assert.True(returnedNearNorthPole, "Circumnavigation must return to +Y north pole.");
        Assert.True(groundedTicks >= totalTicks - 20, $"Expected continuous grounded walk, groundedTicks={groundedTicks}/{totalTicks}.");
        Assert.True(minStepForwardDot > 0.995f, $"Tangent Forward jumped abruptly across pole (min dot={minStepForwardDot:F4}).");
        Assert.True(minStepUpDot > 0.995f, $"Up jumped abruptly across pole (min dot={minStepUpDot:F4}).");
    }

    [Fact]
    public void Planetoid_CoreDigging_InwardFluids_AndInwardCaveIns()
    {
        var config = PlanetoidConfig.CreateDestructibleCore(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            radius: 50.0f,
            reliefAmplitude: 0.0f,
            cavernThreshold: 0.0f);

        var loop = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: Vector3.UnitY);

        var heavyPickaxe = StrikerGeometry.CreatePickaxe(
            massKg: 4.0f,
            velocityMs: 24.0f,
            tipAreaMm2: 1.5f,
            sharpnessRatio: 1.2f,
            strikerMaterial: MaterialId.MetalSteel);

        // 1. Kinetically mine the destructible core voxels around (0,0,0) and verify non-RockSlade core is mineable.
        for (int y = -2; y <= 2; y++)
        {
            Voxel coreV = loop.World.GetVoxel(0, y, 0);
            Assert.True(coreV.IsSolid);
            Assert.NotEqual(MaterialId.RockSlade, coreV.Material);

            bool mined = false;
            for (int s = 0; s < 12 && !mined; s++)
            {
                mined = loop.TryMineVoxel(0, y, 0, in heavyPickaxe, out _, out _);
            }
            Assert.True(mined, $"Expected destructible core voxel (0,{y},0) to be kinetically mineable.");
        }

        // Carve a 3x3 vertical tunnel from +Y surface (+52) straight through the core (0,0,0) down to y = -6.
        for (int y = -6; y <= 52; y++)
        {
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    if (loop.World.GetVoxel(x, y, z).IsSolid)
                    {
                        loop.World.SetVoxel(x, y, z, Voxel.Air);
                        loop.FluidSimulator.SetAir(x, y, z);
                    }
                }
            }
        }

        // 2. Drop player from +Y tunnel mouth straight through to the core floor (y = -6) and check r->0 stability.
        loop.SetPlayerBody(new RadialBodyState(new Vector3(0.5f, 48.0f, 0.5f), config.SphereCenter, gravitySign: -1.0f));
        float minCoreDistance = float.MaxValue;
        bool crossedCoreZero = false;
        float prevY = loop.PlayerBody.Position.Y;

        for (ulong t = 0; t < 240; t++)
        {
            HollowEarthTickSummary summary = loop.Tick(t, HollowEarthPlayerInput.Idle);
            Assert.True(float.IsFinite(loop.PlayerBody.Position.Y));
            Assert.True(float.IsFinite(loop.PlayerBody.Velocity.Y));
            Assert.True(float.IsFinite(summary.MaxFluidPressureKPa));

            float r = (loop.PlayerBody.Position - config.SphereCenter).Length();
            if (r < minCoreDistance) minCoreDistance = r;
            if (prevY > 0.0f && loop.PlayerBody.Position.Y <= 0.0f) crossedCoreZero = true;
            prevY = loop.PlayerBody.Position.Y;
        }

        Assert.True(crossedCoreZero, $"Player descending tunnel from +Y must pass cleanly through core y=0, finalPos={loop.PlayerBody.Position}.");
        Assert.True(minCoreDistance < 1.5f, $"Player must traverse core center (r < 1.5m), minCoreDistance={minCoreDistance:F2}m.");

        // 3. Inward 0-7 fluids (gravitySign = -1f): inject water at y = +22 in tunnel & verify it falls inward toward core (y=0..-6).
        for (int z = -1; z <= 1; z++)
        {
            Assert.True(loop.TryInjectWater(0, 22, z, 7));
        }
        int initialWater = loop.FluidSimulator.TotalWaterVolume;
        Assert.Equal(21, initialWater);

        for (ulong t = 240; t < 360; t++)
        {
            loop.Tick(t, HollowEarthPlayerInput.Idle);
        }

        Assert.Equal(initialWater, loop.FluidSimulator.TotalWaterVolume);
        Assert.Equal(0, loop.FluidSimulator.GetCell(0, 22, 0).WaterDepth);

        int corePoolWater = 0;
        for (int y = -6; y <= 6; y++)
        {
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    corePoolWater += loop.FluidSimulator.GetCell(x, y, z).WaterDepth;
                }
            }
        }
        Assert.Equal(initialWater, corePoolWater);

        // 4. Inward structural cave-in (gravitySign = -1f): build unsupported SoilLoam ceiling cantilever across tunnel at y = +26
        // and verify it collapses INWARD toward core (y < 26) while solid tunnel walls remain intact.
        Assert.True(loop.World.GetVoxel(2, 26, 0).IsSolid);
        Assert.True(loop.TryPlaceVoxel(1, 26, 0, MaterialId.SoilLoam));
        Assert.True(loop.TryPlaceVoxel(0, 26, 0, MaterialId.SoilLoam));
        Assert.True(loop.TryPlaceVoxel(-1, 26, 0, MaterialId.SoilLoam));

        // Clear any temporary water at y = -5..26 in column (0, y, 0) isn't needed for cave-ins; scan directly to capture events.
        Span<RadialCaveInEvent> caveInEvents = stackalloc RadialCaveInEvent[64];
        int eventCount = loop.StructuralScanner.ScanAndCollapse(loop.World, 0, 26, 0, scanRadius: 6, caveInEvents);

        Assert.True(eventCount >= 1, "Expected unsupported SoilLoam tunnel ceiling to trigger inward cave-in.");
        bool anyInwardCollapse = false;
        for (int i = 0; i < eventCount; i++)
        {
            if (caveInEvents[i].TriggeredCollapse &&
                caveInEvents[i].ImpactY < caveInEvents[i].Y &&
                Vector3.Dot(caveInEvents[i].GravityDirection, -Vector3.UnitY) > 0.85f)
            {
                anyInwardCollapse = true;
                break;
            }
        }
        Assert.True(anyInwardCollapse, "Expected cave-in event to fall inward toward planetoid core (ImpactY < Y, gDir ~ -Y).");

        // Solid tunnel wall at (3, 26, 0) must remain intact.
        Assert.True(loop.World.GetVoxel(3, 26, 0).IsSolid);
    }

    [Fact]
    public void Planetoid_1000TickChaosFuzz_ZeroNaN_ZeroOOB_ZeroSteadyStateGC()
    {
        ChaosRunResult runA = ExecutePlanetoidChaosRun(measureGc: true);
        ChaosRunResult runB = ExecutePlanetoidChaosRun(measureGc: false);

        Assert.Equal(0L, runA.AllocatedBytes);
        Assert.Equal(runA.FinalStateHash, runB.FinalStateHash);
        Assert.Equal(runA.TotalMined, runB.TotalMined);
        Assert.Equal(runA.TotalPlaced, runB.TotalPlaced);
        Assert.Equal(runA.TotalStrikes, runB.TotalStrikes);
        Assert.Equal(runA.TotalCaveIns, runB.TotalCaveIns);
        Assert.Equal(runA.FinalWaterVolume, runB.FinalWaterVolume);

        Assert.True(runA.TotalMined > 0, "Chaos fuzz should mine destructible planetoid voxels.");
        Assert.True(runA.TotalPlaced > 0, "Chaos fuzz should place blocks on planetoid.");
        Assert.True(runA.TotalStrikes > 0, "Chaos fuzz should execute kinetic combat strikes.");
        Assert.True(runA.TotalCaveIns > 0, "Chaos fuzz should trigger inward radial cave-ins.");
        Assert.True(runA.MaxWaterObserved > 0, "Chaos fuzz should exercise inward 0-7 radial fluids.");
    }

    private readonly record struct ChaosRunResult(
        ulong FinalStateHash,
        long AllocatedBytes,
        int TotalMined,
        int TotalPlaced,
        int TotalStrikes,
        int TotalCaveIns,
        int FinalWaterVolume,
        int MaxWaterObserved);

    private static ChaosRunResult ExecutePlanetoidChaosRun(bool measureGc)
    {
        var config = new PlanetoidConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            radius: 50.0f,
            hasSolidCore: true,
            coreRadius: 8.0f,
            reliefAmplitude: 2.5f,
            reliefFrequency: 2.6f,
            soilLayerThickness: 3.0f,
            cavernThreshold: 0.08f,
            gravitySign: -1.0f);

        var loop = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: Vector3.UnitY);
        loop.SpawnDefaultEcology(grazersPerHemisphere: 1, predatorsPerHemisphere: 1);

        var pickaxe = StrikerGeometry.CreatePickaxe(
            massKg: 3.5f,
            velocityMs: 22.0f,
            tipAreaMm2: 1.5f,
            sharpnessRatio: 1.2f,
            strikerMaterial: MaterialId.MetalSteel);
        loop.SetPlayerStriker(in pickaxe);

        // Precompute deterministic surface target coordinates around poles and equator.
        Span<int> targets = stackalloc int[24];
        for (int i = 0; i < 6; i++)
        {
            Vector3 d = SixCardinalDirs[i];
            float sr = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in config, d);
            Vector3 surf = d * (sr - 0.5f);
            targets[i * 3 + 0] = (int)MathF.Floor(surf.X);
            targets[i * 3 + 1] = (int)MathF.Floor(surf.Y);
            targets[i * 3 + 2] = (int)MathF.Floor(surf.Z);
        }
        // Extra equatorial targets
        targets[18] = 0; targets[19] = (int)MathF.Floor(PlanetoidGenerator.EvaluateLocalSurfaceRadius(in config, Vector3.UnitY) + 3.0f); targets[20] = 0;
        targets[21] = (int)MathF.Floor(PlanetoidGenerator.EvaluateLocalSurfaceRadius(in config, Vector3.UnitX) + 3.0f); targets[22] = 0; targets[23] = 0;

        // Warm up JIT across all paths (locomotion, mine, place, combat, water, structural scan).
        for (ulong warm = 0; warm < 8; warm++)
        {
            int wx = 0;
            int wy = (int)MathF.Floor(PlanetoidGenerator.EvaluateLocalSurfaceRadius(in config, Vector3.UnitY)) + 4;
            int wz = 0;
            var warmInput = new HollowEarthPlayerInput(
                moveDirection: new Vector2(0.4f, 0.8f),
                jump: warm == 2,
                mineRequested: warm == 1,
                placeRequested: warm == 3,
                strikeRequested: warm == 4,
                injectWaterRequested: warm == 5,
                forceStructuralScan: warm == 6,
                useExplicitTarget: true,
                targetX: targets[6],
                targetY: targets[7],
                targetZ: targets[8],
                placeX: wx,
                placeY: wy,
                placeZ: wz,
                placeMaterial: MaterialId.SoilLoam,
                strikeTargetIndex: 0,
                aimDirection: Vector3.UnitX,
                waterDepth: 7);
            loop.Tick(warm, in warmInput);
        }

        ulong fuzzSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "planetoid_chaos"u8);
        int maxWaterObserved = loop.FluidSimulator.TotalWaterVolume;
        HollowEarthTickSummary lastSummary = default;

        long gcBefore = measureGc ? GC.GetAllocatedBytesForCurrentThread() : 0L;

        for (ulong tick = 8; tick < 1008; tick++)
        {
            fuzzSeed = HollowEarthSeedMirror.SplitMix64(fuzzSeed);
            ulong r0 = fuzzSeed;
            fuzzSeed = HollowEarthSeedMirror.SplitMix64(fuzzSeed);
            ulong r1 = fuzzSeed;

            float mx = (((int)(r0 & 0xFFFFUL) / 32767.5f) - 1.0f) * 1.4f;
            float my = (((int)((r0 >> 16) & 0xFFFFUL) / 32767.5f) - 1.0f) * 1.4f;
            bool injectExtreme = (tick % 137UL) == 0UL;
            if (injectExtreme)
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
            int tx = targets[coordIdx] + ((int)((r1 >> 4) & 0x3UL) - 1);
            int ty = targets[coordIdx + 1] + ((int)((r1 >> 6) & 0x3UL) - 1);
            int tz = targets[coordIdx + 2] + ((int)((r1 >> 8) & 0x3UL) - 1);

            int px = targets[18] + ((int)((r1 >> 10) % 3UL) - 1);
            int py = targets[19] + ((int)((r1 >> 13) % 3UL));
            int pz = targets[20] + ((int)((r1 >> 16) % 3UL) - 1);

            // Periodically place floating SoilLoam block above planetoid surface to trigger real inward cave-in.
            if ((tick % 50UL) == 0UL)
            {
                px = 0;
                py = (int)MathF.Floor(PlanetoidGenerator.EvaluateLocalSurfaceRadius(in config, Vector3.UnitY)) + 5;
                pz = (int)((tick / 50UL) % 3UL) - 1;
                place = true;
                explicitTarget = true;
                forceScan = true;
            }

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

            Vector3 aimDir = injectExtreme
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
                moveSpeed: injectExtreme ? 99999.0f : RadialInput.DefaultMoveSpeed * 1.5f,
                jumpSpeed: injectExtreme ? -500.0f : RadialInput.DefaultJumpSpeed);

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
        AssertFiniteBody(in player);

        ReadOnlySpan<HollowEarthEntityState> entities = loop.Entities;
        for (int i = 0; i < entities.Length; i++)
        {
            ref readonly HollowEarthEntityState e = ref entities[i];
            AssertFiniteBody(in e.Body);
            if (!float.IsFinite(e.Health) ||
                !float.IsFinite(e.ManaEnergy) ||
                !float.IsFinite(e.LastSunDot) ||
                !float.IsFinite(e.LastSolarIrradiance))
            {
                Assert.Fail("Non-finite NPC entity state.");
            }
        }
    }

    private static void AssertFiniteBody(in RadialBodyState body)
    {
        Assert.True(float.IsFinite(body.Position.X) && float.IsFinite(body.Position.Y) && float.IsFinite(body.Position.Z));
        Assert.True(float.IsFinite(body.Velocity.X) && float.IsFinite(body.Velocity.Y) && float.IsFinite(body.Velocity.Z));
        Assert.True(float.IsFinite(body.Up.X) && float.IsFinite(body.Up.Y) && float.IsFinite(body.Up.Z));
        Assert.True(float.IsFinite(body.Forward.X) && float.IsFinite(body.Forward.Y) && float.IsFinite(body.Forward.Z));
        Assert.True(float.IsFinite(body.Right.X) && float.IsFinite(body.Right.Y) && float.IsFinite(body.Right.Z));
    }

    private static void AssertOrthonormalFrame(in RadialBodyState body)
    {
        Assert.InRange(body.Up.Length(), 0.999f, 1.001f);
        Assert.InRange(body.Forward.Length(), 0.999f, 1.001f);
        Assert.InRange(body.Right.Length(), 0.999f, 1.001f);

        Assert.InRange(Vector3.Dot(body.Up, body.Forward), -1e-3f, 1e-3f);
        Assert.InRange(Vector3.Dot(body.Up, body.Right), -1e-3f, 1e-3f);
        Assert.InRange(Vector3.Dot(body.Forward, body.Right), -1e-3f, 1e-3f);
    }
}
