using System;
using System.Numerics;
using Xunit;

namespace Chimera.Staging.AssetStudio;

public class AssetStudioTests
{
    [Fact]
    public void MasterAnatomicalRegistry_HasExact51Parts_AndValidRoot()
    {
        Assert.Equal(51, MasterAnatomicalRegistry.TotalParts);

        ref readonly var torso = ref MasterAnatomicalRegistry.GetPart(AnatomicalPartId.Torso);
        Assert.Equal(AnatomicalPartId.Torso, torso.PartId);
        Assert.Equal(-1, torso.ParentPartId);
        Assert.True(torso.IsVital);
        Assert.True(torso.BaseMassGrams > 20000f);
    }

    [Fact]
    public void MasterAnatomicalRegistry_AllPartsHavePositiveBoundsAndMass()
    {
        for (int i = 0; i < MasterAnatomicalRegistry.TotalParts; i++)
        {
            ref readonly var part = ref MasterAnatomicalRegistry.GetPart((AnatomicalPartId)i);
            Assert.True(part.VoxelBounds.SizeX > 0, $"Part {part.PartId} has invalid SizeX");
            Assert.True(part.VoxelBounds.SizeY > 0, $"Part {part.PartId} has invalid SizeY");
            Assert.True(part.VoxelBounds.SizeZ > 0, $"Part {part.PartId} has invalid SizeZ");
            Assert.True(part.BaseMassGrams > 0, $"Part {part.PartId} has non-positive mass");
            Assert.True(part.VoxelBounds.VolumeCubicCentimeters > 0);

            if (part.PartId != AnatomicalPartId.Torso)
            {
                Assert.True(part.ParentPartId >= 0 && part.ParentPartId < MasterAnatomicalRegistry.TotalParts,
                    $"Part {part.PartId} has invalid parent index {part.ParentPartId}");
            }
        }
    }

    [Fact]
    public void MasterAnatomicalRegistry_CalculatesPlausibleHumanoidTotalMass()
    {
        float totalMassGrams = MasterAnatomicalRegistry.CalculateTotalHumanoidMassGrams();
        float totalMassKg = totalMassGrams / 1000f;

        // Standard adult human mass is between 60 kg and 90 kg
        Assert.InRange(totalMassKg, 60f, 95f);
    }

    [Fact]
    public void WearableSockets_ArePinnedToValidBones_WithPlausibleCapacities()
    {
        Assert.Equal(7, MasterAnatomicalRegistry.TotalSockets);

        ref readonly var backpack = ref MasterAnatomicalRegistry.GetSocket(ContainerSocketId.Backpack);
        Assert.Equal(AnatomicalPartId.Torso, backpack.ParentPartId);
        Assert.Equal(32000f, backpack.VolumeCapacityCm3);

        ref readonly var pocketL = ref MasterAnatomicalRegistry.GetSocket(ContainerSocketId.TrouserPocketLeft);
        Assert.Equal(AnatomicalPartId.LeftUpperLeg, pocketL.ParentPartId);
        Assert.Equal(1200f, pocketL.VolumeCapacityCm3);

        ref readonly var pouch = ref MasterAnatomicalRegistry.GetSocket(ContainerSocketId.BeltPouch);
        Assert.Equal(AnatomicalPartId.Pelvis, pouch.ParentPartId);
        Assert.Equal(2500f, pouch.VolumeCapacityCm3);
    }

    [Fact]
    public void GaussianAnchorRecord_BilinearInterpolation_MatchesQuadCornersAndCenter()
    {
        Vector3 v0 = new Vector3(0, 0, 0);
        Vector3 v1 = new Vector3(1, 0, 0);
        Vector3 v2 = new Vector3(1, 1, 0);
        Vector3 v3 = new Vector3(0, 1, 0);
        Vector3 normal = new Vector3(0, 0, 1);

        GaussianAnchorRecord anchor = new GaussianAnchorRecord
        {
            QuadIndex = 12,
            PartId = (byte)AnatomicalPartId.Head,
            U = 0.5f,
            V = 0.5f,
            NormalOffsetMm = 2.0f // 2mm outward
        };

        Vector3 pos = anchor.EvaluateWorldPosition(v0, v1, v2, v3, normal);

        Assert.Equal(0.5f, pos.X, 3);
        Assert.Equal(0.5f, pos.Y, 3);
        Assert.Equal(0.002f, pos.Z, 4); // 2mm = 0.002m
    }

    [Fact]
    public void ContinuousMorphEvaluator_DeformsFeaturesDeterministically()
    {
        Vector3 earVertex = new Vector3(0.19f, 1.55f, 0f);

        Vector3 baseDeform = ContinuousMorphEvaluator.DeformVertex(earVertex, AnatomicalPartId.RightEar, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f);
        Assert.Equal(earVertex, baseDeform);

        // High Elf elongation (slider = 1.0)
        Vector3 elfDeform = ContinuousMorphEvaluator.DeformVertex(earVertex, AnatomicalPartId.RightEar, 1.0f, 0.5f, 0.5f, 0.5f, 0.5f);
        Assert.True(elfDeform.Y > earVertex.Y, "Elf ear must elongate upward");
        Assert.True(elfDeform.Z < earVertex.Z, "Elf ear must sweep posterior");

        // Broad dwarf jaw (slider = 1.0)
        Vector3 jawVertex = new Vector3(0.10f, 1.42f, 0.12f);
        Vector3 dwarfJaw = ContinuousMorphEvaluator.DeformVertex(jawVertex, AnatomicalPartId.Jaw, 0.5f, 0.5f, 0.5f, 1.0f, 0.5f);
        Assert.True(dwarfJaw.X > jawVertex.X, "Dwarf jaw must widen laterally");
    }

    [Fact]
    public void ContinuousMorphEvaluator_ZeroSteadyStateHeapAllocation()
    {
        Vector3 v = new Vector3(0.15f, 1.2f, 0.05f);

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            v = ContinuousMorphEvaluator.DeformVertex(v, AnatomicalPartId.RightUpperArm, 0.8f, 0.5f, 0.5f, 0.5f, 0.9f);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            v = ContinuousMorphEvaluator.DeformVertex(v, AnatomicalPartId.RightUpperArm, 0.8f, 0.5f, 0.5f, 0.5f, 0.9f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, afterAlloc - beforeAlloc);
    }
}
