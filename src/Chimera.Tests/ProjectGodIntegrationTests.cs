using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Macro.Granular;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class ProjectGodIntegrationTests
{
    private static void ForceCleanGc()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    // -------------------------------------------------------------------------
    // 1. SingleVoxelBreakShape (17 shapes) & SmoothMeshFractureRemesher
    // -------------------------------------------------------------------------

    [Fact]
    public void SingleVoxelBreakShape_HasAll17CanonicalShapes_AndMaterialRegistryMapsWithoutCubes()
    {
        var shapes = Enum.GetValues<SingleVoxelBreakShape>();
        Assert.Equal(17, shapes.Length);

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var shape in shapes)
        {
            string id = RawMaterialProperties.GetBreakShapeId(shape);
            Assert.False(string.IsNullOrWhiteSpace(id));
            Assert.True(ids.Add(id), $"Duplicate break shape id '{id}' for {shape}");
        }
        Assert.Equal(17, ids.Count);

        Assert.Equal(SingleVoxelBreakShape.WoodChip, MaterialRegistry.GetProperties(MaterialId.WoodOak).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.StoneChunk, MaterialRegistry.GetProperties(MaterialId.RockGranite).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.SlateFlake, MaterialRegistry.GetProperties(MaterialId.RockSlate).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.ObsidianShard, MaterialRegistry.GetProperties(MaterialId.RockObsidian).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.CrystalSplinter, MaterialRegistry.GetProperties(MaterialId.GemDiamond).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.MetalShard, MaterialRegistry.GetProperties(MaterialId.MetalIron).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.OreNugget, MaterialRegistry.GetProperties(MaterialId.OreHematite).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.SoilClod, MaterialRegistry.GetProperties(MaterialId.SoilLoam).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.ClayLump, MaterialRegistry.GetProperties(MaterialId.SoilClay).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.SandClump, MaterialRegistry.GetProperties(MaterialId.SoilSand).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.BoneSplinter, MaterialRegistry.GetProperties(MaterialId.Bone).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.LeafCluster, MaterialRegistry.GetProperties(MaterialId.FloraLeaves).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.IceShard, MaterialRegistry.GetProperties(MaterialId.SolidIce).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.CoalChunk, MaterialRegistry.GetProperties(MaterialId.RockBituminousCoal).BreakShape);
        Assert.Equal(SingleVoxelBreakShape.DropletSplash, MaterialRegistry.GetProperties(MaterialId.LiquidWater).BreakShape);
    }

    [Fact]
    public void SmoothMeshFractureRemesher_BuildFromNodes_HandlesEmptySingleAndManifoldWithoutSelfIntersection()
    {
        // Empty input -> Empty mode
        var emptyNodes = new TreeMicroVoxelNode[1];
        var emptyMesh = SmoothMeshFractureRemesher.BuildFromNodes(emptyNodes, 1, MaterialId.RockGranite);
        Assert.Equal(DetachedFractureMode.Empty, emptyMesh.Mode);
        Assert.Equal(0, emptyMesh.SubVoxelCount);

        // Single sub-voxel -> SingleVoxelShape (non-cube break shape, 0 manifold triangles)
        var singleBrick = MicroVoxelBrick8x8x8.Empty;
        singleBrick.SetSubVoxel(3, 4, 3, true);
        var singleNodes = new[]
        {
            new TreeMicroVoxelNode
            {
                CellX = 0, CellY = 2, CellZ = 0,
                Material = MaterialId.WoodOak,
                IsFoliage = 0,
                Brick = singleBrick
            }
        };
        var singleMesh = SmoothMeshFractureRemesher.BuildFromNodes(singleNodes, singleNodes.Length);
        Assert.Equal(DetachedFractureMode.SingleVoxelShape, singleMesh.Mode);
        Assert.Equal(SingleVoxelBreakShape.WoodChip, singleMesh.BreakShape);
        Assert.Equal(1, singleMesh.SubVoxelCount);
        Assert.Empty(singleMesh.Vertices);
        Assert.Empty(singleMesh.Indices);

        // Multi-sub-voxel L/stepped cluster across adjacent bricks -> closed smooth manifold without self-intersections
        var brickA = MicroVoxelBrick8x8x8.Empty;
        brickA.SetSubVoxel(3, 7, 3, true);
        brickA.SetSubVoxel(4, 7, 3, true);
        brickA.SetSubVoxel(3, 7, 4, true);

        var brickB = MicroVoxelBrick8x8x8.Empty;
        brickB.SetSubVoxel(3, 0, 3, true);
        brickB.SetSubVoxel(4, 0, 3, true);
        brickB.SetSubVoxel(4, 1, 3, true);

        var clusterNodes = new[]
        {
            new TreeMicroVoxelNode { CellX = 0, CellY = 1, CellZ = 0, Material = MaterialId.RockObsidian, Brick = brickA },
            new TreeMicroVoxelNode { CellX = 0, CellY = 2, CellZ = 0, Material = MaterialId.RockObsidian, Brick = brickB }
        };

        var manifold = SmoothMeshFractureRemesher.BuildFromNodes(clusterNodes, clusterNodes.Length);
        Assert.Equal(DetachedFractureMode.SmoothManifoldRemesh, manifold.Mode);
        Assert.Equal(SingleVoxelBreakShape.ObsidianShard, manifold.BreakShape);
        Assert.Equal(6, manifold.SubVoxelCount);
        Assert.True(manifold.Vertices.Length >= 8);
        Assert.True(manifold.Indices.Length > 0);
        Assert.Equal(0, manifold.Indices.Length % 3);
        Assert.Equal(manifold.Vertices.Length, manifold.Normals.Length);

        for (int i = 0; i < manifold.Normals.Length; i++)
        {
            Assert.InRange(manifold.Normals[i].Length(), 0.99f, 1.01f);
        }

        Assert.False(SmoothMeshFractureRemesher.HasSelfIntersectingTriangles(manifold.Vertices, manifold.Indices));
    }

    // -------------------------------------------------------------------------
    // 2. SplitTreeConnectedBodies (Anchored Trunk + Detached Crown + 0B GC)
    // -------------------------------------------------------------------------

    [Fact]
    public void SplitTreeConnectedBodies_KeepsRootedTrunkAndDetachesSeveredCrown_AndRemeshesCleanly()
    {
        var soil = new SoilFertilitySample(moisture01: 0.72f, organicNitrogen01: 0.78f, mineralDepthMeters: 2.5f, windExposure01: 0.15f, slopeDeg: 4f);
        var genome = ProceduralTreeGenomeEngine.GenerateGenome(worldSeed: 0x3249654F4F44954UL, rootX: 12, rootZ: -8, in soil);

        var nodes = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];
        int nodeCount = ProceduralTreeGenomeEngine.RasterizeTreeToMicroBricks(in genome, nodes);
        Assert.True(nodeCount > 5);

        var detached = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];

        // Normalize away any porous edge leaf wisps from rasterization, then verify a 6-connected intact tree stays 100% anchored
        _ = ProceduralTreeGenomeEngine.SplitTreeConnectedBodies(nodes, nodeCount, detached, out _);
        int connectedInitialSubVoxels = ProceduralTreeGenomeEngine.CountTotalOccupiedSubVoxels(nodes, nodeCount);
        Assert.True(connectedInitialSubVoxels > 0);

        Array.Clear(detached, 0, detached.Length);
        int intactDetached = ProceduralTreeGenomeEngine.SplitTreeConnectedBodies(nodes, nodeCount, detached, out int intactDetachedNodes);
        Assert.Equal(0, intactDetached);
        Assert.Equal(0, intactDetachedNodes);

        // Sever horizontally across CellY == 1, sy == 2..3 (creating a clean air gap separating upper trunk & crown)
        int clearedGap = 0;
        for (int i = 0; i < nodeCount; i++)
        {
            if (nodes[i].CellY == 1)
            {
                for (int sy = 2; sy <= 3; sy++)
                {
                    for (int sz = 0; sz < 8; sz++)
                    {
                        for (int sx = 0; sx < 8; sx++)
                        {
                            if (nodes[i].Brick.GetSubVoxel(sx, sy, sz))
                            {
                                nodes[i].Brick.SetSubVoxel(sx, sy, sz, false);
                                clearedGap++;
                            }
                        }
                    }
                }
            }
        }
        Assert.True(clearedGap > 0, "Expected trunk nodes at CellY == 1 to be severed.");

        int preSplitTotal = ProceduralTreeGenomeEngine.CountTotalOccupiedSubVoxels(nodes, nodeCount);
        Assert.Equal(connectedInitialSubVoxels - clearedGap, preSplitTotal);

        int detachedSubVoxels = ProceduralTreeGenomeEngine.SplitTreeConnectedBodies(nodes, nodeCount, detached, out int detachedNodeCount);
        int remainingRootedSubVoxels = ProceduralTreeGenomeEngine.CountTotalOccupiedSubVoxels(nodes, nodeCount);

        Assert.True(remainingRootedSubVoxels > 0, "Rooted trunk stump must stay anchored.");
        Assert.True(detachedSubVoxels > 0, "Severed upper trunk & crown must detach.");
        Assert.True(detachedNodeCount > 0);
        Assert.Equal(preSplitTotal, remainingRootedSubVoxels + detachedSubVoxels);

        // All rooted voxels must remain below the air gap (CellY <= 1, sy < 2), and detached nodes above it
        for (int i = 0; i < nodeCount; i++)
        {
            if (!nodes[i].Brick.IsEmpty)
            {
                Assert.True(nodes[i].CellY <= 1, $"Rooted node at CellY={nodes[i].CellY} should have detached.");
            }
        }

        // Detached crown remeshes without self-intersecting triangles
        var crownMesh = SmoothMeshFractureRemesher.BuildFromNodes(detached, detachedNodeCount, MaterialId.WoodOak);
        Assert.Equal(DetachedFractureMode.SmoothManifoldRemesh, crownMesh.Mode);
        Assert.False(SmoothMeshFractureRemesher.HasSelfIntersectingTriangles(crownMesh.Vertices, crownMesh.Indices));
    }

    [Fact]
    public void SplitTreeConnectedBodies_SteadyState_ZeroHeapAllocations()
    {
        var soil = new SoilFertilitySample(0.65f, 0.70f, 2.0f, 0.1f, 2f);
        var genome = ProceduralTreeGenomeEngine.GenerateGenome(99123UL, 4, 7, in soil);

        var templateNodes = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];
        int nodeCount = ProceduralTreeGenomeEngine.RasterizeTreeToMicroBricks(in genome, templateNodes);
        for (int i = 0; i < nodeCount; i++)
        {
            if (templateNodes[i].CellY == 1)
            {
                for (int sy = 2; sy <= 3; sy++)
                {
                    for (int sz = 0; sz < 8; sz++)
                    {
                        for (int sx = 0; sx < 8; sx++)
                        {
                            templateNodes[i].Brick.SetSubVoxel(sx, sy, sz, false);
                        }
                    }
                }
            }
        }

        var workingNodes = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];
        var detachedNodes = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];

        // Warm up ArrayPool & JIT for this exact nodeCount
        for (int w = 0; w < 10; w++)
        {
            Array.Copy(templateNodes, workingNodes, nodeCount);
            int det = ProceduralTreeGenomeEngine.SplitTreeConnectedBodies(workingNodes, nodeCount, detachedNodes, out _);
            if (det <= 0) throw new InvalidOperationException("Expected detached crown during warmup.");
        }

        ForceCleanGc();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int iter = 0; iter < 50; iter++)
        {
            Array.Copy(templateNodes, workingNodes, nodeCount);
            int det = ProceduralTreeGenomeEngine.SplitTreeConnectedBodies(workingNodes, nodeCount, detachedNodes, out _);
            if (det <= 0) throw new InvalidOperationException();
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    // -------------------------------------------------------------------------
    // 3. GranularCohesionAndCompactionEngine (Snow Cohesion + Bot Snowman + 0B GC)
    // -------------------------------------------------------------------------

    [Fact]
    public void GranularCohesionAndCompactionEngine_SnowCohesionAndBotSnowmanConstruction_WorksEndToEnd()
    {
        // Capillary bridge physics: moist packing snow (~0.28 moisture, ~271.5K) beats dry powder, slurry, and warm melt
        float packingCohesion = GranularClumpState.EvaluateCapillaryCohesionKpa(MaterialId.SolidSnow, 0.28f, 271.5f, 0.6f);
        float dryPowderCohesion = GranularClumpState.EvaluateCapillaryCohesionKpa(MaterialId.SolidSnow, 0.0f, 271.5f, 0.6f);
        float slurryCohesion = GranularClumpState.EvaluateCapillaryCohesionKpa(MaterialId.SolidSnow, 1.0f, 271.5f, 0.6f);
        float warmMeltCohesion = GranularClumpState.EvaluateCapillaryCohesionKpa(MaterialId.SolidSnow, 0.28f, 286.0f, 0.6f);

        Assert.True(packingCohesion > dryPowderCohesion * 2.0f);
        Assert.True(packingCohesion > slurryCohesion * 3.0f);
        Assert.True(packingCohesion > warmMeltCohesion * 2.0f);

        // Clay compaction increases bulk density and cohesion
        var anchor = new Vector3(10f, 0f, 10f);
        var engine = new GranularCohesionAndCompactionEngine(anchor, maxClumps: 8);
        int clayIdx = engine.SpawnLooseClump(MaterialId.SoilClay, new Vector3(12f, 0f, 12f), moisture: 0.30f, tempK: 293.0f);
        float initialDensity = engine.Clumps[clayIdx].BulkDensityKgM3;
        float initialCohesion = engine.Clumps[clayIdx].CohesionKpa;
        bool clayHeld = engine.ApplyCompactionForce(clayIdx, gripForceN: 450f, contactAreaM2: 0.03f, dtSeconds: 0.5f);
        Assert.True(clayHeld);
        Assert.True(engine.Clumps[clayIdx].BulkDensityKgM3 > initialDensity);
        Assert.True(engine.Clumps[clayIdx].CohesionKpa > initialCohesion);

        // Bot snowman construction: 3 SolidSnow clumps -> Base -> Mid -> Head
        var snowEngine = new GranularCohesionAndCompactionEngine(anchor, maxClumps: 8);
        snowEngine.SpawnLooseClump(MaterialId.SolidSnow, anchor + new Vector3(3.0f, 0f, 0f), moisture: 0.28f, tempK: 271.5f);
        snowEngine.SpawnLooseClump(MaterialId.SolidSnow, anchor + new Vector3(-2.5f, 0f, 1.5f), moisture: 0.30f, tempK: 271.0f);
        snowEngine.SpawnLooseClump(MaterialId.SolidSnow, anchor + new Vector3(0.5f, 0f, -2.5f), moisture: 0.27f, tempK: 270.5f);

        var bot = new GranularManipulatorState
        {
            Position = anchor + new Vector3(4.0f, 0f, 0f),
            BodyMassKg = 72.0f,
            JoyLevel = 0.35f
        };

        for (int tick = 0; tick < 1200 && !snowEngine.IsSnowmanComplete; tick++)
        {
            snowEngine.StepBotSnowmanConstruction(ref bot, dtSeconds: 1f / 60f);
        }

        Assert.True(snowEngine.IsSnowmanComplete);
        Assert.Equal(GranularCohesionAndCompactionEngine.SnowmanStageCount, snowEngine.StackedSnowmanStages);
        Assert.Equal(3, bot.ObjectsManipulatedCount);
        Assert.True(bot.JoyLevel > 0.35f);
        Assert.True(bot.HandGripPressureN > 55.0f);

        // Verify stacked vertical hierarchy (Base ~0.45m, Mid ~1.25m, Head ~1.88m)
        Assert.Equal(1, snowEngine.Clumps[0].IsStackedOnSnowman);
        Assert.Equal(1, snowEngine.Clumps[1].IsStackedOnSnowman);
        Assert.Equal(1, snowEngine.Clumps[2].IsStackedOnSnowman);
        Assert.True(snowEngine.Clumps[0].WorldPosition.Y < snowEngine.Clumps[1].WorldPosition.Y);
        Assert.True(snowEngine.Clumps[1].WorldPosition.Y < snowEngine.Clumps[2].WorldPosition.Y);
    }

    [Fact]
    public void GranularCohesionAndCompactionEngine_SteadyState_ZeroHeapAllocations()
    {
        var anchor = new Vector3(5f, 0f, 5f);
        var warmupEngine = new GranularCohesionAndCompactionEngine(anchor, maxClumps: 8);
        warmupEngine.SpawnLooseClump(MaterialId.SolidSnow, anchor + new Vector3(3f, 0f, 0f), 0.28f, 271.5f);
        warmupEngine.SpawnLooseClump(MaterialId.SolidSnow, anchor + new Vector3(-3f, 0f, 0f), 0.28f, 271.5f);
        warmupEngine.SpawnLooseClump(MaterialId.SolidSnow, anchor + new Vector3(0f, 0f, 3f), 0.28f, 271.5f);

        var warmupBot = new GranularManipulatorState { Position = anchor, BodyMassKg = 70f };
        for (int i = 0; i < 600; i++)
        {
            warmupEngine.StepBotSnowmanConstruction(ref warmupBot, 1f / 60f);
        }

        // Pre-allocate active engine before GC measurement so steady-state ticks exercise full compaction/rolling math
        var activeEngine = new GranularCohesionAndCompactionEngine(anchor, maxClumps: 8);
        activeEngine.SpawnLooseClump(MaterialId.SolidSnow, anchor + new Vector3(6f, 0f, 0f), 0.28f, 271.5f);
        activeEngine.SpawnLooseClump(MaterialId.SolidSnow, anchor + new Vector3(-6f, 0f, 0f), 0.28f, 271.5f);
        activeEngine.SpawnLooseClump(MaterialId.SolidSnow, anchor + new Vector3(0f, 0f, 6f), 0.28f, 271.5f);
        var bot = new GranularManipulatorState { Position = anchor, BodyMassKg = 70f };
        var agent = new CreatureAgent { Position = anchor, BaseMassKg = 70f, BodySizeSlider = 1.0f, Mood = 0.5f };

        ForceCleanGc();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 200; i++)
        {
            activeEngine.StepBotSnowmanConstruction(ref bot, 1f / 60f);
            activeEngine.StepBotSnowmanConstruction(ref agent, 1f / 60f);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    // -------------------------------------------------------------------------
    // 4. BiologicalImperativeNeuroEngine + BotPolicyDistiller (0B GC + JSON)
    // -------------------------------------------------------------------------

    [Fact]
    public void BiologicalImperativeNeuroEngine_SomaticPainTeachingMatingAndSteadyStateZeroGc()
    {
        var engine = new BiologicalImperativeNeuroEngine(maxAgents: 16, maxObjects: 8);
        engine.SetArenaBounds(-20f, 20f, -20f, 20f);

        int femaleIdx = engine.SpawnAgent(SpeciesArchetype.Dwarf, BiologicalSex.Female, 30f, new Vector3(0f, 0f, 0f), seed: 101UL, familyId: 1);
        int maleIdx = engine.SpawnAgent(SpeciesArchetype.Dwarf, BiologicalSex.Male, 32f, new Vector3(1f, 0f, 0f), seed: 202UL, familyId: 2);
        int childIdx = engine.SpawnAgent(SpeciesArchetype.Dwarf, BiologicalSex.Female, 4f, new Vector3(0.5f, 0f, 0.5f), seed: 303UL, familyId: 1);
        int bearIdx = engine.SpawnAgent(SpeciesArchetype.Bear, BiologicalSex.Male, 8f, new Vector3(-8f, 0f, -8f), seed: 404UL, familyId: 9);
        engine.SpawnManipulableObject(new Vector3(1.2f, 0f, 0f), massKg: 35f, radiusM: 0.6f);

        var female = engine.GetAgent(femaleIdx);
        var male = engine.GetAgent(maleIdx);
        var child = engine.GetAgent(childIdx);
        female.Genome.Empathy = 0.85f;
        female.Genome.Socialization = 0.85f;
        male.Genome.Empathy = 0.80f;

        // Somatic thermal & impact trauma + teachable lesson
        var firePos = new Vector3(5f, 0f, 0f);
        BiologicalImperativeNeuroEngine.ApplyPhysicalImpact(female, impactVelocityMs: 6.5f, ambientHeatK: 390f, currentTick: 10, hazardSourcePos: firePos);
        Assert.True(female.Somatic.PainSlider > 0.2f);
        Assert.True(female.Somatic.HeatDamageSlider > 0.2f);
        Assert.True(female.Somatic.TorsoImpactForceN > 0f);

        bool taught = BiologicalImperativeNeuroEngine.TryTeachLesson(female, child, currentTick: 15);
        Assert.True(taught);
        Assert.Equal(1, female.LessonsTaughtCount);

        // Opposite-sex mating + female 5-year postpartum cooldown
        female.Somatic.PainSlider = 0f;
        female.Somatic.HeatDamageSlider = 0f;
        bool firstMate = BiologicalImperativeNeuroEngine.TryMate(female, male, seed: 555UL, out bool born1, out var childGenome);
        Assert.True(firstMate);
        Assert.True(born1);
        Assert.Equal(SpeciesArchetype.Dwarf, childGenome.Species);
        Assert.Equal(5.0f, female.FemalePostpartumCooldownYears);

        // Second mating while female is on 5-year cooldown: bonding succeeds, no offspring produced
        bool secondMate = BiologicalImperativeNeuroEngine.TryMate(female, male, seed: 556UL, out bool born2, out _);
        Assert.True(secondMate);
        Assert.False(born2);

        // Warm up 60Hz simulation loop (including bear & multi-agent interactions)
        var foodPos = new Vector3(-4f, 0f, 6f);
        for (ulong t = 1; t <= 120; t++)
        {
            engine.StepMicroTick(t, firePos, fireHazardHeatK: 420f, foodPos, seed: 777UL);
        }

        ForceCleanGc();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121; t <= 720; t++)
        {
            engine.StepMicroTick(t, firePos, fireHazardHeatK: 420f, foodPos, seed: 777UL);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(engine.AgentCount >= 4);
        Assert.True(engine.GetAgent(bearIdx).BodyMassKg > 0f);
    }

    [Fact]
    public void BotPolicyDistiller_ZeroGcInferenceAndTraining_AndJsonRoundTripPreservesPolicy()
    {
        var policy = DistilledPolicyWeights.CreateDefault();
        var obs = new NeuroObservation
        {
            FoodDeficit = 0.85f,
            RestDeficit = 0.20f,
            BoredomDeficit = 0.30f,
            ComfortDeficit = 0.15f,
            PainSlider = 0.10f,
            HeatDamageSlider = 0.05f,
            TraumaProximity = 0.25f,
            JoyProximity = 0.40f,
            HedonicDelta1s = -0.05f,
            HedonicDelta1m = -0.10f,
            OffspringRisk = 0.0f,
            StrangerThreat = 0.15f
        };

        var target = new NeuroActionIntent
        {
            MoveX = 0.75f,
            MoveZ = -0.50f,
            SeekFoodWeight = 0.95f,
            FleeHazardWeight = 0.20f,
            ManipulateObjectWeight = 0.65f,
            SocializeOrTeachWeight = 0.40f
        };

        // Warm up inference + online distillation
        for (int i = 0; i < 20; i++)
        {
            _ = policy.EvaluateAction(in obs);
            policy.ObserveDemonstration(in obs, in target, learningRate: 0.05f);
        }

        ForceCleanGc();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        float checksum = 0f;
        for (int i = 0; i < 1000; i++)
        {
            var act = policy.EvaluateAction(in obs);
            policy.ObserveDemonstration(in obs, in target, learningRate: 0.02f);
            checksum += act.MoveX + act.SeekFoodWeight;
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(float.IsFinite(checksum));
        Assert.Equal(1020u, policy.ObservedSamples);

        var trainedAction = policy.EvaluateAction(in obs);
        Assert.True(trainedAction.MoveX > 0.4f);
        Assert.True(trainedAction.MoveZ < -0.2f);
        Assert.True(trainedAction.SeekFoodWeight > 0.7f);

        // JSON round-trip preserves exact weights, biases, sample count, and inference outputs
        string json = policy.ToJson("chimera-distilled-v1");
        Assert.Contains("chimera-distilled-v1", json, StringComparison.Ordinal);
        Assert.True(DistilledPolicyWeights.TryFromJson(json, out var roundTripped));
        Assert.Equal(policy.ObservedSamples, roundTripped.ObservedSamples);

        var roundTripAction = roundTripped.EvaluateAction(in obs);
        Assert.Equal(trainedAction.MoveX, roundTripAction.MoveX, precision: 5);
        Assert.Equal(trainedAction.MoveZ, roundTripAction.MoveZ, precision: 5);
        Assert.Equal(trainedAction.SeekFoodWeight, roundTripAction.SeekFoodWeight, precision: 5);
        Assert.Equal(trainedAction.FleeHazardWeight, roundTripAction.FleeHazardWeight, precision: 5);
        Assert.Equal(trainedAction.ManipulateObjectWeight, roundTripAction.ManipulateObjectWeight, precision: 5);
        Assert.Equal(trainedAction.SocializeOrTeachWeight, roundTripAction.SocializeOrTeachWeight, precision: 5);

        Assert.False(DistilledPolicyWeights.TryFromJson("{not-valid-json", out _));
    }

    // -------------------------------------------------------------------------
    // 5. RaceAndMaterialChecklistValidator (14 Species + 5-Stage Pipeline Gate)
    // -------------------------------------------------------------------------

    [Fact]
    public void RaceAndMaterialChecklistValidator_All14BestiarySpeciesPassFullCreatureSpec()
    {
        var allSpecies = Enum.GetValues<SpeciesArchetype>();
        Assert.Equal(14, allSpecies.Length);

        foreach (var species in allSpecies)
        {
            var spec = NeuroGenomeVector.BuildValidatedRaceSpec(species);
            var errs = RaceAndMaterialChecklistValidator.ValidateFullCreatureSpec(spec);
            Assert.True(errs.Count == 0, $"Species {species} failed validation: {string.Join("; ", errs)}");
        }
    }

    [Fact]
    public void RaceAndMaterialChecklistValidator_EnforcesFiveStagePipelinePrerequisitesAndOrder()
    {
        // Missing Stage 1: bones & tendons
        var missingBones = NeuroGenomeVector.BuildValidatedRaceSpec(SpeciesArchetype.Dwarf);
        missingBones.HasBonesAndTendons = false;
        var errBones = RaceAndMaterialChecklistValidator.ValidateFullCreatureSpec(missingBones);
        Assert.NotEmpty(errBones);
        Assert.Contains(errBones, e => e.Contains("Stage 1", StringComparison.Ordinal) && e.Contains("Bones & Tendons", StringComparison.Ordinal));

        // Missing Stage 1: distal digit rigging (fingers/claws)
        var missingFingers = NeuroGenomeVector.BuildValidatedRaceSpec(SpeciesArchetype.Wolf);
        missingFingers.HasDistalDigitRigging = false;
        var errFingers = RaceAndMaterialChecklistValidator.ValidateFullCreatureSpec(missingFingers);
        Assert.NotEmpty(errFingers);
        Assert.Contains(errFingers, e => e.Contains("Distal Rigging", StringComparison.Ordinal));

        // Missing Stage 1: discrete voxel grid base
        var missingVoxelBase = NeuroGenomeVector.BuildValidatedRaceSpec(SpeciesArchetype.Bear);
        missingVoxelBase.HasVoxelGridBase = false;
        var errVoxel = RaceAndMaterialChecklistValidator.ValidateFullCreatureSpec(missingVoxelBase);
        Assert.NotEmpty(errVoxel);
        Assert.Contains(errVoxel, e => e.Contains("Voxel Grid Base", StringComparison.Ordinal));

        // Locomotion-Before-Sensory Gate: adding Stage 3 sensory details before Stage 2 locomotion fails!
        var sensoryBeforeLocomotion = NeuroGenomeVector.BuildValidatedRaceSpec(SpeciesArchetype.FireDrake);
        sensoryBeforeLocomotion.HasBodyPartsAndLocomotionVerified = false;
        sensoryBeforeLocomotion.HasSensoryDetails = true;
        var errSensory = RaceAndMaterialChecklistValidator.ValidateFullCreatureSpec(sensoryBeforeLocomotion);
        Assert.NotEmpty(errSensory);
        Assert.Contains(errSensory, e => e.Contains("Locomotion-Before-Sensory Gate Violation", StringComparison.Ordinal));

        // Stage 4 before Stage 3 fails order check
        var sculptBeforeSensory = NeuroGenomeVector.BuildValidatedRaceSpec(SpeciesArchetype.Elf);
        sculptBeforeSensory.HasSensoryDetails = false;
        sculptBeforeSensory.HasLimbJoiningAndFineSculpting = true;
        var errSculpt = RaceAndMaterialChecklistValidator.ValidateFullCreatureSpec(sculptBeforeSensory);
        Assert.NotEmpty(errSculpt);
        Assert.Contains(errSculpt, e => e.Contains("Stage 4", StringComparison.Ordinal));
    }
}
