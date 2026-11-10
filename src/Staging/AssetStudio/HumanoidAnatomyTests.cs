using System;
using System.Numerics;
using Chimera.Staging.AssetStudio.HumanoidAnatomy;
using Xunit;

namespace Chimera.Staging.AssetStudio;

public class HumanoidAnatomyTests
{
    [Fact]
    public void FacialMorphEngine_PresetsProduceDistinctPhenotypes()
    {
        Vector3 earTip = new Vector3(0.19f, 1.55f, 0f);

        // Elf vs Human
        Vector3 humanEar = FacialMorphEngine.DeformEarVertex(earTip, true, FacialMorphSliders.Default);
        Vector3 elfEar = FacialMorphEngine.DeformEarVertex(earTip, true, FacialMorphSliders.ElfPreset);
        Assert.True(elfEar.Y > humanEar.Y, "Elf ear must be elevated higher than human ear");
        Assert.True(elfEar.Z < humanEar.Z, "Elf ear must extend backwards");

        // Goblin flare vs Human
        Vector3 goblinEar = FacialMorphEngine.DeformEarVertex(earTip, true, FacialMorphSliders.GoblinPreset);
        Assert.True(goblinEar.X > humanEar.X, "Goblin ear must flare laterally outwards");

        // Dwarf Jaw vs Elf Jaw
        Vector3 jawVertex = new Vector3(0.08f, 1.42f, 0.10f);
        Vector3 dwarfJaw = FacialMorphEngine.DeformJawVertex(jawVertex, FacialMorphSliders.DwarfPreset);
        Vector3 elfJaw = FacialMorphEngine.DeformJawVertex(jawVertex, FacialMorphSliders.ElfPreset);
        Assert.True(dwarfJaw.X > elfJaw.X, "Dwarf jaw must be significantly wider than gracile elf jaw");
    }

    [Fact]
    public void FacialMorphEngine_ZeroSteadyStateHeapAllocation()
    {
        Vector3 v = new Vector3(0.15f, 1.55f, 0.05f);
        var sliders = FacialMorphSliders.GoblinPreset;

        // JIT warmup
        for (int i = 0; i < 50; i++)
        {
            v = FacialMorphEngine.DeformEarVertex(v, true, sliders);
            v = FacialMorphEngine.DeformNoseVertex(v, sliders);
            v = FacialMorphEngine.DeformJawVertex(v, sliders);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            v = FacialMorphEngine.DeformEarVertex(v, true, sliders);
            v = FacialMorphEngine.DeformNoseVertex(v, sliders);
            v = FacialMorphEngine.DeformJawVertex(v, sliders);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, afterAlloc - beforeAlloc);
    }

    [Fact]
    public void TwoBoneAnalyticalIk_SolvesReachabilityDeterministically()
    {
        Vector3 shoulder = new Vector3(0.30f, 1.40f, 0f);
        Vector3 target = new Vector3(0.20f, 0.95f, 0.20f); // Near trouser pocket within 0.70m arm reach
        Vector3 pole = new Vector3(0.50f, 1.0f, -0.20f);  // Elbow bends outward/back

        bool reachable = TwoBoneAnalyticalIk.SolveTwoBoneIk(
            shoulder, target, pole,
            upperLength: 0.35f, lowerLength: 0.35f,
            out Vector3 elbowPos,
            out Quaternion upperRot,
            out Quaternion lowerRot);

        Assert.True(reachable);
        Assert.NotEqual(shoulder, elbowPos);
        Assert.True((elbowPos - shoulder).Length() < 0.36f);
        Assert.True((target - elbowPos).Length() < 0.36f);
    }

    [Fact]
    public void TwoBoneAnalyticalIk_ZeroSteadyStateHeapAllocation()
    {
        Vector3 shoulder = new Vector3(0.30f, 1.40f, 0f);
        Vector3 target = new Vector3(0.20f, 0.95f, 0.20f);
        Vector3 pole = new Vector3(0.50f, 1.0f, -0.20f);

        // JIT warmup
        for (int i = 0; i < 50; i++)
        {
            TwoBoneAnalyticalIk.SolveTwoBoneIk(shoulder, target, pole, 0.35f, 0.35f, out _, out _, out _);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            TwoBoneAnalyticalIk.SolveTwoBoneIk(shoulder, target, pole, 0.35f, 0.35f, out _, out _, out _);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, afterAlloc - beforeAlloc);
    }

    [Fact]
    public void UnmanagedTooth_ShattersAndDetachesCorrectly()
    {
        UnmanagedTooth tooth = new UnmanagedTooth(ToothType.Canine, 0, new Vector3(0.02f, 1.43f, 0.12f));
        Assert.False(tooth.IsDetached);
        Assert.False(tooth.IsFractured);

        tooth.IsDetached = true;
        Assert.True(tooth.IsDetached);

        tooth.IsFractured = true;
        Assert.True(tooth.IsFractured);
    }

    [Fact]
    public void SeveredGibEntity_BallisticsAndPocketStorageFunction()
    {
        SeveredGibEntity earGib = new SeveredGibEntity(
            entityId: 101,
            partId: 11, // LeftEar
            pawnId: 1,
            origin: new Vector3(0, 1.55f, 0),
            initialVelocity: new Vector3(0.5f, 1.0f, 0.2f),
            massGrams: 28f,
            volumeCm3: 25f,
            initialBleedRateMlPerTick: 0.8f);

        Assert.False(earGib.IsOnGround);
        Assert.False(earGib.InPocket);

        // Step 60 ticks of flight down to floor (groundY = 0)
        for (int t = 0; t < 60; t++)
        {
            earGib.StepSimulationTick(gravityMs2: 9.81f, groundY: 0f);
        }

        Assert.True(earGib.IsOnGround);
        Assert.Equal(0f, earGib.PositionMeters.Y);

        // Transition into pocket
        earGib.InPocket = true;
        earGib.StepSimulationTick();
        Assert.True(earGib.InPocket);
    }

    [Fact]
    public void WearablePocketContainer_EnforcesCapacityAndFlapKinematics()
    {
        WearablePocketContainer pocket = new WearablePocketContainer(ApparelContainerType.TrouserPocketLeft, volumeCm3: 1200f, maxItems: 3);
        Assert.Equal(0, pocket.StoredItemCount);
        Assert.False(pocket.IsFlapOpen);

        // Open flap
        pocket.UpdateFlapAnimation(openDesired: true, deltaSec: 0.25f);
        Assert.True(pocket.FlapOpenRatio01 > 0.8f);

        // Insert items
        bool ins1 = pocket.TryInsertItem(itemVolumeCm3: 400f);
        bool ins2 = pocket.TryInsertItem(itemVolumeCm3: 500f);
        bool ins3 = pocket.TryInsertItem(itemVolumeCm3: 250f);
        bool ins4 = pocket.TryInsertItem(itemVolumeCm3: 200f); // Exceeds max items (3)

        Assert.True(ins1);
        Assert.True(ins2);
        Assert.True(ins3);
        Assert.False(ins4, "Cannot exceed max item capacity");
        Assert.Equal(3, pocket.StoredItemCount);
        Assert.Equal(1150f, pocket.CurrentVolumeUsedCm3);
    }
}
