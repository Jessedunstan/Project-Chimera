using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Staging.HollowEarthRadial;
using Xunit;

namespace HollowEarthRadial.Tests;

public sealed class FloatingPlanetoidTests
{
    [Fact]
    public void FloatingPlanetoids_ProximityGravityTakeover_TransitionsSmoothlyFromHollowEarthToPlanetoid()
    {
        Assert.True(Marshal.SizeOf<FloatingPlanetoidEntry>() > 0);
        Assert.True(Marshal.SizeOf<FloatingPlanetoidField>() > 0);
        Assert.True(Marshal.SizeOf<CompositeChunkCarveReceipt>() > 0);

        HollowSphereConfig hollowConfig = HollowSphereConfig.CreateFullScale();
        FloatingPlanetoidField field = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(
            hollowConfig.Seed,
            hollowConfig.SphereCenter);

        // 1. Validate 3-4 destructible planetoids of radii 26m-42m floating 170m-250m from Dragon Sun,
        //    well clear of the 420m shell and each other.
        Assert.InRange(field.Count, 3, 4);
        for (int i = 0; i < field.Count; i++)
        {
            FloatingPlanetoidEntry p = field.GetEntry(i);
            Assert.InRange(p.Radius, 26.0f, 42.0f);
            Assert.False(p.Config.HasSolidCore);

            float distFromSun = Vector3.Distance(p.Center, hollowConfig.SphereCenter);
            Assert.InRange(distFromSun, 170.0f, 250.0f);
            Assert.True(distFromSun + p.GravityInfluenceRadius < hollowConfig.InnerRadius - hollowConfig.ReliefAmplitude - 10.0f,
                $"Planetoid {i} gravity sphere must stay well clear of 420m shell.");

            for (int j = i + 1; j < field.Count; j++)
            {
                FloatingPlanetoidEntry q = field.GetEntry(j);
                float separation = Vector3.Distance(p.Center, q.Center);
                Assert.True(separation > p.GravityInfluenceRadius + q.GravityInfluenceRadius + 10.0f,
                    $"Planetoids {i} and {j} gravity spheres overlap (sep={separation:F1}m).");
            }
        }

        // 2. Far from planetoids (near Dragon Sun or near 420m shell): Hollow Earth outward gravity (+normalize(pos - hollowCenter)).
        Vector3 nearSunPos = new(70.0f, -15.0f, 10.0f);
        field.EvaluateGravity(nearSunPos, out Vector3 gNearSun, out float accelNearSun, out int domNearSun);
        Assert.Equal(-1, domNearSun);
        Assert.InRange(accelNearSun, 9.0f, 10.5f);
        Assert.True(Vector3.Dot(gNearSun, Vector3.Normalize(nearSunPos - hollowConfig.SphereCenter)) > 0.999f);

        Vector3 nearShellPos = Vector3.Normalize(new Vector3(0.2f, -0.95f, 0.2f)) * 395.0f;
        field.EvaluateGravity(nearShellPos, out Vector3 gNearShell, out _, out int domNearShell);
        Assert.Equal(-1, domNearShell);
        Assert.True(Vector3.Dot(gNearShell, Vector3.Normalize(nearShellPos - hollowConfig.SphereCenter)) > 0.999f);

        // 3. Approaching planetoid 0 smoothly transitions gDir across TransitionBandWidth to -normalize(pos - planet.Center) with 0 GC.
        FloatingPlanetoidEntry targetPlanet = field.GetEntry(0);
        // Approach along a tangent vector perpendicular to Sun->Planet axis so hollowGDir and planetGDir are ~90 degrees apart,
        // verifying smooth angular rotation across TransitionBandWidth.
        Vector3 sunToPlanet = Vector3.Normalize(targetPlanet.Center - hollowConfig.SphereCenter);
        Vector3 perpDir = Vector3.Normalize(Vector3.Cross(sunToPlanet, MathF.Abs(sunToPlanet.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));

        float prevAlignWithPlanet = -2.0f;
        // Warmup EvaluateGravity before measuring GC.
        field.EvaluateGravity(targetPlanet.Center + (perpDir * targetPlanet.GravityInfluenceRadius), out _, out _, out _);

        long gcBeforeEval = GC.GetAllocatedBytesForCurrentThread();
        for (int s = 0; s <= 20; s++)
        {
            float t = s / 20.0f;
            float dist = (targetPlanet.GravityInfluenceRadius + 5.0f) - (t * (targetPlanet.TransitionBandWidth + 12.0f));
            Vector3 probePos = targetPlanet.Center + (perpDir * dist);
            field.EvaluateGravity(probePos, out Vector3 gDir, out float accel, out int domIdx);

            if (!float.IsFinite(gDir.X) || !float.IsFinite(gDir.Y) || !float.IsFinite(gDir.Z) ||
                gDir.Length() < 0.999f || gDir.Length() > 1.001f ||
                !float.IsFinite(accel) || accel < 0.0f)
            {
                Assert.Fail($"Invalid gravity sample at step {s}.");
            }

            Vector3 expectedInward = -perpDir;
            float align = Vector3.Dot(gDir, expectedInward);
            if (align < prevAlignWithPlanet - 1e-4f)
            {
                Assert.Fail($"Gravity direction alignment with planetoid must increase monotonically on approach (step {s}: {align:F4} < {prevAlignWithPlanet:F4}).");
            }
            prevAlignWithPlanet = align;

            if (dist <= targetPlanet.FullGravityRadius - 0.1f && (domIdx != 0 || align <= 0.999f))
            {
                Assert.Fail($"Inside FullGravityRadius gravity must point inward toward planetoid (dom={domIdx}, align={align:F4}).");
            }
        }
        long gcAfterEval = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfterEval - gcBeforeEval);

        // 4. Land on planetoid 0 inside a streaming Hollow Earth world and walk 360 degrees around it using StepSmooth!
        HollowSphereWorld hollow = HollowSphereGenerator.CreateStreamingWorld(in hollowConfig);
        field.CarvePlanetoidChunks(hollow.World, in hollowConfig, 0);

        Vector3 startNormal = Vector3.UnitY;
        float startSurfR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in targetPlanet.Config, startNormal);
        // Start slightly above surface inside planetoid's gravity influence zone (transitioning in).
        Vector3 dropPos = targetPlanet.Center + (startNormal * (startSurfR + 6.0f));
        var body = new RadialBodyState(dropPos, hollowConfig.SphereCenter, gravitySign: 1.0f);

        for (int t = 0; t < 120; t++)
        {
            RadialGravityCollider.StepSmooth(hollow.World, in hollowConfig, in field, ref body, RadialInput.Idle);
        }

        Assert.True(body.IsGrounded, "Player approaching planetoid within GravityInfluenceRadius must land grounded on its surface.");
        Assert.True(Vector3.Dot(body.Up, startNormal) > 0.95f,
            $"Landed body.Up must align radially outward from planetoid pole, got {body.Up}.");

        // Walk continuously around the full 360-degree meridian of the floating planetoid with 0-byte GC.
        const float walkSpeed = 12.0f;
        int walkTicks = (int)MathF.Ceiling((2.0f * MathF.PI * targetPlanet.Radius * 1.15f) / (walkSpeed * RadialGravityCollider.Dt));
        var walkInput = new RadialInput(new Vector2(0.0f, 1.0f), jump: false, moveSpeed: walkSpeed);

        // Warmup 10 ticks before GC measurement.
        for (int t = 0; t < 10; t++)
        {
            RadialGravityCollider.StepSmooth(hollow.World, in hollowConfig, in field, ref body, in walkInput);
        }

        bool visitedFrontEquatorial = false;
        bool visitedSouthPole = false;
        bool visitedBackEquatorial = false;
        bool returnedNorthPole = false;
        int groundedTicks = 0;

        int hitWallCount = 0;
        long gcBeforeWalk = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < walkTicks; t++)
        {
            RadialGravityCollider.StepSmooth(hollow.World, in hollowConfig, in field, ref body, in walkInput);

            if (!float.IsFinite(body.Position.X) || !float.IsFinite(body.Position.Y) || !float.IsFinite(body.Position.Z) ||
                !float.IsFinite(body.Velocity.X) || !float.IsFinite(body.Velocity.Y) || !float.IsFinite(body.Velocity.Z) ||
                body.Up.Length() < 0.999f || body.Up.Length() > 1.001f ||
                body.Forward.Length() < 0.999f || body.Forward.Length() > 1.001f ||
                body.Right.Length() < 0.999f || body.Right.Length() > 1.001f)
            {
                Assert.Fail($"Non-finite or non-orthonormal body state at walk tick {t}.");
            }

            if (body.IsGrounded)
            {
                groundedTicks++;
            }
            if (body.HitWall)
            {
                hitWallCount++;
            }

            Vector3 relDir = Vector3.Normalize(body.Position - targetPlanet.Center);
            if (MathF.Abs(relDir.Y) < 0.25f) visitedFrontEquatorial = true;
            if (visitedFrontEquatorial && relDir.Y < -0.88f) visitedSouthPole = true;
            if (visitedSouthPole && MathF.Abs(relDir.Y) < 0.25f) visitedBackEquatorial = true;
            if (visitedBackEquatorial && relDir.Y > 0.88f) returnedNorthPole = true;
        }
        long gcAfterWalk = GC.GetAllocatedBytesForCurrentThread();

        Vector3 endRelDir = Vector3.Normalize(body.Position - targetPlanet.Center);
        Assert.Equal(0L, gcAfterWalk - gcBeforeWalk);
        Assert.True(visitedFrontEquatorial && visitedSouthPole && visitedBackEquatorial && returnedNorthPole,
            $"Expected full 360 circumnavigation around floating planetoid (front={visitedFrontEquatorial}, south={visitedSouthPole}, back={visitedBackEquatorial}, north={returnedNorthPole}, grounded={groundedTicks}/{walkTicks}, walls={hitWallCount}, endRelDir={endRelDir}, endR={(body.Position - targetPlanet.Center).Length():F2}).");
        Assert.True(groundedTicks >= (int)(walkTicks * 0.95f),
            $"Expected grounded walk around floating planetoid, groundedTicks={groundedTicks}/{walkTicks}.");
    }

    [Fact]
    public void FloatingPlanetoids_CompositeChunkStreaming_CarvesPlanetoidsInsideHollowEarth()
    {
        HollowSphereConfig hollowConfig = HollowSphereConfig.CreateFullScale();
        FloatingPlanetoidField field = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(
            hollowConfig.Seed,
            hollowConfig.SphereCenter);

        HollowSphereWorld hollow = HollowSphereGenerator.CreateStreamingWorld(in hollowConfig);

        // 1. Verify composite SDF & normal combine the 420m Hollow Earth shell and floating planetoids smoothly.
        Vector3 cavityMid = Vector3.Zero;
        Assert.True(field.EvaluateCompositeSdf(cavityMid, in hollowConfig) > 100.0f);

        // Outer RockSlade bedrock band (495m, within BedrockLayerThickness = 8m of 500m OuterRadius) is always solid (< -3m).
        Vector3 shellBedrock = Vector3.UnitY * 495.0f;
        Assert.True(field.EvaluateCompositeSdf(shellBedrock, in hollowConfig) < -3.0f);

        FloatingPlanetoidEntry p0 = field.GetEntry(0);
        Assert.True(field.EvaluateCompositeSdf(p0.Center, in hollowConfig) < -10.0f);

        float p0SurfR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in p0.Config, Vector3.UnitY);
        Vector3 p0SurfPos = p0.Center + (Vector3.UnitY * p0SurfR);
        Vector3 p0Normal = field.EvaluateCompositeNormal(p0SurfPos, in hollowConfig);
        Assert.True(Vector3.Dot(p0Normal, Vector3.UnitY) > 0.7f,
            $"Composite normal at floating planetoid north pole must point +Y into cavity, got {p0Normal}.");

        // 2. Stream chunks covering the 420m Hollow Earth interior shell & 540m Blue Mana Sea.
        ChunkCoord shellChunkCoord = VoxelWorld.WorldToChunk(0, -424, 0, out _, out _, out _);
        CompositeChunkCarveReceipt shellReceipt = field.CarveChunkWithPlanetoids(hollow.World, in hollowConfig, shellChunkCoord);
        Assert.True(shellReceipt.HollowSolidVoxelCount > 0);
        Assert.True(shellReceipt.AirCavityVoxelCount > 0);
        Assert.Equal(0, shellReceipt.IntersectingPlanetoidCount);

        ChunkCoord manaSeaChunkCoord = VoxelWorld.WorldToChunk(0, -520, 0, out _, out _, out _);
        CompositeChunkCarveReceipt manaReceipt = field.CarveChunkWithPlanetoids(hollow.World, in hollowConfig, manaSeaChunkCoord);
        Assert.True(manaReceipt.ManaSeaVoxelCount > 0);
        Voxel manaVoxel = hollow.World.GetVoxel(0, -520, 0);
        Assert.True(manaVoxel.IsFluid);
        Assert.Equal(MaterialId.LiquidWater, manaVoxel.Material);
        Assert.Equal((byte)220, manaVoxel.Bioluminescence);

        // 3. Stream chunks for floating planetoid 0 & 1 and verify both surface & interior voxels are carved inside the 420m cavity!
        int p0Chunks = field.CarvePlanetoidChunks(hollow.World, in hollowConfig, 0);
        int p1Chunks = field.CarvePlanetoidChunks(hollow.World, in hollowConfig, 1);
        Assert.True(p0Chunks > 20 && p1Chunks > 20);

        int p0Cx = (int)MathF.Floor(p0.Center.X);
        int p0Cy = (int)MathF.Floor(p0.Center.Y);
        int p0Cz = (int)MathF.Floor(p0.Center.Z);
        Voxel p0CoreVoxel = hollow.World.GetVoxel(p0Cx, p0Cy, p0Cz);
        Assert.True(p0CoreVoxel.IsSolid, "Floating planetoid core center must be solid destructible rock.");
        Assert.NotEqual(MaterialId.RockSlade, p0CoreVoxel.Material);

        // Exterior space just outside planetoid 0 must remain Air inside the 420m cavity.
        int outsideX = (int)MathF.Round(p0.Center.X + p0.EffectiveOuterRadius + 4.0f);
        Assert.True(hollow.World.GetVoxel(outsideX, p0Cy, p0Cz).IsAir);

        // Polar snow/ice surface biome on floating planetoid 0 must exist.
        int p0PoleY = (int)MathF.Floor(p0.Center.Y + p0SurfR - 0.9f);
        Voxel p0PoleVoxel = hollow.World.GetVoxel(p0Cx, p0PoleY, p0Cz);
        Assert.True(p0PoleVoxel.IsSolid);
        Assert.True(p0PoleVoxel.Material == MaterialId.SolidSnow || p0PoleVoxel.Material == MaterialId.SolidIce,
            $"Expected polar snow/ice on floating planetoid 0 pole, got {p0PoleVoxel.Material}.");
    }

    [Fact]
    public void FloatingPlanetoids_1000TickBudgetAndZeroGC_NoLagSpikes()
    {
        HollowSphereConfig hollowConfig = HollowSphereConfig.CreateFullScale();
        FloatingPlanetoidField field = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(
            hollowConfig.Seed,
            hollowConfig.SphereCenter);

        HollowSphereWorld hollow = HollowSphereGenerator.CreateStreamingWorld(in hollowConfig);
        field.CarvePlanetoidChunks(hollow.World, in hollowConfig, 0);

        // Also stream shell chunks around -Y floor for NPCs on the 420m shell.
        ChunkCoord floorChunk = VoxelWorld.WorldToChunk(0, -420, 0, out _, out _, out _);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    field.CarveChunkWithPlanetoids(
                        hollow.World,
                        in hollowConfig,
                        new ChunkCoord(floorChunk.X + dx, floorChunk.Y + dy, floorChunk.Z + dz));
                }
            }
        }

        // Spawn loop centered on planetoid 0's north hemisphere so local FluidSimulator covers planetoid 0's surface.
        FloatingPlanetoidEntry p0 = field.GetEntry(0);
        float p0NorthR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in p0.Config, Vector3.UnitY);
        Vector3 p0Surface = p0.Center + (Vector3.UnitY * (p0NorthR + 0.5f));

        var loop = new HollowEarthSimulationLoop(hollow, in field, initialPlayerHemisphere: -Vector3.UnitY);
        // Re-center fluid simulator window directly over planetoid 0's north surface so fluids & mining exercise planetoid 0.
        int p0SurfX = (int)MathF.Floor(p0Surface.X);
        int p0SurfY = (int)MathF.Floor(p0Surface.Y);
        int p0SurfZ = (int)MathF.Floor(p0Surface.Z);

        // Position player approaching planetoid 0 inside GravityInfluenceRadius so gravity takeover settles player onto p0.
        loop.SetPlayerBody(new RadialBodyState(p0.Center + (Vector3.UnitY * (p0NorthR + 0.75f)), hollowConfig.SphereCenter, gravitySign: 1.0f));
        loop.SetPlayerStriker(StrikerGeometry.CreatePickaxe(
            massKg: 3.5f,
            velocityMs: 24.0f,
            tipAreaMm2: 1.5f,
            sharpnessRatio: 1.2f,
            strikerMaterial: MaterialId.MetalSteel));

        // Spawn NPCs on planetoid 0 AND on the 420m Hollow Earth shell.
        loop.SpawnEntityAtPosition(HollowEarthEntityRole.ManaGrazer, p0Surface + (Vector3.UnitX * 3.0f), health: 90.0f);
        loop.SpawnEntityAtPosition(HollowEarthEntityRole.Predator, p0Surface + (Vector3.UnitZ * 5.0f), health: 120.0f);
        loop.SpawnEntity(HollowEarthEntityRole.ManaGrazer, -Vector3.UnitY, health: 90.0f);

        // Inject radial water near player's initial FluidSimulator window on the 420m shell.
        float shellInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, -Vector3.UnitY);
        int shellAirY = (int)MathF.Floor(-shellInnerR + 4.0f);
        loop.TryInjectWater(0, shellAirY, 0, 7);
        loop.TryInjectWater(1, shellAirY, 0, 7);

        // Warmup 120 ticks (exercising move, jump+land, mine, place, combat, fluids, dirty-box structural scan) before timing & GC measurement.
        for (ulong w = 0; w < 120; w++)
        {
            var warmInput = new HollowEarthPlayerInput(
                moveDirection: new Vector2(0.3f, 0.9f),
                jump: w == 20,
                mineRequested: w == 10,
                placeRequested: w == 12,
                strikeRequested: w == 14,
                injectWaterRequested: w == 16,
                useExplicitTarget: true,
                targetX: p0SurfX + 2,
                targetY: p0SurfY - 2,
                targetZ: p0SurfZ,
                placeX: p0SurfX + 2,
                placeY: p0SurfY + 4,
                placeZ: p0SurfZ,
                placeMaterial: MaterialId.SoilLoam,
                strikeTargetIndex: 0,
                aimDirection: Vector3.UnitX,
                waterDepth: 7);

            loop.Tick(w, in warmInput);
        }

        Assert.Equal(0, loop.PlayerDominantPlanetoidIndex);
        Assert.True(loop.PlayerBody.IsGrounded, $"Player must be grounded on floating planetoid 0 after warmup (pos={loop.PlayerBody.Position}, vel={loop.PlayerBody.Velocity}, flags={loop.PlayerBody.Flags}).");

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long totalStartTs = Stopwatch.GetTimestamp();
        double maxTickMs = 0.0;

        for (ulong tick = 120; tick < 1120; tick++)
        {
            bool doMine = (tick % 40UL) == 5UL;
            bool doPlace = (tick % 40UL) == 15UL;
            bool doWater = (tick % 60UL) == 25UL;
            bool doJump = (tick % 120UL) == 0UL;

            int offset = (int)((tick / 40UL) % 4UL) - 1;
            var tickInput = new HollowEarthPlayerInput(
                moveDirection: new Vector2(0.25f, 0.96f),
                jump: doJump,
                mineRequested: doMine,
                placeRequested: doPlace,
                strikeRequested: false,
                injectWaterRequested: doWater,
                forceStructuralScan: false,
                useExplicitTarget: true,
                targetX: p0SurfX + offset,
                targetY: p0SurfY - 2,
                targetZ: p0SurfZ + 2,
                placeX: p0SurfX + offset,
                placeY: p0SurfY + 4,
                placeZ: p0SurfZ + 3,
                placeMaterial: MaterialId.SoilLoam,
                aimDirection: Vector3.UnitX,
                waterDepth: 7);

            long t0 = Stopwatch.GetTimestamp();
            HollowEarthTickSummary summary = loop.Tick(tick, in tickInput);
            long t1 = Stopwatch.GetTimestamp();

            double tickMs = (t1 - t0) * 1000.0 / Stopwatch.Frequency;
            if (tickMs > maxTickMs)
            {
                maxTickMs = tickMs;
            }

            if (!float.IsFinite(summary.MaxFluidPressureKPa) ||
                !float.IsFinite(summary.PlayerSunDot) ||
                !float.IsFinite(loop.PlayerBody.Position.X) ||
                !float.IsFinite(loop.PlayerBody.Position.Y) ||
                !float.IsFinite(loop.PlayerBody.Position.Z))
            {
                Assert.Fail($"Non-finite simulation state at tick {tick}.");
            }
        }

        long totalEndTs = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        double avgTickMs = ((totalEndTs - totalStartTs) * 1000.0 / Stopwatch.Frequency) / 1000.0;
        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(avgTickMs < 1.0, $"Average 60Hz tick exceeded 1.0ms budget: {avgTickMs:F4}ms.");
        Assert.True(maxTickMs < 16.66, $"Max single tick exceeded 16.66ms frame budget: {maxTickMs:F4}ms.");
        Assert.True(loop.TotalVoxelsMined > 0, "Expected kinetic mining during 1,000-tick run.");
        Assert.True(loop.TotalVoxelsPlaced > 0, "Expected voxel placement during 1,000-tick run.");
    }

    [Fact]
    public void RadialFluidAndScanner_BudgetedRingCursorAndScanLocalBox_EnforcedAndZeroGC()
    {
        // 1. Verify RadialFluidSimulator caps per-tick active cell processing via amortized ring cursor.
        var sim = new RadialFluidSimulator(
            sphereCenter: Vector3.Zero,
            originX: -12, originY: -28, originZ: -12,
            sizeX: 25, sizeY: 25, sizeZ: 25,
            gravitySign: 1.0f);

        // Build solid outer floor at y = -26 and inject 1,500 active water cells above it (> DefaultMaxActiveCellsPerTick = 512).
        for (int z = -12; z <= 12; z++)
        {
            for (int x = -12; x <= 12; x++)
            {
                sim.SetSolid(x, -26, z, MaterialId.RockSlade);
            }
        }

        int seededCells = 0;
        for (int y = -22; y <= -20; y++)
        {
            for (int z = -11; z <= 11; z++)
            {
                for (int x = -11; x <= 11; x++)
                {
                    if (seededCells < 1500)
                    {
                        sim.SetWaterDepth(x, y, z, 5);
                        seededCells++;
                    }
                }
            }
        }

        int totalWater = sim.TotalWaterVolume;
        Assert.Equal(1500 * 5, totalWater);
        Assert.True(sim.ActiveCellCount == 1500);

        // Warmup
        sim.Step(0);
        Assert.Equal(RadialFluidSimulator.DefaultMaxActiveCellsPerTick, sim.LastTickProcessedCells);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tStart = Stopwatch.GetTimestamp();
        for (ulong t = 1; t <= 60; t++)
        {
            sim.Step(t);
            if (sim.LastTickProcessedCells > RadialFluidSimulator.DefaultMaxActiveCellsPerTick)
            {
                Assert.Fail($"Processed cells {sim.LastTickProcessedCells} exceeded budget {RadialFluidSimulator.DefaultMaxActiveCellsPerTick}.");
            }
        }
        long tEnd = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.Equal(totalWater, sim.TotalWaterVolume);
        double avgFluidMs = ((tEnd - tStart) * 1000.0 / Stopwatch.Frequency) / 60.0;
        Assert.True(avgFluidMs < 1.0, $"Budgeted fluid step exceeded 1.0ms average: {avgFluidMs:F4}ms.");

        // 2. Verify RadialStructuralScanner.ScanLocalBox clamps radius <= 6 and runs in < 1.0ms with 0 GC.
        HollowSphereConfig hollowCfg = HollowSphereConfig.CreateFullScale();
        HollowSphereWorld world = HollowSphereGenerator.CreateStreamingWorld(in hollowCfg);
        ChunkCoord cc = VoxelWorld.WorldToChunk(0, -420, 0, out _, out _, out _);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    HollowSphereGenerator.CarveChunk(world.World, in hollowCfg, new ChunkCoord(cc.X + dx, cc.Y + dy, cc.Z + dz));
                }
            }
        }

        var scanner = new RadialStructuralScanner(
            hollowCfg.SphereCenter,
            hollowCfg.OuterRadius - hollowCfg.BedrockLayerThickness,
            -32, -452, -32, 65, 65, 65,
            gravitySign: 1.0f,
            anchorAtInnerCore: false);

        Span<RadialCaveInEvent> events = stackalloc RadialCaveInEvent[64];
        // Warmup
        scanner.ScanLocalBox(world.World, 0, -422, 0, scanRadius: 20, events);

        long scanGcBefore = GC.GetAllocatedBytesForCurrentThread();
        long scanT0 = Stopwatch.GetTimestamp();
        for (int i = 0; i < 20; i++)
        {
            scanner.ScanLocalBox(world.World, 0, -422, 0, scanRadius: 20, events);
        }
        long scanT1 = Stopwatch.GetTimestamp();
        long scanGcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, scanGcAfter - scanGcBefore);
        double avgScanMs = ((scanT1 - scanT0) * 1000.0 / Stopwatch.Frequency) / 20.0;
        Assert.True(avgScanMs < 1.0, $"ScanLocalBox exceeded 1.0ms average: {avgScanMs:F4}ms.");
    }

    [Fact]
    public void FloatingPlanetoids_SpawnOnPlanetoid_HasClearanceAndStandsGrounded()
    {
        for (int idx = 0; idx < 4; idx++)
        {
            HollowEarthSimulationLoop loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
                HollowEarthSeedMirror.CanonicalTestSeed,
                spawnPlanetoidIndex: idx);

            Assert.Equal(idx, loop.PlayerDominantPlanetoidIndex);
            Assert.True(loop.PlayerBody.IsGrounded, $"Expected grounded spawn on floating planetoid {idx}.");

            FloatingPlanetoidEntry planet = loop.PlanetoidField.GetEntry(idx);
            Vector3 outwardDir = Vector3.Normalize(loop.PlayerBody.Position - planet.Center);

            // Inward gravity (GravitySign = -1f) => local Up points outward (+normalize(pos - planet.Center)).
            Assert.True(Vector3.Dot(loop.PlayerBody.Up, outwardDir) > 0.995f,
                $"Planetoid {idx} local Up must point outward (+normalize(pos - planet.Center)), got {loop.PlayerBody.Up}.");
            Assert.True(Vector3.Dot(loop.PlayerBody.GravityDirection, -outwardDir) > 0.995f,
                $"Planetoid {idx} gravity must point inward toward planetoid center.");

            // Verify 2-block outward headroom clearance in both composite SDF and carved VoxelWorld.
            ReadOnlySpan<float> checkHeights = [0.6f, 1.0f, 1.5f, 2.0f];
            for (int h = 0; h < checkHeights.Length; h++)
            {
                Vector3 probe = loop.PlayerBody.Position + (outwardDir * checkHeights[h]);
                float sdf = loop.PlanetoidField.EvaluateCompositeSdf(probe, loop.Config);
                Assert.True(sdf > 0.2f, $"Expected open air SDF clearance at +{checkHeights[h]}m on planetoid {idx}, got {sdf:F3}.");

                int vx = (int)MathF.Floor(probe.X);
                int vy = (int)MathF.Floor(probe.Y);
                int vz = (int)MathF.Floor(probe.Z);
                Assert.False(loop.World.GetVoxel(vx, vy, vz).IsSolid,
                    $"Expected non-solid voxel clearance at +{checkHeights[h]}m ({vx},{vy},{vz}) on planetoid {idx}.");
            }

            // Step 30 idle & walking ticks and verify the player stays grounded on the chosen planetoid.
            for (ulong t = 0; t < 30; t++)
            {
                var input = new HollowEarthPlayerInput(t < 15 ? Vector2.Zero : new Vector2(0.0f, 1.0f));
                loop.Tick(t, in input);
            }

            Assert.Equal(idx, loop.PlayerDominantPlanetoidIndex);
            Assert.True(loop.PlayerBody.IsGrounded, $"Player must remain grounded on floating planetoid {idx} after walking.");
        }
    }

    [Fact]
    public void FloatingPlanetoids_SummonFlyingMountSpell_FlyToPlanetoidAndDismount_WithZeroGC()
    {
        Assert.True(Marshal.SizeOf<RadialFlyingMountState>() > 0);

        HollowEarthSimulationLoop loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            HollowEarthSeedMirror.CanonicalTestSeed,
            spawnPlanetoidIndex: -1);

        Assert.Equal(-1, loop.PlayerDominantPlanetoidIndex);
        Assert.True(loop.PlayerBody.IsGrounded, "Player must start grounded on the 420m Hollow Earth inner shell.");

        // 1. Cast Rideable Flying Mount Summon Spell (~3m ahead, 2-block clearance, oriented to player's local frame).
        bool summoned = loop.TryCastSummonFlyingMountSpell();
        Assert.True(summoned, "Expected flying mount summon spell to succeed on Hollow Earth inner shell.");
        Assert.True(loop.FlyingMount.IsSummoned);
        Assert.False(loop.FlyingMount.IsRidden);

        float distToMount = Vector3.Distance(loop.PlayerBody.Position, loop.FlyingMount.Position);
        Assert.InRange(distToMount, 2.5f, 4.0f);
        Assert.True(Vector3.Dot(loop.FlyingMount.Up, loop.PlayerBody.Up) > 0.99f);
        Assert.True(Vector3.Dot(loop.FlyingMount.Forward, loop.PlayerBody.Forward) > 0.99f);

        // 2. Mount the summoned Cavern Wyvern / Sky Drake.
        Assert.True(loop.TryMountOrDismount());
        Assert.True(loop.IsRidingFlyingMount);
        Assert.True(loop.FlyingMount.IsRidden);

        FloatingPlanetoidEntry targetPlanet = loop.PlanetoidField.GetEntry(0);
        // Aim for a staging point 10m above targetPlanet's surface facing the Hollow Earth center.
        Vector3 arrivalApproachDir = Vector3.Normalize(loop.SphereCenter - targetPlanet.Center);
        float arrivalSurfR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in targetPlanet.Config, arrivalApproachDir);
        Vector3 hoverTarget = targetPlanet.Center + (arrivalApproachDir * (arrivalSurfR + 9.0f));

        // Warmup mounted flight + dismount/hover + on-foot tick before measuring 0-byte steady-state GC.
        Vector3 warmAim = Vector3.Normalize(hoverTarget - loop.FlyingMount.Position);
        loop.Tick(0, new HollowEarthPlayerInput(new Vector2(0.0f, 1.0f), jump: true, aimDirection: warmAim));

        float initialWingPhase = loop.FlyingMount.WingPhase;
        ulong tick = 1;
        bool reachedApproachZone = false;

        long gcBeforeFlight = GC.GetAllocatedBytesForCurrentThread();

        // 3. Fly smoothly in 3D across the 420m Hollow Earth cavity toward floating planetoid 0 (WASD + Climb/Descend).
        for (int i = 0; i < 1800; i++, tick++)
        {
            Vector3 toTarget = hoverTarget - loop.FlyingMount.Position;
            float dist = toTarget.Length();
            if (dist <= 3.5f && loop.PlayerDominantPlanetoidIndex == 0)
            {
                reachedApproachZone = true;
                break;
            }

            Vector3 aim = Vector3.Normalize(toTarget);
            bool climb = (i % 12) < 2; // Exercise Jump ascend input without falling.
            bool descend = false;
            var flyInput = new HollowEarthPlayerInput(
                moveDirection: new Vector2(0.0f, 1.0f),
                jump: climb,
                aimDirection: aim,
                crouch: descend);

            loop.Tick(tick, in flyInput);

            if (!float.IsFinite(loop.FlyingMount.Position.X) ||
                !float.IsFinite(loop.FlyingMount.Velocity.X) ||
                !float.IsFinite(loop.FlyingMount.Stamina) ||
                !float.IsFinite(loop.FlyingMount.WingPhase))
            {
                Assert.Fail($"Non-finite mount state at flight tick {tick}.");
            }
        }

        long gcAfterFlight = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfterFlight - gcBeforeFlight);

        Assert.True(reachedApproachZone,
            $"Mount failed to reach planetoid 0 approach zone (pos={loop.FlyingMount.Position}, target={hoverTarget}, dom={loop.PlayerDominantPlanetoidIndex}).");
        Assert.NotEqual(initialWingPhase, loop.FlyingMount.WingPhase);
        Assert.Equal(0, loop.PlayerDominantPlanetoidIndex);

        long gcBeforeCrouchAndDismount = GC.GetAllocatedBytesForCurrentThread();

        // Exercise Crouch descend briefly while mounted before dismounting.
        for (int i = 0; i < 5; i++, tick++)
        {
            loop.Tick(tick, new HollowEarthPlayerInput(Vector2.Zero, crouch: true));
        }

        // 4. Dismount near floating planetoid 0 and let RadialGravityCollider.StepSmooth land the player via proximity gravity!
        if (!loop.TryMountOrDismount())
        {
            Assert.Fail("Expected TryMountOrDismount() to dismount.");
        }
        if (loop.IsRidingFlyingMount || !loop.FlyingMount.IsSummoned || loop.FlyingMount.IsRidden)
        {
            Assert.Fail("Expected dismounted flying mount state.");
        }

        bool landedOnPlanetoid = false;
        for (int i = 0; i < 180; i++, tick++)
        {
            loop.Tick(tick, HollowEarthPlayerInput.Idle);
            if (loop.PlayerBody.IsGrounded && loop.PlayerDominantPlanetoidIndex == 0)
            {
                landedOnPlanetoid = true;
                break;
            }
        }

        long gcAfterDismountAndLanding = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfterDismountAndLanding - gcBeforeCrouchAndDismount);
        Assert.True(landedOnPlanetoid,
            $"Expected player to land grounded on floating planetoid 0 after dismounting (grounded={loop.PlayerBody.IsGrounded}, dom={loop.PlayerDominantPlanetoidIndex}, pos={loop.PlayerBody.Position}).");

        Vector3 landedOutward = Vector3.Normalize(loop.PlayerBody.Position - targetPlanet.Center);
        Assert.True(Vector3.Dot(loop.PlayerBody.Up, landedOutward) > 0.96f,
            $"Landed player Up must align radially outward from planetoid 0 under inward proximity gravity, got {loop.PlayerBody.Up}.");
    }
}
