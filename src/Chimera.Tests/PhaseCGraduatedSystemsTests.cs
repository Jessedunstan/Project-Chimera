using System;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;

namespace Chimera.Tests;

/// <summary>
/// Independent verification suite (Invariant VI) for Phase C graduated Chimera.Core subsystems:
/// DualContourMesh, ThermalStackAirwaySolver, DfNecromancyCoreEngine limb/thrall extensions,
/// GeothermalThermodynamicsEngine + PhaseChangeRule + VoxelThermalState + SteamExplosionEvent,
/// and HollowEarthRadial (SeedMirror, DragonSunLighting, HollowSphereGenerator, RadialGravityCollider,
/// RadialFluidSimulator, RadialStructuralScanner, HollowEarthSimulationLoop).
/// Verifies both runtime behavioral correctness and 0-byte steady-state GC allocations.
/// </summary>
public sealed class PhaseCGraduatedSystemsTests
{
    // =========================================================================
    // 1. DUAL CONTOUR MESH
    // =========================================================================

    [Fact]
    public void DualContourMesh_PopulateFromChunkMesh_CopiesGeometryAndAllocatesZeroBytesInSteadyState()
    {
        var source = new ChunkMeshData(initialVertexCapacity: 16, initialIndexCapacity: 24);
        source.AddQuad(
            new Vector3(0f, 0f, 0f),
            new Vector3(1f, 0f, 0f),
            new Vector3(1f, 1f, 0f),
            new Vector3(0f, 1f, 0f),
            Vector3.UnitZ,
            Vector4.One,
            1.0f,
            1.0f);

        var mesh = new DualContourMesh();
        mesh.PopulateFromChunkMesh(source, MaterialId.RockGranite);

        Assert.Equal(4, mesh.VertexCount);
        Assert.Equal(6, mesh.IndexCount);
        Assert.Equal(4, mesh.VertexSpan.Length);
        Assert.Equal(6, mesh.IndexSpan.Length);
        Assert.Equal((ushort)MaterialId.RockGranite, mesh.VertexSpan[0].MaterialId);
        Assert.Equal(new Vector3(1f, 1f, 0f), mesh.VertexSpan[2].Position);
        Assert.Equal(Vector3.UnitZ, mesh.VertexSpan[0].Normal);

        // Warm up once more, then assert 0-byte steady-state GC across Reset + PopulateFromChunkMesh
        mesh.Reset();
        Assert.Equal(0, mesh.VertexCount);
        Assert.Equal(0, mesh.IndexCount);
        mesh.PopulateFromChunkMesh(source, MaterialId.RockBasalt);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            mesh.Reset();
            mesh.PopulateFromChunkMesh(source, MaterialId.RockBasalt);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);

        // Empty source resets cleanly
        var emptySource = new ChunkMeshData();
        mesh.PopulateFromChunkMesh(emptySource);
        Assert.Equal(0, mesh.VertexCount);
        Assert.Equal(0, mesh.IndexCount);
    }

    // =========================================================================
    // 2. THERMAL STACK AIRWAY SOLVER
    // =========================================================================

    [Fact]
    public void ThermalStackAirwaySolver_StackDraftFlushesChokeDamp_AndBreachCollapsesSuction_ZeroGc()
    {
        float ambientDensity = ThermalStackAirwaySolver.CalculateAirDensity(293.15f);
        float hotDensity = ThermalStackAirwaySolver.CalculateAirDensity(750.0f);
        Assert.True(ambientDensity > hotDensity);

        var solver = new ThermalStackAirwaySolver(hearthTempK: 750.0f, ambientTempK: 293.15f, chimneyHeightM: 55.0f);
        Assert.True(solver.IsChimneySealed);
        Assert.True(solver.StackPressurePa > 200.0f);
        Assert.True(solver.DraftVelocityMs > ThermalStackAirwaySolver.EntrainmentThresholdMs);
        Assert.Equal(1.0f, solver.SumpChokeDampConcentration, 3);

        // Initially sump is choked: torch extinguished, canary distressed
        Assert.Equal(SafetyTorchState.Extinguished, solver.EvaluateTorchState(0f, -24f, 0f));
        Assert.Equal(CagedCanaryState.Distressed, solver.EvaluateCanaryState(0f, -24f, 0f));

        // Step 10Hz via 60Hz micro-ticks until choke damp flushes out of sump
        for (ulong tick = 0; tick < 3600; tick++)
        {
            solver.StepMicroTick(tick);
        }

        Assert.True(solver.SumpChokeDampConcentration < 0.05f);
        Assert.Equal(SafetyTorchState.TiltingWithDraft, solver.EvaluateTorchState(0f, -24f, 0f));
        Assert.Equal(CagedCanaryState.Singing, solver.EvaluateCanaryState(0f, -24f, 0f));

        // Build sealed voxel chimney flue and then breach one wall voxel
        var world = new VoxelWorld();
        for (int dy = -19; dy <= ThermalStackAirwaySolver.ChimneyFlueTopY - 1; dy++)
        {
            for (int dx = 11; dx <= 14; dx++)
            {
                world.SetVoxel(dx, dy, -1, Voxel.CreateSolid(MaterialId.RockGranite));
                world.SetVoxel(dx, dy, 2, Voxel.CreateSolid(MaterialId.RockGranite));
            }
            for (int dz = 0; dz <= 1; dz++)
            {
                world.SetVoxel(11, dy, dz, Voxel.CreateSolid(MaterialId.RockGranite));
                world.SetVoxel(14, dy, dz, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        solver.ScanVoxelChimneyBreaches(world);
        Assert.True(solver.IsChimneySealed);
        Assert.Equal(0, solver.BreachCount);

        float sealedPressure = solver.StackPressurePa;
        world.SetVoxel(11, 5, 0, Voxel.Air);
        world.SetVoxel(11, 6, 0, Voxel.Air);
        world.SetVoxel(11, 7, 0, Voxel.Air);
        world.SetVoxel(11, 8, 0, Voxel.Air);
        solver.ScanVoxelChimneyBreaches(world);

        Assert.False(solver.IsChimneySealed);
        Assert.Equal(4, solver.BreachCount);
        Assert.True(solver.StackPressurePa < sealedPressure * 0.1f);
        Assert.Equal(CagedCanaryState.Wobbling, solver.EvaluateCanaryState(0f, 0f, 0f));

        // Steady-state 0-byte GC check
        solver.StepMicroTick(6UL);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 0; t < 300; t++)
        {
            solver.StepMicroTick(t);
            _ = solver.EvaluateTorchState(0f, -24f, 0f);
            _ = solver.EvaluateCanaryState(0f, -24f, 0f);
            solver.ScanVoxelChimneyBreaches(world);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    // =========================================================================
    // 3. DF NECROMANCY CORE ENGINE (LIMB REANIMATION & THRALL STRIKE)
    // =========================================================================

    [Fact]
    public void DfNecromancyCoreEngine_ReanimateLimbStepAndStrike_BehavesPhysicallyWithZeroGc()
    {
        Assert.Equal(130000.0f, DfNecromancyCoreEngine.HumanBoneFractureKPa);

        var ear = DfBodyPartAnatomy.CreateEarOrCartilageAppendage(partId: 7, parentPartId: 1);
        Assert.False(DfNecromancyCoreEngine.CanReanimateLimb(in ear, 0.002f));

        var headAnatomy = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 1, parentPartId: 0);
        var armAnatomy = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 4, parentPartId: 0);
        Assert.False(DfNecromancyCoreEngine.CanReanimateLimb(in headAnatomy, DfNecromancyCoreEngine.MinReanimationVolumeM3 * 0.5f));
        Assert.True(DfNecromancyCoreEngine.CanReanimateLimb(in headAnatomy, 0.004f));
        Assert.True(DfNecromancyCoreEngine.CanReanimateLimb(in armAnatomy, 0.002f));

        DfReanimatedThrall headThrall = DfNecromancyCoreEngine.ReanimateLimb(
            thrallId: 101,
            sourcePawnId: 42,
            in headAnatomy,
            position: new Vector3(0f, 1f, 0f),
            massKg: 4.5f,
            volumeM3: 0.004f,
            speedMultiplier: 1.5f);

        Assert.True(headThrall.IsActive);
        Assert.False(headThrall.IsDestroyed);
        Assert.Equal(DfThrallKind.SeveredHead, headThrall.Kind);
        Assert.True(headThrall.HasBiteAttack);
        Assert.True(headThrall.BoneFractureThresholdKPa >= 40000f);

        DfReanimatedThrall handThrall = DfNecromancyCoreEngine.ReanimateLimb(
            thrallId: 102,
            sourcePawnId: 42,
            in armAnatomy,
            position: new Vector3(0f, 1f, 0f));
        Assert.Equal(DfThrallKind.SeveredHandOrFoot, handThrall.Kind);
        Assert.False(handThrall.HasBiteAttack);

        // Steering advances thrall toward target
        Vector3 targetPos = new(10f, 1f, 0f);
        float initialDist = Vector3.Distance(headThrall.Position, targetPos);
        for (int i = 0; i < 60; i++)
        {
            DfNecromancyCoreEngine.StepThrall(ref headThrall, targetPos);
        }
        float afterDist = Vector3.Distance(headThrall.Position, targetPos);
        Assert.True(afterDist < initialDist);
        Assert.True(headThrall.Position.X > 0.5f);

        // Physical bite strike inflicts anatomical damage and bleed/pain
        var victimPart = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 5, parentPartId: 0);
        DfWoundOutcome wound = DfNecromancyCoreEngine.ExecuteThrallStrike(in headThrall, ref victimPart);
        Assert.True(wound.PenetratedLayerIndex >= 0);
        Assert.True(wound.PainInflicted > 0f || victimPart.AccumulatedDamage > 0f);

        // Health bridge damages PawnHealthSet
        var health = PawnHealthSet.CreateFresh();
        float beforeHealth = health.GetOverallHealthFraction();
        DfNecromancyCoreEngine.ExecuteThrallStrikeOnHealth(in headThrall, ref health);
        Assert.True(health.GetOverallHealthFraction() < beforeHealth);
        Assert.True(health.BloodLoss > 0f);

        // Kinetic strike against thrall eventually destroys it
        for (int s = 0; s < 10 && headThrall.IsActive; s++)
        {
            DfNecromancyCoreEngine.ApplyKineticStrikeToThrall(ref headThrall, 50000f, 20f, 1.0f, out _);
        }
        Assert.True(headThrall.IsDestroyed);
        Assert.False(headThrall.IsActive);

        // Zero-GC steady-state verification
        DfReanimatedThrall gcThrall = DfNecromancyCoreEngine.ReanimateLimb(103, 7, in armAnatomy, Vector3.Zero);
        var gcTarget = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 3, parentPartId: 0);
        var gcHealth = PawnHealthSet.CreateFresh();
        DfNecromancyCoreEngine.StepThrall(ref gcThrall, new Vector3(20f, 0f, 0f));
        _ = DfNecromancyCoreEngine.ExecuteThrallStrike(in gcThrall, ref gcTarget);
        DfNecromancyCoreEngine.ExecuteThrallStrikeOnHealth(in gcThrall, ref gcHealth);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            gcThrall.Position = Vector3.Zero;
            DfNecromancyCoreEngine.StepThrall(ref gcThrall, new Vector3(20f, 0f, 0f));
            _ = DfNecromancyCoreEngine.ExecuteThrallStrike(in gcThrall, ref gcTarget);
            DfNecromancyCoreEngine.ExecuteThrallStrikeOnHealth(in gcThrall, ref gcHealth);
            _ = DfNecromancyCoreEngine.CanReanimateLimb(in armAnatomy, 0.002f);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    // =========================================================================
    // 4. GEOTHERMAL THERMODYNAMICS, PHASE CHANGE & STEAM EXPLOSIONS
    // =========================================================================

    [Fact]
    public void GeothermalThermodynamics_PhaseChangesConductionConvectionAndFlashSteam_ZeroGc()
    {
        // PhaseChangeRule transitions
        var coldWater = VoxelThermalState.CreateDefault(MaterialId.LiquidWater, 268.15f);
        Assert.True(PhaseChangeRule.EvaluatePhaseChange(in coldWater, out var freezeRes));
        Assert.Equal(MaterialId.SolidIce, freezeRes.TargetMaterial);
        Assert.Equal((byte)1, freezeRes.PhaseTransitionType);

        var hotIce = VoxelThermalState.CreateDefault(MaterialId.SolidIce, 280.0f);
        Assert.True(PhaseChangeRule.EvaluatePhaseChange(in hotIce, out var meltRes));
        Assert.Equal(MaterialId.LiquidWater, meltRes.TargetMaterial);

        var boilingWater = VoxelThermalState.CreateDefault(MaterialId.LiquidWater, 380.0f);
        Assert.True(PhaseChangeRule.EvaluatePhaseChange(in boilingWater, out var boilRes));
        Assert.Equal(MaterialId.None, boilRes.TargetMaterial);
        Assert.Equal((byte)3, boilRes.PhaseTransitionType);

        var coolMagma = VoxelThermalState.CreateDefault(MaterialId.LiquidMagma, 900.0f);
        Assert.True(PhaseChangeRule.EvaluatePhaseChange(in coolMagma, out var quenchRes));
        Assert.Equal(MaterialId.RockObsidian, quenchRes.TargetMaterial);

        var moltenBasalt = VoxelThermalState.CreateDefault(MaterialId.RockBasalt, 1500.0f);
        Assert.True(PhaseChangeRule.EvaluatePhaseChange(in moltenBasalt, out var basaltMelt));
        Assert.Equal(MaterialId.LiquidMagma, basaltMelt.TargetMaterial);

        // Engine simulation: magma column convection + water flash steam + obsidian quench + rock shatter
        var engine = new GeothermalThermodynamicsEngine(6, 6, 6);
        engine.SetCell(2, 1, 2, MaterialId.LiquidMagma, 1500.0f);
        engine.SetCell(2, 2, 2, MaterialId.LiquidMagma, 1250.0f);
        engine.SetCell(2, 3, 2, MaterialId.LiquidWater, 293.15f);
        engine.SetCell(2, 4, 2, MaterialId.RockLimestone, 293.15f);
        engine.SetCell(1, 2, 2, MaterialId.RockGranite, 293.15f);

        engine.Step(0UL);

        ReadOnlySpan<SteamExplosionEvent> events = engine.GetRecentExplosions();
        Assert.Equal(1, events.Length);
        Assert.True(events[0].PressureKPa > 1250.0f);
        Assert.True(events[0].SteamVolumeLiters > 1_000_000.0f);
        Assert.True(events[0].ShatteredRock);
        Assert.Equal(1, engine.TotalSteamExplosions);
        Assert.Equal(1, engine.TotalQuenchedObsidian);
        Assert.Equal(1, engine.ShatteredOverhangBlocks);
        Assert.Equal(MaterialId.RockObsidian, engine.GetCell(2, 2, 2).Material);
        Assert.Equal(MaterialId.None, engine.GetCell(2, 3, 2).Material);
        Assert.Equal(MaterialId.None, engine.GetCell(2, 4, 2).Material);
        Assert.True(engine.GetCell(1, 2, 2).TemperatureKelvin > 293.15f);

        // Steady-state 0-byte GC check
        for (ulong t = 1; t < 10; t++) engine.Step(t);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 10; t < 110; t++)
        {
            engine.Step(t);
            _ = engine.GetRecentExplosions();
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    // =========================================================================
    // 5. HOLLOW EARTH RADIAL — SEED MIRROR, DRAGON SUN, SPHERE GENERATOR
    // =========================================================================

    [Fact]
    public void HollowEarthSeedMirrorAndDragonSun_DeterministicAndIsotropicAcross360Degrees_ZeroGc()
    {
        Assert.Equal(HollowEarthSeedMirror.CanonicalTestSeed, HollowEarthSeedMirror.ParseOrHashSeed("3249654f4f44954"));

        ulong s1 = HollowEarthSeedMirror.DeriveSubSeed(HollowEarthSeedMirror.CanonicalTestSeed, "test_lane"u8);
        ulong s2 = HollowEarthSeedMirror.DeriveSubSeed(HollowEarthSeedMirror.CanonicalTestSeed, "test_lane"u8);
        ulong s3 = HollowEarthSeedMirror.DeriveSubSeed(HollowEarthSeedMirror.CanonicalTestSeed, "other_lane"u8);
        Assert.Equal(s1, s2);
        Assert.NotEqual(s1, s3);

        var mirrorA = new HollowEarthSeedMirror();
        var mirrorB = new HollowEarthSeedMirror();
        var worldA = mirrorA.CreateBaselineWorld(new ChunkCoord(0, 0, 0), new ChunkCoord(0, 0, 0));
        var worldB = mirrorB.CreateBaselineWorld(new ChunkCoord(0, 0, 0), new ChunkCoord(0, 0, 0));

        // Warm-up remesh once, then assert determinism and 0-byte steady-state GC
        BaselineTickReceipt warmA = HollowEarthSeedMirror.VerifyBaselineTick(worldA, 0UL);
        BaselineTickReceipt warmB = HollowEarthSeedMirror.VerifyBaselineTick(worldB, 0UL);
        Assert.Equal(warmA, warmB);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 1; t <= 30; t++)
        {
            BaselineTickReceipt rA = HollowEarthSeedMirror.VerifyBaselineTick(worldA, t);
            BaselineTickReceipt rB = HollowEarthSeedMirror.VerifyBaselineTick(worldB, t);
            Assert.True(rA.Equals(rB));
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);

        // Dragon Sun isotropic 360-degree lighting: floor (-Y), wall (+X), ceiling (+Y)
        var sun = new DragonSunLighting();
        float r = 28.0f;
        DragonSunSample floorSample = sun.EvaluateSurface(new Vector3(0f, -r, 0f), Vector3.UnitY, 42UL);
        DragonSunSample wallSample = sun.EvaluateSurface(new Vector3(r, 0f, 0f), -Vector3.UnitX, 42UL);
        DragonSunSample ceilSample = sun.EvaluateSurface(new Vector3(0f, r, 0f), -Vector3.UnitY, 42UL);
        DragonSunSample shadowedSample = sun.EvaluateSurface(new Vector3(0f, r, 0f), Vector3.UnitY, 42UL);

        Assert.Equal(1.0f, floorSample.SunDot, 4);
        Assert.Equal(1.0f, wallSample.SunDot, 4);
        Assert.Equal(1.0f, ceilSample.SunDot, 4);
        Assert.Equal(floorSample.Irradiance, wallSample.Irradiance, 4);
        Assert.Equal(floorSample.Irradiance, ceilSample.Irradiance, 4);
        Assert.Equal(RadialSurfaceClassification.SunlitSlope, floorSample.Classification);
        Assert.Equal(RadialSurfaceClassification.SunlitSlope, ceilSample.Classification);
        Assert.Equal(RadialSurfaceClassification.Shadowed, shadowedSample.Classification);
        Assert.Equal(0.0f, shadowedSample.Irradiance);

        Span<Vector3> batchPos = stackalloc Vector3[3]
        {
            new Vector3(0f, -r, 0f),
            new Vector3(r, 0f, 0f),
            new Vector3(0f, r, 0f)
        };
        Span<Vector3> batchNorm = stackalloc Vector3[3]
        {
            Vector3.UnitY,
            -Vector3.UnitX,
            -Vector3.UnitY
        };
        Span<DragonSunSample> batchOut = stackalloc DragonSunSample[3];
        sun.EvaluateBatch(batchPos, batchNorm, 42UL, batchOut);

        long sunGcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong i = 0; i < 200; i++)
        {
            sun.EvaluateBatch(batchPos, batchNorm, 42UL + i, batchOut);
        }
        long sunGcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, sunGcAfter - sunGcBefore);
    }

    [Fact]
    public void HollowSphereGenerator_CarvesIsotropicInteriorCavityAndOuterCrust_ZeroGcSampler()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 12.0f,
            outerRadius: 18.0f,
            reliefAmplitude: 1.0f);

        HollowSphereWorld sphere = HollowSphereGenerator.CreateCarvedWorld(in config);
        Assert.True(sphere.CarveReceipt.AirCavityVoxelCount > 0);
        Assert.True(sphere.CarveReceipt.SolidVoxelCount > 0);
        Assert.True(sphere.CarveReceipt.SoilSurfaceVoxelCount > 0);
        Assert.False(sphere.World.GetVoxel(0, 0, 0).IsSolid); // Center is hollow air cavity

        // All 6 cardinal directions at outer crust should be solid
        Assert.True(sphere.World.GetVoxel(16, 0, 0).IsSolid);
        Assert.True(sphere.World.GetVoxel(-16, 0, 0).IsSolid);
        Assert.True(sphere.World.GetVoxel(0, 16, 0).IsSolid);
        Assert.True(sphere.World.GetVoxel(0, -16, 0).IsSolid);
        Assert.True(sphere.World.GetVoxel(0, 0, 16).IsSolid);
        Assert.True(sphere.World.GetVoxel(0, 0, -16).IsSolid);

        // Zero-GC deterministic sampling
        _ = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, Vector3.UnitY);
        _ = HollowSphereGenerator.SampleHollowSphereVoxel(in config, 0, 0, 0, out _, out _);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            _ = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, Vector3.UnitX);
            Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(in config, i % 10, 0, 0, out _, out _);
            Assert.False(v.IsSolid);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    // =========================================================================
    // 6. HOLLOW EARTH RADIAL — COLLIDER, FLUIDS, STRUCTURAL SCANNER, SIM LOOP
    // =========================================================================

    [Fact]
    public void RadialGravityCollider_SettlesAndWalksAcrossFloorWallAndCeiling_ZeroGc()
    {
        var world = new VoxelWorld();
        // Build solid shell pads at floor (-Y), wall (+X), and ceiling (+Y) around center (0,0,0)
        for (int a = -4; a <= 4; a++)
        {
            for (int b = -4; b <= 4; b++)
            {
                world.SetVoxel(a, -12, b, Voxel.CreateSolid(MaterialId.RockGranite));
                world.SetVoxel(12, a, b, Voxel.CreateSolid(MaterialId.RockGranite));
                world.SetVoxel(a, 12, b, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        Vector3 center = Vector3.Zero;
        ReadOnlySpan<Vector3> spawnPositions =
        [
            new Vector3(0.5f, -10.2f, 0.5f), // floor (-Y)
            new Vector3(10.2f, 0.5f, 0.5f),  // wall (+X)
            new Vector3(0.5f, 10.2f, 0.5f)   // ceiling (+Y)
        ];

        foreach (Vector3 spawn in spawnPositions)
        {
            var body = new RadialBodyState(spawn, center);
            for (int tick = 0; tick < 60; tick++)
            {
                RadialGravityCollider.Step(world, center, ref body, RadialInput.Idle);
            }
            Assert.True(body.IsGrounded, $"Expected body starting at {spawn} to settle onto radial shell.");

            // Orthonormal singularity-free frame
            Assert.InRange(MathF.Abs(Vector3.Dot(body.Up, body.Forward)), 0f, 1e-4f);
            Assert.InRange(MathF.Abs(Vector3.Dot(body.Up, body.Right)), 0f, 1e-4f);
            Assert.InRange(MathF.Abs(Vector3.Dot(body.Forward, body.Right)), 0f, 1e-4f);

            // Walk tangentially + jump radially inward
            Vector3 startPos = body.Position;
            RadialGravityCollider.Step(world, center, ref body, new RadialInput(new Vector2(0f, 1f), jump: true));
            for (int tick = 0; tick < 5; tick++)
            {
                RadialGravityCollider.Step(world, center, ref body, new RadialInput(new Vector2(0f, 1f), jump: false));
            }
            Assert.True(Vector3.Distance(startPos, body.Position) > 0.05f);
        }

        // Steady-state 0-byte GC check
        var gcBody = new RadialBodyState(new Vector3(0.5f, 10.2f, 0.5f), center);
        var moveInput = new RadialInput(new Vector2(1f, 0f));
        RadialGravityCollider.Step(world, center, ref gcBody, in moveInput);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            RadialGravityCollider.Step(world, center, ref gcBody, in moveInput);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void RadialFluidSimulator_WaterFallsRadiallyOutwardInAllHemispheres_ZeroGc()
    {
        var sim = new RadialFluidSimulator(Vector3.Zero, -8, -8, -8, 17, 17, 17);

        // Catch basins at +X=+6 (east wall) and +Y=+6 (ceiling)
        for (int a = -1; a <= 1; a++)
        {
            for (int b = -1; b <= 1; b++)
            {
                sim.SetSolid(6, a, b, MaterialId.RockGranite);
                sim.SetSolid(a, 6, b, MaterialId.RockGranite);
            }
        }

        // Inject water inward of both walls: (3, 0, 0) and (0, 3, 0)
        sim.SetWaterDepth(3, 0, 0, 7);
        sim.SetWaterDepth(0, 3, 0, 7);
        int initialVolume = sim.TotalWaterVolume;
        Assert.Equal(14, initialVolume);

        // RankCardinalNeighbors verifies +X is top-ranked at (+X) hemisphere and +Y at (+Y) hemisphere
        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];
        RadialFluidSimulator.RankCardinalNeighbors(Vector3.UnitX, rankedDirs, rankedDots);
        Assert.Equal(0, rankedDirs[0]); // +X
        RadialFluidSimulator.RankCardinalNeighbors(Vector3.UnitY, rankedDirs, rankedDots);
        Assert.Equal(2, rankedDirs[0]); // +Y

        for (ulong t = 0; t < 20; t++)
        {
            sim.Step(t);
        }

        // Water migrated radially outward to X=5 and Y=5 against the solid shell at 6
        Assert.Equal(initialVolume, sim.TotalWaterVolume);
        Assert.True(sim.GetCell(5, 0, 0).WaterDepth > 0 || sim.GetCell(4, 0, 0).WaterDepth > 0);
        Assert.True(sim.GetCell(0, 5, 0).WaterDepth > 0 || sim.GetCell(0, 4, 0).WaterDepth > 0);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 20; t < 120; t++)
        {
            sim.Step(t);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void RadialStructuralScanner_CollapsesFloatingBlocksRadiallyOutward_ZeroGc()
    {
        float span = RadialStructuralScanner.CalculateMaxUnsupportedSpan(MaterialId.RockGranite, 1.0f);
        Assert.True(span > 0.0f);

        var world = new VoxelWorld();
        // Outer anchored shell at +Y = +12 (ceiling hemisphere)
        for (int x = -3; x <= 3; x++)
        {
            for (int z = -3; z <= 3; z++)
            {
                world.SetVoxel(x, 12, z, Voxel.CreateSolid(MaterialId.RockSlade));
            }
        }

        // Floating unsupported granite block at (0, 8, 0) inside cavity
        world.SetVoxel(0, 8, 0, Voxel.CreateSolid(MaterialId.RockGranite));

        var scanner = new RadialStructuralScanner(
            sphereCenter: Vector3.Zero,
            outerAnchorRadius: 11.5f,
            originX: -14,
            originY: -14,
            originZ: -14,
            sizeX: 29,
            sizeY: 29,
            sizeZ: 29);

        Assert.True(scanner.IsRadiallyGrounded(world, 0, 12, 0));
        Assert.False(scanner.IsRadiallyGrounded(world, 0, 8, 0));

        Span<RadialCaveInEvent> events = stackalloc RadialCaveInEvent[16];
        int collapsedEvents = scanner.ScanAndCollapse(world, events);

        Assert.Equal(1, collapsedEvents);
        Assert.True(events[0].TriggeredCollapse);
        Assert.Equal(8, events[0].Y);
        Assert.Equal(11, events[0].ImpactY); // Fell radially outward (+Y) onto inner face of Y=12 shell
        Assert.False(world.GetVoxel(0, 8, 0).IsSolid);
        Assert.True(world.GetVoxel(0, 11, 0).IsSolid);

        // Steady-state 0-byte GC check
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            _ = scanner.ScanAndCollapse(world, events);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void HollowEarthSimulationLoop_Unified60HzTickEcologyMiningAndCombat_DeterministicAndZeroGc()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 12.0f,
            outerRadius: 18.0f,
            reliefAmplitude: 1.0f);

        var loopA = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: -Vector3.UnitY);
        var loopB = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: -Vector3.UnitY);

        loopA.SpawnDefaultEcology(grazersPerHemisphere: 1, predatorsPerHemisphere: 1);
        loopB.SpawnDefaultEcology(grazersPerHemisphere: 1, predatorsPerHemisphere: 1);

        Assert.Equal(12, loopA.EntityCount);

        // Kinetic strike against entity 0 deals damage and imparts impulse
        Assert.True(loopA.TryStrikeEntity(
            entityIndex: 0,
            attackOrigin: loopA.PlayerBody.Position,
            strikeDirection: Vector3.UnitX,
            striker: loopA.PlayerStriker,
            microTickIndex: 0UL,
            out float dmg,
            out Vector3 impulse));
        Assert.True(dmg > 0.0f);
        Assert.True(impulse.LengthSquared() > 0.0f);

        // Place and mine a limestone block at an open air cell near sphere center
        Assert.True(loopA.TryPlaceVoxel(0, 0, 0, MaterialId.RockLimestone));
        Assert.True(loopA.World.GetVoxel(0, 0, 0).IsSolid);
        Assert.True(loopA.TryMineVoxel(0, 0, 0, loopA.PlayerStriker, out _, out MaterialId minedMat));
        Assert.Equal(MaterialId.RockLimestone, minedMat);
        Assert.False(loopA.World.GetVoxel(0, 0, 0).IsSolid);

        // Inject water inside cavity
        Assert.True(loopA.TryInjectWater(1, 0, 0, depth: 5));

        // Deterministic replay check on loopB vs fresh loopC
        var loopC = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: -Vector3.UnitY);
        loopC.SpawnDefaultEcology(grazersPerHemisphere: 1, predatorsPerHemisphere: 1);

        var input = new HollowEarthPlayerInput(new Vector2(0.0f, 1.0f));
        for (ulong t = 0; t < 15; t++)
        {
            HollowEarthTickSummary sB = loopB.Tick(t, in input);
            HollowEarthTickSummary sC = loopC.Tick(t, in input);
            Assert.Equal(sB, sC);
        }

        // Steady-state 0-byte GC check on Tick
        for (ulong t = 15; t < 25; t++)
        {
            loopA.Tick(t, in input);
        }
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 25; t < 75; t++)
        {
            HollowEarthTickSummary s = loopA.Tick(t, in input);
            Assert.True(float.IsFinite(s.PlayerSunDot));
            Assert.True(s.AliveGrazers >= 0);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void RadialStructuralScanner_ScanLocalBox_CollapsesUnsupportedBorderAndDistOneSoil()
    {
        var world = new VoxelWorld();
        // Grounded RockSlade anchor shell at +Y = 12 across X in [-4..4], Z in [-2..2]
        for (int x = -4; x <= 4; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                world.SetVoxel(x, 12, z, Voxel.CreateSolid(MaterialId.RockSlade));
            }
        }

        // Grounded granite wall at X = -3 and X = +3 from Y = 8..12 (border-adjacent pillars for scan box centered at 0 with radius 2)
        for (int y = 8; y <= 12; y++)
        {
            world.SetVoxel(-3, y, 0, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(3, y, 0, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        // Unsupported soil at X = -2 (on ScanLocalBox border next to grounded X = -3!) and X = 2 (on border next to grounded X = +3)
        // Both have Air between Y = 9..11 along outward +Y gravity, so they must NOT anchor via useBorderAnchors!
        world.SetVoxel(-2, 8, 0, Voxel.CreateSolid(MaterialId.SoilLoam));
        world.SetVoxel(2, 8, 0, Voxel.CreateSolid(MaterialId.SoilHumus));

        // Grounded granite pillar at X = 0 (Y = 8..12), plus soil block attached horizontally at (1, 8, 0) at dist=1 over Air
        for (int y = 8; y <= 12; y++)
        {
            world.SetVoxel(0, y, 0, Voxel.CreateSolid(MaterialId.RockGranite));
        }
        world.SetVoxel(1, 8, 0, Voxel.CreateSolid(MaterialId.SoilSilt));

        var scanner = new RadialStructuralScanner(
            sphereCenter: Vector3.Zero,
            outerAnchorRadius: 11.5f,
            originX: -8,
            originY: -14,
            originZ: -8,
            sizeX: 17,
            sizeY: 29,
            sizeZ: 17);

        Span<RadialCaveInEvent> events = stackalloc RadialCaveInEvent[16];
        int collapsed = scanner.ScanLocalBox(world, 0, 9, 0, scanRadius: 2, events);

        Assert.Equal(3, collapsed);
        Assert.False(world.GetVoxel(-2, 8, 0).IsSolid);
        Assert.False(world.GetVoxel(2, 8, 0).IsSolid);
        Assert.False(world.GetVoxel(1, 8, 0).IsSolid);
        // Settled radially outward along gDir = Normalize(pos)
        Assert.Equal(MaterialId.SoilLoam, world.GetVoxel(-2, 11, 0).Material);
        Assert.Equal(MaterialId.SoilHumus, world.GetVoxel(2, 10, 0).Material);
        Assert.Equal(MaterialId.SoilSilt, world.GetVoxel(2, 11, 0).Material);
    }

    [Fact]
    public void HollowEarthSimulationLoop_RingBufferMultiMine_RadialSoilSlump_AndMutationEpoch_ZeroGc()
    {
        // Planetoid with inward radial gravity gDir = -Normalize(pos)
        var planetConfig = PlanetoidConfig.CreateFloating(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            radius: 18.0f,
            reliefAmplitude: 1.5f,
            hasSolidCore: true,
            coreRadius: 4.0f);
        var loop = new HollowEarthSimulationLoop(in planetConfig, initialPlayerHemisphere: Vector3.UnitX);

        ulong initialWorldEpoch = loop.World.VoxelMutationEpoch;
        ulong initialLoopEpoch = loop.VoxelMutationEpoch;

        // Build an equatorial (+X) soil column at Y=0, Z=0 above a dug-out pit:
        // Solid anchor at X = 12, Air pit at X = 13..15, Soil column at X = 16, 17, 18 (gravity is -X!)
        loop.World.SetVoxel(12, 0, 0, Voxel.CreateSolid(MaterialId.RockGranite));
        loop.World.SetVoxel(13, 0, 0, Voxel.Air);
        loop.World.SetVoxel(14, 0, 0, Voxel.Air);
        loop.World.SetVoxel(15, 0, 0, Voxel.CreateSolid(MaterialId.RockLimestone)); // block to be mined
        loop.World.SetVoxel(16, 0, 0, Voxel.CreateSolid(MaterialId.SoilLoam));
        loop.World.SetVoxel(17, 0, 0, Voxel.CreateSolid(MaterialId.SoilSand));
        loop.World.SetVoxel(18, 0, 0, Voxel.CreateSolid(MaterialId.SoilClay));
        loop.World.SetVoxel(19, 0, 0, Voxel.Air);

        Assert.True(loop.World.VoxelMutationEpoch > initialWorldEpoch);

        // Build a second pit at +Z (X=0, Y=0, Z=12..18) and mine BOTH in the same tick to test the 16-entry ring buffer
        loop.World.SetVoxel(0, 0, 12, Voxel.CreateSolid(MaterialId.RockGranite));
        loop.World.SetVoxel(0, 0, 13, Voxel.Air);
        loop.World.SetVoxel(0, 0, 14, Voxel.Air);
        loop.World.SetVoxel(0, 0, 15, Voxel.CreateSolid(MaterialId.RockLimestone));
        loop.World.SetVoxel(0, 0, 16, Voxel.CreateSolid(MaterialId.SoilLoam));
        loop.World.SetVoxel(0, 0, 17, Voxel.CreateSolid(MaterialId.SoilSilt));
        loop.World.SetVoxel(0, 0, 18, Voxel.Air);
        loop.World.SetVoxel(0, 0, 19, Voxel.Air);

        // Mine first target directly (immediate slump + queued in ring buffer) and second target via Tick
        Assert.True(loop.TryMineVoxel(15, 0, 0, loop.PlayerStriker, out _, out _));
        Assert.True(loop.VoxelMutationEpoch > initialLoopEpoch);

        // Verify the equatorial +X soil column slumped radially inward (-X) into the pit (X=13, 14, 15)
        Assert.Equal(MaterialId.SoilLoam, loop.World.GetVoxel(13, 0, 0).Material);
        Assert.Equal(MaterialId.SoilSand, loop.World.GetVoxel(14, 0, 0).Material);
        Assert.Equal(MaterialId.SoilClay, loop.World.GetVoxel(15, 0, 0).Material);
        Assert.True(loop.World.GetVoxel(16, 0, 0).IsAir);
        Assert.True(loop.World.GetVoxel(17, 0, 0).IsAir);
        Assert.True(loop.World.GetVoxel(18, 0, 0).IsAir);

        // Queue a grounded placement at (0, 0, 11) via TryPlaceVoxel + mine at (0, 0, 15) in the same Tick
        loop.World.SetVoxel(0, 0, 10, Voxel.CreateSolid(MaterialId.RockGranite));
        loop.World.SetVoxel(0, 0, 11, Voxel.Air);
        Assert.True(loop.TryPlaceVoxel(0, 0, 11, MaterialId.RockLimestone));
        ulong epochBeforeMine2 = loop.VoxelMutationEpoch;
        var mineInput = new HollowEarthPlayerInput(
            moveDirection: Vector2.Zero,
            mineRequested: true,
            useExplicitTarget: true,
            targetX: 0,
            targetY: 0,
            targetZ: 15);
        loop.Tick(1UL, in mineInput);

        Assert.True(loop.VoxelMutationEpoch > epochBeforeMine2);
        Assert.Equal(0, loop.PendingStructuralScanCount);
        Assert.Equal(MaterialId.SoilLoam, loop.World.GetVoxel(0, 0, 13).Material);
        Assert.Equal(MaterialId.SoilSilt, loop.World.GetVoxel(0, 0, 14).Material);
        Assert.True(loop.World.GetVoxel(0, 0, 16).IsAir);
        Assert.True(loop.World.GetVoxel(0, 0, 17).IsAir);

        // Steady-state 0-byte GC check for RunRadialGranularSoilSlump
        var idle = HollowEarthPlayerInput.Idle;
        for (ulong t = 2; t < 12; t++)
        {
            loop.Tick(t, in idle);
        }
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            _ = loop.RunRadialGranularSoilSlump(14, 0, 0, 4);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }
}
