using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Gameplay;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Destruction;
using Chimera.Core.Physics.Perspective;
using Chimera.Core.Physics.Vehicles;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

/// <summary>
/// Independent Phase 4 behavioral and 1,000-tick 0-byte steady-state GC tests
/// for Brickadia Destruction (<see cref="DynamicClusterCollapseEngine"/>),
/// Stormforge Auto-Converter &amp; PCA Auto-Rigger (<see cref="VoxelAutoConverter"/>),
/// Fez/Monument Valley Perspective (<see cref="DynamicPerspectivePlaneEngine"/>),
/// and Grounded Anti-Fast-Travel / Seed-Mystery (<see cref="GroundedLivingWorldEngine"/>).
/// </summary>
public sealed class BrickadiaStormforgePerspectiveTests
{
    private sealed class SparseTestVoxelVolume : IVoxelVolume
    {
        private readonly VoxelWorld _world = new();

        public void SetVoxel(int x, int y, int z, Voxel voxel) => _world.SetVoxel(x, y, z, voxel);

        public Voxel GetVoxel(int x, int y, int z) => _world.GetVoxel(x, y, z);

        public VoxelWorld Inner => _world;
    }

    private static void BuildBoxMesh(
        Vector3 min,
        Vector3 max,
        Span<Vector3> vertsOut,
        int vertOffset,
        Span<int> indicesOut,
        int indexOffset)
    {
        vertsOut[vertOffset + 0] = new Vector3(min.X, min.Y, min.Z);
        vertsOut[vertOffset + 1] = new Vector3(max.X, min.Y, min.Z);
        vertsOut[vertOffset + 2] = new Vector3(max.X, max.Y, min.Z);
        vertsOut[vertOffset + 3] = new Vector3(min.X, max.Y, min.Z);
        vertsOut[vertOffset + 4] = new Vector3(min.X, min.Y, max.Z);
        vertsOut[vertOffset + 5] = new Vector3(max.X, min.Y, max.Z);
        vertsOut[vertOffset + 6] = new Vector3(max.X, max.Y, max.Z);
        vertsOut[vertOffset + 7] = new Vector3(min.X, max.Y, max.Z);

        ReadOnlySpan<int> boxTris = stackalloc int[36]
        {
            0, 2, 1, 0, 3, 2,
            4, 5, 6, 4, 6, 7,
            0, 1, 5, 0, 5, 4,
            2, 3, 7, 2, 7, 6,
            0, 7, 3, 0, 4, 7,
            1, 2, 6, 1, 6, 5
        };

        for (int i = 0; i < 36; i++)
        {
            indicesOut[indexOffset + i] = vertOffset + boxTris[i];
        }
    }

    [Fact]
    public void DynamicClusterCollapseEngine_ConnectivitySplit_SeversUnsupportedSpanIntoRigidBody()
    {
        var world = new VoxelWorld();
        for (int x = 0; x < 12; x++)
        {
            for (int z = 0; z < 6; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        // Grounded pillar at x=2, bridge spanning x=2..8 at y=5, plus counterweight block at (8,4,2)
        for (int y = 1; y <= 5; y++)
        {
            world.SetVoxel(2, y, 2, Voxel.CreateSolid(MaterialId.RockGranite));
        }
        for (int x = 3; x <= 8; x++)
        {
            world.SetVoxel(x, 5, 2, Voxel.CreateSolid(MaterialId.WoodOak));
        }
        world.SetVoxel(8, 4, 2, Voxel.CreateSolid(MaterialId.WoodOak));

        var engine = new DynamicClusterCollapseEngine();
        engine.LoadLocalGridFromWorld(world, originX: 0, originY: 1, originZ: 0, sizeX: 12, sizeY: 8, sizeZ: 6);

        // Before severing: everything is connected to the grounded pillar
        int initialSplits = engine.EvaluateConnectivityAndSplit(world, new Vector3(3.5f, 5.5f, 2.5f), 400.0f, 1);
        Assert.Equal(0, initialSplits);
        Assert.Equal(0, engine.ActiveClusterCount);

        // Sever the bridge root at local (3, 4, 2) -> world (3, 5, 2)
        engine.SetLocalVoxel(3, 4, 2, MaterialId.None);
        world.SetVoxel(3, 5, 2, Voxel.Air);

        int splits = engine.EvaluateConnectivityAndSplit(world, new Vector3(3.5f, 5.5f, 2.5f), 900.0f, 2);
        Assert.True(splits >= 1);
        Assert.True(engine.SplitEventCount >= 1);
        Assert.True(engine.ActiveClusterCount >= 1);

        Span<DynamicVoxelCluster> clusters = stackalloc DynamicVoxelCluster[8];
        int active = engine.CopyActiveClusters(clusters);
        Assert.True(active >= 1);
        Assert.Equal(6, clusters[0].CellCount); // x=4..8 at y=5 (5) + (8,4,2) (1)

        // Detached voxels should have been carved out of the static VoxelWorld
        Assert.False(world.GetVoxel(5, 5, 2).IsSolid);

        // Step gravity and verify the severed rigid body falls downward
        float startY = clusters[0].Position.Y;
        for (ulong t = 3; t <= 45; t++)
        {
            engine.StepTick(world, seaLevelY: -10.0f, t);
        }
        engine.CopyActiveClusters(clusters);
        Assert.True(clusters[0].Position.Y < startY);
    }

    [Fact]
    public void DynamicClusterCollapseEngine_JointOverloadSnap_BreaksUnderExcessiveShear()
    {
        var engine = new DynamicClusterCollapseEngine();
        engine.Reset();

        ReadOnlySpan<ClusterVoxelCell> cells = stackalloc ClusterVoxelCell[2]
        {
            new ClusterVoxelCell { LocalX = 0, LocalY = 0, LocalZ = 0, Material = MaterialId.MetalIron },
            new ClusterVoxelCell { LocalX = 1, LocalY = 0, LocalZ = 0, Material = MaterialId.MetalIron }
        };

        int clusterId = engine.SpawnCluster(cells, new Vector3(4.0f, 10.0f, 4.0f), Vector3.Zero, isStaticAnchor: false);
        Assert.True(clusterId > 0);

        // Anchor the cluster with a stretched world anchor far away to trigger high shear > BreakShearForceN
        int jointId = engine.AddJoint(
            clusterId,
            clusterB: -1,
            PhysicsJointType.WeldAnchor,
            worldAnchor: new Vector3(4.0f, 14.0f, 4.0f),
            axisLocal: Vector3.UnitZ,
            breakShearForceN: 500.0f,
            breakImpactImpulseNs: 200.0f,
            stiffness: 0.90f);
        Assert.True(jointId > 0);

        // Apply a kinetic blast overload and step ticks so cluster displacement stretches the joint past BreakShearForceN
        engine.ApplyBlastDamage(null, new Vector3(4.5f, 10.0f, 4.0f), radiusMeters: 3.0f, blastEnergyJoules: 5000.0f, microTickIndex: 1);
        for (ulong t = 2; t <= 12; t++)
        {
            engine.StepTick(null, seaLevelY: -10.0f, microTickIndex: t);
        }

        Assert.True(engine.BrokenJointCount >= 1);
        Span<PhysicsJointConstraint> joints = stackalloc PhysicsJointConstraint[4];
        int count = engine.CopyActiveJoints(joints);
        Assert.True(count >= 1);
        Assert.True(joints[0].IsBroken);
        Assert.True(joints[0].StressRatio01 >= 1.0f);
        Assert.True(engine.DebrisPool.ActiveCount > 0);
    }

    [Fact]
    public void DynamicClusterCollapseEngine_DebrisBuoyancy_LightWoodFloatsWhileHeavyStoneSinks()
    {
        var engine = new DynamicClusterCollapseEngine();
        engine.Reset();

        // Spawn light oak wood (density 700 kg/m3 < 1000) and heavy granite (2680 kg/m3 > 1000) submerged at y = 2
        const float seaLevelY = 8.0f;
        engine.DebrisPool.Spawn(new Vector3(2.0f, 2.0f, 2.0f), Vector3.Zero, Vector3.Zero, MaterialId.WoodOak, 0.30f, 20.0f);
        engine.DebrisPool.Spawn(new Vector3(6.0f, 2.0f, 2.0f), Vector3.Zero, Vector3.Zero, MaterialId.RockGranite, 0.30f, 20.0f);

        for (ulong t = 1; t <= 120; t++)
        {
            engine.StepTick(null, seaLevelY, t);
        }

        Span<DebrisParticle> active = stackalloc DebrisParticle[8];
        int count = engine.DebrisPool.CopyActive(active);
        Assert.Equal(2, count);

        DebrisParticle wood = active[0].Material == MaterialId.WoodOak ? active[0] : active[1];
        DebrisParticle stone = active[0].Material == MaterialId.RockGranite ? active[0] : active[1];

        Assert.True(wood.WasInFluid);
        Assert.True(stone.WasInFluid);
        Assert.True(wood.Position.Y > 2.0f, $"Wood debris should rise buoyantly; got Y={wood.Position.Y}");
        Assert.True(stone.Position.Y < 2.0f, $"Stone debris should sink; got Y={stone.Position.Y}");
        Assert.True(wood.Position.Y > stone.Position.Y + 1.0f);
    }

    [Fact]
    public void DynamicClusterCollapseEngine_1000Ticks_ZeroSteadyStateHeapAllocation()
    {
        var world = new VoxelWorld();
        for (int x = 0; x < 10; x++)
        {
            for (int z = 0; z < 10; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        var engine = new DynamicClusterCollapseEngine();
        engine.Reset(0, 1, 0, 10, 8, 10);

        ReadOnlySpan<ClusterVoxelCell> cells = stackalloc ClusterVoxelCell[3]
        {
            new ClusterVoxelCell { LocalX = 0, LocalY = 0, LocalZ = 0, Material = MaterialId.WoodOak },
            new ClusterVoxelCell { LocalX = 1, LocalY = 0, LocalZ = 0, Material = MaterialId.WoodOak },
            new ClusterVoxelCell { LocalX = 0, LocalY = 1, LocalZ = 0, Material = MaterialId.WoodOak }
        };
        int cId = engine.SpawnCluster(cells, new Vector3(4.0f, 6.0f, 4.0f), new Vector3(0.1f, 0.0f, 0.0f));
        engine.AddJoint(cId, -1, PhysicsJointType.Hinge, new Vector3(4.0f, 7.0f, 4.0f), Vector3.UnitZ, 90000.0f, 50000.0f, 0.5f);
        engine.DebrisPool.Spawn(new Vector3(3.0f, 4.0f, 3.0f), new Vector3(0.5f, 1.0f, 0.0f), Vector3.UnitY, MaterialId.WoodOak, 0.25f, 40.0f);

        Vector3 heroPos = new(4.0f, 1.0f, 4.0f);
        Vector3 heroHalf = new(0.35f, 0.9f, 0.35f);

        // Warm up JIT and internal state
        for (ulong t = 1; t <= 60; t++)
        {
            engine.StepTick(world, seaLevelY: 2.0f, t, heroPos, heroHalf, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 61; t <= 1060; t++)
        {
            engine.StepTick(world, seaLevelY: 2.0f, t, heroPos, heroHalf, out _);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void VoxelAutoConverter_MeshToBlueprint_PcaAutoRig_AndObbHullBounds()
    {
        // Construct a symmetric humanoid-shaped multi-box mesh (torso + head + left/right arms + legs)
        Span<Vector3> verts = stackalloc Vector3[40];
        Span<int> indices = stackalloc int[180];

        // Torso
        BuildBoxMesh(new Vector3(-0.6f, 1.2f, -0.4f), new Vector3(0.6f, 3.0f, 0.4f), verts, 0, indices, 0);
        // Head
        BuildBoxMesh(new Vector3(-0.4f, 3.0f, -0.4f), new Vector3(0.4f, 3.9f, 0.4f), verts, 8, indices, 36);
        // Left Arm
        BuildBoxMesh(new Vector3(-1.6f, 2.1f, -0.25f), new Vector3(-0.6f, 2.7f, 0.25f), verts, 16, indices, 72);
        // Right Arm
        BuildBoxMesh(new Vector3(0.6f, 2.1f, -0.25f), new Vector3(1.6f, 2.7f, 0.25f), verts, 24, indices, 108);
        // Legs
        BuildBoxMesh(new Vector3(-0.5f, 0.0f, -0.3f), new Vector3(0.5f, 1.2f, 0.3f), verts, 32, indices, 144);

        VoxelBlueprintVolume blueprint = VoxelAutoConverter.ConvertMeshToVoxelBlueprint(
            verts,
            indices,
            MaterialId.MetalIron,
            targetResolution: 16,
            fillInterior: true);

        Assert.InRange(blueprint.SizeX, 2, 16);
        Assert.InRange(blueprint.SizeY, 2, 16);
        Assert.InRange(blueprint.SizeZ, 2, 16);
        Assert.True(blueprint.ActiveCellCount > 40);

        // Verify PCA Auto-Rigging
        VoxelAutoRigSkeleton skel = VoxelAutoConverter.AutoRigVoxelVolume(blueprint);
        Assert.True(skel.IsValid);
        Assert.Equal(blueprint.ActiveCellCount, skel.TotalVoxels);

        // Principal axes must be orthonormal unit vectors
        Assert.InRange(MathF.Abs(Vector3.Dot(skel.PrincipalUp, skel.PrincipalRight)), 0.0f, 1e-3f);
        Assert.InRange(MathF.Abs(Vector3.Dot(skel.PrincipalUp, skel.PrincipalForward)), 0.0f, 1e-3f);
        Assert.InRange(MathF.Abs(Vector3.Dot(skel.PrincipalRight, skel.PrincipalForward)), 0.0f, 1e-3f);

        int sumAssigned = 0;
        for (int b = 0; b < VoxelAutoRigSkeleton.BoneCount; b++)
        {
            RigBoneNode bone = skel.GetBone(b);
            Assert.Equal((RigBoneKind)b, bone.Kind);
            sumAssigned += bone.AssignedVoxelCount;
        }
        Assert.Equal(skel.TotalVoxels, sumAssigned);

        // Verify ObbVehicleHullGrid bounds and conversion
        blueprint.GetObbBounds(out Vector3 center, out Vector3 halfExtents);
        Assert.True(halfExtents.X > 0.25f);
        Assert.True(halfExtents.Y > 0.25f);
        Assert.True(halfExtents.Z > 0.25f);
        Assert.True(float.IsFinite(center.X) && float.IsFinite(center.Y) && float.IsFinite(center.Z));

        ObbVehicleHullGrid hull = blueprint.ToObbVehicleHullGrid(MaterialId.MetalIron);
        Assert.Equal(Math.Clamp(blueprint.SizeX, 2, 16), hull.SizeX);
        Assert.Equal(Math.Clamp(blueprint.SizeY, 2, 12), hull.SizeY);
        Assert.Equal(Math.Clamp(blueprint.SizeZ, 2, 24), hull.SizeZ);
        Assert.True(hull.CountIntactVoxels() > 0);
    }

    [Fact]
    public void DynamicPerspectivePlaneEngine_Fez90CardinalBridge_AndMonumentValleyVisualBridge()
    {
        var world = new VoxelWorld();
        // Ledge A at (x=4, y=5, z=0), Ledge B at (x=5, y=5, z=12) — 12m apart in Z, adjacent in North ScreenU!
        world.SetVoxel(4, 5, 0, Voxel.CreateArchitectural(MaterialId.RockMarble));
        world.SetVoxel(5, 5, 12, Voxel.CreateArchitectural(MaterialId.RockMarble));

        var perspective = new DynamicPerspectivePlaneEngine();
        perspective.Reset(PerspectiveMode.Fez, CardinalViewAxis.North);

        // Standing on Ledge A (4, 6, 0.5) -> step +1 along ScreenU bridges directly onto Ledge B at z=12
        var anchorA = new Vector3(4.5f, 6.0f, 0.5f);
        bool foundB = perspective.TryResolveProjectedStepFromAnchor(
            world,
            in anchorA,
            deltaU: 1,
            deltaY: 0,
            maxHalfDepth: 16,
            out ProjectedSurfaceHit hitB,
            requireTwoBlockHeadroom: true);

        Assert.True(foundB);
        Assert.Equal(5, hitB.WorldX);
        Assert.Equal(5, hitB.WorldY);
        Assert.Equal(12, hitB.WorldZ);
        Assert.True(hitB.HasTwoBlockHeadroom);

        // Rotating 90° clockwise to East collapses X instead of Z, so (4,5,0) and (5,5,12) no longer share adjacent ScreenU (=Z)
        Assert.Equal(CardinalViewAxis.East, perspective.RotateViewRight());
        Assert.False(perspective.TryResolveProjectedStepFromAnchor(world, in anchorA, deltaU: 1, deltaY: 0, maxHalfDepth: 16, out _));

        Assert.Equal(CardinalViewAxis.South, perspective.RotateViewRight());
        Assert.Equal(CardinalViewAxis.West, perspective.RotateViewRight());
        Assert.Equal(CardinalViewAxis.North, perspective.RotateViewRight());

        // Monument Valley Mode: orthographic projection along -Z aligns points separated by 20m in Z
        perspective.SetMode(PerspectiveMode.MonumentValley);
        Matrix4x4 view = Matrix4x4.CreateLookAt(new Vector3(0.0f, 10.0f, 30.0f), new Vector3(0.0f, 10.0f, 0.0f), Vector3.UnitY);
        Matrix4x4 proj = Matrix4x4.CreateOrthographic(40.0f, 22.5f, 0.1f, 100.0f);
        Matrix4x4 viewProj = view * proj;

        Vector3 platA = new(2.0f, 10.0f, 15.0f);
        Vector3 platB = new(2.0f, 10.0f, -5.0f);
        Vector3 offAxis = new(6.0f, 10.0f, -5.0f);

        Assert.True(DynamicPerspectivePlaneEngine.ArePlatformsVisuallyBridged(in viewProj, in platA, in platB, 18.0f));
        Assert.False(DynamicPerspectivePlaneEngine.ArePlatformsVisuallyBridged(in viewProj, in platA, in offAxis, 18.0f));

        // Pivot crank test: rotate crank until its endpoint visually aligns with crank 0
        perspective.RegisterPivotCrank(PerspectivePivotCrank.Create(
            1,
            new Vector3(0.0f, 10.0f, 15.0f),
            new Vector3(-2.0f, 0.0f, 0.0f),
            new Vector3(2.0f, 0.0f, 0.0f),
            PivotRotationAxis.Y,
            initialStep: 0));
        perspective.RegisterPivotCrank(PerspectivePivotCrank.Create(
            2,
            new Vector3(2.0f, 10.0f, -5.0f),
            new Vector3(0.0f, 0.0f, 2.0f), // rotates to (0,0,-2) or (+2,0,0) depending on step
            new Vector3(0.0f, 0.0f, -2.0f),
            PivotRotationAxis.Y,
            initialStep: 0));

        Span<MonumentValleyBridgeLink> links = stackalloc MonumentValleyBridgeLink[4];
        int aligned = perspective.EvaluateMonumentValleyBridges(in viewProj, 18.0f, links);
        Assert.Equal(1, aligned);
        Assert.True(links[0].IsBridged);

        // Rotate crank 1 by 90 degrees so its endpoint moves away laterally in X -> bridge breaks
        Assert.True(perspective.RotateCrank(1, 1));
        int afterRotate = perspective.EvaluateMonumentValleyBridges(in viewProj, 18.0f, links);
        Assert.Equal(0, afterRotate);
    }

    [Fact]
    public void DynamicPerspectivePlaneEngine_1000Ticks_ZeroSteadyStateHeapAllocation()
    {
        var world = new VoxelWorld();
        world.SetVoxel(4, 5, 0, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(5, 5, 6, Voxel.CreateSolid(MaterialId.RockGranite));

        var perspective = new DynamicPerspectivePlaneEngine();
        perspective.Reset(PerspectiveMode.MonumentValley, CardinalViewAxis.North);

        perspective.RegisterPivotCrank(PerspectivePivotCrank.Create(1, Vector3.Zero, -Vector3.UnitX, Vector3.UnitX));
        perspective.RegisterPivotCrank(PerspectivePivotCrank.Create(2, new Vector3(1.0f, 0.0f, -10.0f), Vector3.Zero, Vector3.UnitZ));

        Matrix4x4 viewProj = Matrix4x4.CreateLookAt(new Vector3(0.0f, 0.0f, 20.0f), Vector3.Zero, Vector3.UnitY)
            * Matrix4x4.CreateOrthographic(32.0f, 18.0f, 0.1f, 80.0f);
        Span<MonumentValleyBridgeLink> links = stackalloc MonumentValleyBridgeLink[4];

        for (ulong t = 1; t <= 50; t++)
        {
            perspective.TryResolveProjectedSurface(world, 5, 5, 0, 12, out _);
            perspective.EvaluateMonumentValleyBridges(in viewProj, 18.0f, links);
            _ = perspective.BuildSnapshot(t);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 51; t <= 1050; t++)
        {
            perspective.TryResolveProjectedSurface(world, 5, 5, 0, 12, out _);
            perspective.EvaluateMonumentValleyBridges(in viewProj, 18.0f, links);
            _ = perspective.BuildSnapshot(t);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void GroundedLivingWorldEngine_AntiFastTravelGating_AndPerSeedContextualMystery()
    {
        var reqs = new GroundedMilestoneRequirements(
            requiredFootstepsMeters: 200.0f,
            requiredCampNights: 2,
            requiredTribeStanding01: 0.60f);

        var engine = new GroundedLivingWorldEngine();
        engine.Reset(worldSeed: 0x3249654F4F44954UL, reqs);

        Assert.False(engine.AirshipLicenseEarned);
        Assert.False(engine.TryAuthorizeAirshipDeparture(atAirshipDock: true, inCombatOrHazard: false, hasClearSkyAbove: true, out FastTravelBlockCode code));
        Assert.Equal(FastTravelBlockCode.InsufficientFootsteps, code);

        // Teleports and airborne movement must NOT credit grounded footsteps
        Assert.Equal(0.0f, engine.RecordGroundedStep(Vector3.Zero, new Vector3(3.0f, 0.0f, 0.0f), isGrounded: false));
        Assert.Equal(0.0f, engine.RecordGroundedStep(Vector3.Zero, new Vector3(3.0f, 0.0f, 0.0f), isGrounded: true, isTeleportOrWarp: true));
        Assert.Equal(0.0f, engine.RecordGroundedStep(Vector3.Zero, new Vector3(500.0f, 0.0f, 0.0f), isGrounded: true)); // > MaxSingleTickFootstepMeters

        // Walk 210 meters in 3m grounded strides
        Vector3 pos = Vector3.Zero;
        for (int i = 0; i < 70; i++)
        {
            Vector3 next = pos + new Vector3(3.0f, 0.0f, 0.0f);
            float step = engine.RecordGroundedStep(in pos, in next, isGrounded: true);
            Assert.InRange(step, 2.99f, 3.01f);
            pos = next;
        }
        Assert.True(engine.FootstepsMeters >= 200.0f);

        // Now blocked on camp nights
        Assert.False(engine.TryAuthorizeAirshipDeparture(true, false, true, out code));
        Assert.Equal(FastTravelBlockCode.InsufficientCampNights, code);

        Assert.False(engine.RecordCampNightSurvived(wasCampfireLit: false, wasRested: false));
        Assert.True(engine.RecordCampNightSurvived(wasCampfireLit: true, wasRested: false));
        Assert.True(engine.RecordCampNightSurvived(wasCampfireLit: false, wasRested: true));

        // Now blocked on tribe standing
        Assert.False(engine.TryAuthorizeAirshipDeparture(true, false, true, out code));
        Assert.Equal(FastTravelBlockCode.InsufficientTribeStanding, code);

        engine.AddTribeStandingDelta(0.65f);
        Assert.True(engine.AirshipLicenseEarned);

        // Even with license, still gated on physical airship dock, clear sky, and non-combat
        Assert.False(engine.TryAuthorizeAirshipDeparture(atAirshipDock: false, inCombatOrHazard: false, hasClearSkyAbove: true, out code));
        Assert.Equal(FastTravelBlockCode.NotAtAirshipDock, code);

        Assert.False(engine.TryAuthorizeAirshipDeparture(atAirshipDock: true, inCombatOrHazard: true, hasClearSkyAbove: true, out code));
        Assert.Equal(FastTravelBlockCode.InCombatOrHazard, code);

        Assert.False(engine.TryAuthorizeAirshipDeparture(atAirshipDock: true, inCombatOrHazard: false, hasClearSkyAbove: false, out code));
        Assert.Equal(FastTravelBlockCode.SubterraneanCeiling, code);

        Assert.True(engine.TryAuthorizeAirshipDeparture(atAirshipDock: true, inCombatOrHazard: false, hasClearSkyAbove: true, out code));
        Assert.Equal(FastTravelBlockCode.None, code);

        // Per-seed contextual mystery permutation
        SeedContextualMystery mSeedA1 = SeedContextualMystery.Generate(11111UL, BiomeId.Forest, StratigraphicLayerType.Sedimentary, 2, -1);
        SeedContextualMystery mSeedA2 = SeedContextualMystery.Generate(11111UL, BiomeId.Forest, StratigraphicLayerType.Sedimentary, 2, -1);
        SeedContextualMystery mSeedB = SeedContextualMystery.Generate(99999UL, BiomeId.Forest, StratigraphicLayerType.Sedimentary, 2, -1);
        SeedContextualMystery mBiomeB = SeedContextualMystery.Generate(11111UL, BiomeId.SubterraneanCrystalGrotto, StratigraphicLayerType.Metamorphic, 2, -1);

        Assert.Equal(mSeedA1, mSeedA2);
        Assert.NotEqual(mSeedA1.MysterySignature, mSeedB.MysterySignature);
        Assert.NotEqual(mSeedA1.MysterySignature, mBiomeB.MysterySignature);

        // Verify distinct glyph and ritual permutations
        Assert.NotEqual(mSeedA1.Glyph0, mSeedA1.Glyph1);
        Assert.NotEqual(mSeedA1.Glyph1, mSeedA1.Glyph2);
        Assert.NotEqual(mSeedA1.Glyph2, mSeedA1.Glyph3);
        Assert.NotEqual(mSeedA1.Ritual0, mSeedA1.Ritual1);
        Assert.NotEqual(mSeedA1.Ritual1, mSeedA1.Ritual2);

        // Solve active mystery through GroundedLivingWorldEngine
        SeedContextualMystery active = engine.UpdateContextualMystery(11111UL, BiomeId.Forest, StratigraphicLayerType.Sedimentary, 128, -64);
        Assert.False(engine.TrySolveActiveMystery(255, 255, 255, 255, active.Ritual0, active.Ritual1, active.Ritual2));
        Assert.True(engine.TrySolveActiveMystery(active.Glyph0, active.Glyph1, active.Glyph2, active.Glyph3, active.Ritual0, active.Ritual1, active.Ritual2));
        Assert.Equal(1, engine.MysteriesSolvedCount);
    }

    [Fact]
    public void GroundedLivingWorldEngine_1000Ticks_ZeroSteadyStateHeapAllocation()
    {
        var engine = new GroundedLivingWorldEngine();
        engine.Reset(0x3249654F4F44954UL);

        Vector3 pos = Vector3.Zero;
        for (ulong t = 1; t <= 50; t++)
        {
            Vector3 next = pos + new Vector3(0.5f, 0.0f, 0.0f);
            engine.RecordGroundedStep(in pos, in next, isGrounded: true);
            engine.UpdateContextualMystery(0x3249654F4F44954UL, BiomeId.Plains, StratigraphicLayerType.Sedimentary, (int)pos.X, 0);
            _ = engine.BuildSnapshot(t);
            pos = next;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 51; t <= 1050; t++)
        {
            Vector3 next = pos + new Vector3(0.5f, 0.0f, 0.0f);
            engine.RecordGroundedStep(in pos, in next, isGrounded: true);
            engine.UpdateContextualMystery(0x3249654F4F44954UL, BiomeId.Plains, StratigraphicLayerType.Sedimentary, (int)pos.X, 0);
            _ = engine.BuildSnapshot(t);
            pos = next;
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
