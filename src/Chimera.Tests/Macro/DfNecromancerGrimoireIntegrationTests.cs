using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfNecromancerGrimoireIntegrationTests
{
    [Fact]
    public void DfBodyPartAnatomy_CartilageEarHasNoBone_AndCannotReanimate()
    {
        var ear = DfBodyPartAnatomy.CreateEarOrCartilageAppendage(partId: 7, parentPartId: 1);
        Assert.False(ear.HasBone, "Cartilage/skin appendage must not falsely set HasBone.");
        Assert.False(DfNecromancyCoreEngine.CanReanimateLimb(in ear, 0.002f));

        var hand = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 4, parentPartId: 2);
        Assert.True(hand.HasBone);
        Assert.True(DfNecromancyCoreEngine.CanReanimateLimb(in hand, 0.002f));
    }

    [Fact]
    public void DfNecromancerGrimoireEngine_LiveLedgerAndZeroGc_StepThrallVoxelCollisionAndHealthDamage()
    {
        var ledger = new HistoricalLedger();
        var slab = DfNecromancerGrimoireEngine.GenerateGrimoireSlab(0x03249654F4F44954UL, 666u, 1000UL);
        DfNecromancerGrimoireEngine.RecordTowerAndGrimoireInLiveLedger(ledger, in slab, 48, 25, -48, 1995);
        Assert.True(ledger.Count >= 2);

        var world = new VoxelWorld();
        var chunk = world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));
        for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
                chunk.SetVoxel(x, 2, z, Voxel.CreateSolid(MaterialId.RockBasalt));
        // Solid obsidian wall at X=8
        for (int y = 3; y <= 6; y++)
            for (int z = 0; z < 16; z++)
                chunk.SetVoxel(8, y, z, Voxel.CreateSolid(MaterialId.RockObsidian));

        var hand = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 4, parentPartId: 2);
        var thrall = DfNecromancyCoreEngine.ReanimateLimb(800u, 666u, in hand, new Vector3(6.5f, 3.0f, 8.0f));
        var target = new Vector3(11.0f, 3.0f, 8.0f);

        for (ulong t = 0; t < 120; t++)
        {
            DfNecromancyCoreEngine.StepThrallMicroTick(ref thrall, world, in target, t, out _);
        }
        Assert.True(thrall.Position.X < 8.0f, "Thrall must not clip through solid obsidian wall.");

        // Thrall melee strike inflicts real PawnHealthSet damage + bloodloss
        var heroHealth = PawnHealthSet.CreateFresh();
        DfNecromancyCoreEngine.ExecuteThrallStrikeOnHealth(in thrall, ref heroHealth);
        Assert.True(heroHealth.GetOverallHealthFraction() < 1.0f);

        // Projection uses distinct Thrall species while alive
        Span<DfReanimatedThrall> thralls = stackalloc DfReanimatedThrall[1];
        thralls[0] = thrall;
        Span<PawnRenderState> pawns = stackalloc PawnRenderState[1];
        CreatureRenderProjector.ProjectThralls(thralls, pawns, 0, out int written);
        Assert.Equal(1, written);
        Assert.Equal((byte)CreatureSpeciesId.ThrallSeveredHand, pawns[0].SpeciesId);
        Assert.True(CreatureSpeciesCatalog.TryGetRecord(CreatureSpeciesId.ThrallSeveredHand, out _));

        // Hero pulverizes thrall
        Assert.True(DfNecromancyCoreEngine.ApplyKineticStrikeToThrall(ref thrall, 15000f, 15f, 1.2f, out _));
        Assert.True(thrall.StructuralIntegrity < 1.0f);
    }

    [Fact]
    public void DfNecromancerGrimoireAndThrall_ZeroSteadyStateGcAllocations()
    {
        using var dfLedger = new DfHistoricalLedger();
        var slab = DfNecromancerGrimoireEngine.GenerateGrimoireSlab(42UL, 1u, 100UL);
        var world = new VoxelWorld();
        world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));
        var hand = DfBodyPartAnatomy.CreateStandardHumanoidLimb(4, 2);
        var thrall = DfNecromancyCoreEngine.ReanimateLimb(800u, 1u, in hand, new Vector3(4, 3, 4));
        var target = new Vector3(5, 3, 4);

        for (int w = 0; w < 64; w++)
        {
            DfNecromancerGrimoireEngine.RecordTowerAndGrimoireInChronicle(dfLedger, in slab, 1, 1, (ulong)w, out _, out _);
            DfNecromancyCoreEngine.StepThrallMicroTick(ref thrall, world, in target, (ulong)w, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 64; t < 664; t++)
        {
            DfNecromancyCoreEngine.StepThrallMicroTick(ref thrall, world, in target, (ulong)t, out _);
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }
}
