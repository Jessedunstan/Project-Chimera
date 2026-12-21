using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class Phase5HybridSheathVoxelTests
{
    [Fact]
    public void HybridSheathVoxelRegistry_AllArchetypesGenerateValidGridsAndFiniteSurfaceProjections()
    {
        foreach (SheathPropArchetype archetype in Enum.GetValues<SheathPropArchetype>())
        {
            if (archetype == SheathPropArchetype.None) continue;

            HybridSheathProfile profile = HybridSheathVoxelRegistry.GetProfile(archetype);
            IsotropicMicroVoxelGrid grid = HybridSheathVoxelRegistry.BuildMicroGrid(archetype);

            Assert.True(grid.PopCount() > 0, $"Expected non-empty micro-voxel grid for {archetype}");
            Assert.True(profile.SheathCurvature01 > 0f);

            HybridSheathVoxelRegistry.ProjectToSheathSurface(
                archetype,
                new Vector3(profile.HalfExtents.X * 0.8f, profile.HalfExtents.Y * 0.3f, profile.HalfExtents.Z * 0.7f),
                profile.HalfExtents,
                profile.SheathCurvature01,
                out Vector3 proj,
                out Vector3 normal);

            Assert.False(float.IsNaN(proj.X) || float.IsNaN(proj.Y) || float.IsNaN(proj.Z));
            Assert.InRange(normal.Length(), 0.99f, 1.01f);
        }
    }

    [Fact]
    public void FormPreservingBreakage_ToolStrikeSplitPreservesSheathArchetypeOnSeveredChunks()
    {
        var engine = new DetonateStructuralJointEngine();
        engine.SetGroundPlaneY(0f);

        int id = engine.SpawnSheathPropBody(
            SheathPropArchetype.Wheel,
            new Vector3(0f, 1.0f, 0f),
            Quaternion.Identity,
            Vector3.Zero,
            MaterialId.WoodOak,
            isStaticAnchor: false);

        Assert.True(id >= 0);
        int initialBodies = engine.Bodies.Length;

        bool hit = engine.ApplyPlayerToolStrike(
            id,
            new Vector3(0f, 1.0f, 0f),
            Vector3.UnitX,
            impactForceN: 4500f,
            out int carvedVoxels,
            out bool bodySplit,
            out bool bodyShattered);

        Assert.True(hit);
        Assert.True(carvedVoxels > 0);
        Assert.False(bodyShattered);
        Assert.True(bodySplit || engine.Bodies[id].MicroVoxelCount > 0);

        if (bodySplit)
        {
            Assert.True(engine.Bodies.Length > initialBodies);
            Assert.Equal(SheathPropArchetype.Wheel, engine.Bodies[id].SheathArchetype);
            Assert.Equal(SheathPropArchetype.Wheel, engine.Bodies[engine.Bodies.Length - 1].SheathArchetype);
        }
    }

    [Fact]
    public void BrittlePottery_HighEnergyGroundImpactShattersIntoDiscreteMicroVoxelsAndCompacts()
    {
        var engine = new DetonateStructuralJointEngine();
        engine.SetGroundPlaneY(0f);

        int potteryId = engine.SpawnSheathPropBody(
            SheathPropArchetype.Pottery,
            new Vector3(0f, 6.0f, 0f),
            Quaternion.Identity,
            new Vector3(0f, -10.5f, 0f),
            MaterialId.SoilClay,
            isStaticAnchor: false);

        Assert.True(potteryId >= 0);
        Assert.Equal(SheathPropArchetype.Pottery, engine.Bodies[potteryId].SheathArchetype);

        for (ulong tick = 0; tick < 180; tick++)
        {
            engine.StepMicroTick(tick);
        }

        Assert.True(engine.ShatteredSheathPropCount >= 1, "Expected brittle Pottery to shatter on high-energy ground impact.");
        Assert.False(engine.Bodies[potteryId].IsActive);
        Assert.True(engine.ActiveDebrisCount > 0 || engine.TotalMicroVoxelsCarved > 0);
    }

    [Fact]
    public void HybridSheathSimulation_ZeroSteadyStateHeapAllocation()
    {
        var engine = new DetonateStructuralJointEngine();
        engine.SetGroundPlaneY(0f);
        engine.SpawnSheathPropBody(SheathPropArchetype.Candle, new Vector3(0f, 0.3f, 0f), Quaternion.Identity, Vector3.Zero);
        engine.SpawnSheathPropBody(SheathPropArchetype.OrnateTap, new Vector3(1.5f, 0.3f, 0f), Quaternion.Identity, Vector3.Zero);

        // Warmup
        for (ulong i = 0; i < 30; i++) engine.StepMicroTick(i);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong i = 30; i < 330; i++) engine.StepMicroTick(i);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}
