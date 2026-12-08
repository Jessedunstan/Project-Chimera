using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Syndromes;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfBeastSimulationTests
{
    [Fact]
    public void DfBeastGenerator_AllVectorsMapToRealSyndromes_AndMaterialRegistryIsQueried()
    {
        bool sawMetal = false, sawMineral = false, sawGem = false;
        for (uint s = 1; s <= 120; s++)
        {
            var beast = DfBeastGenerator.GenerateBeast(s);
            if (beast.AttackVector != DfBeastAttackVector.None)
            {
                Assert.True(DfSyndromeDefinition.TryGetById(beast.InjectedSyndromeId, out var syn),
                    $"AttackVector {beast.AttackVector} must map to real DfSyndromeDefinition (got ID {beast.InjectedSyndromeId}).");
                Assert.Equal(beast.InjectedSyndromeId, syn.SyndromeId);
            }
            if (beast.MaterialClass == DfBeastMaterialClass.SolidMetal) sawMetal = true;
            if (beast.MaterialClass == DfBeastMaterialClass.SolidMineral) sawMineral = true;
            if (beast.MaterialClass == DfBeastMaterialClass.CrystallineGem) sawGem = true;
        }
        Assert.True(sawMetal && sawMineral && sawGem, "Seeds 1..120 must cover Metal, Mineral, and Gem beasts.");
    }

    [Fact]
    public void DfBeastSimulationEngine_ZeroGcAllocations_AndSuspendsWhenChunkUnloaded()
    {
        var world = new VoxelWorld();
        var chunk = world.GetOrCreateChunk(new ChunkCoord(0, -2, 0)); // Y = -32..-17 (Cavern 2)
        for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
                chunk.SetVoxel(x, 4, z, Voxel.CreateSolid(MaterialId.RockBasalt));

        var beast = DfBeastSimulationEngine.SpawnBeast(901, 0x03249654u, new Vector3(8.5f, -27.0f, 8.5f), cavernLayer: 2);
        var heroPos = new Vector3(11.0f, -27.0f, 8.5f);

        // Warmup
        for (int w = 0; w < 64; w++)
        {
            DfBeastSimulationEngine.StepMicroTick(ref beast, world, in heroPos, 1f / 60f, (ulong)w, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 64; t < 1064; t++)
        {
            DfBeastSimulationEngine.StepMicroTick(ref beast, world, in heroPos, 1f / 60f, t, out _);
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
        Assert.Equal((byte)0, beast.IsSuspended);

        // Unloaded chunk must suspend beast cleanly instead of falling through air
        var unloadedPos = new Vector3(500.0f, -56.0f, 500.0f);
        var suspendedBeast = DfBeastSimulationEngine.SpawnBeast(902, 42u, unloadedPos, cavernLayer: 3);
        DfBeastSimulationEngine.StepMicroTick(ref suspendedBeast, world, in heroPos, 1f / 60f, 1, out _);
        Assert.Equal((byte)1, suspendedBeast.IsSuspended);
        Assert.Equal(unloadedPos, suspendedBeast.Position);
    }

    [Fact]
    public void DfBeastSimulationEngine_ArmorPenetrationAndSyndromeInoculation_WorkEndToEnd()
    {
        var beast = DfBeastSimulationEngine.SpawnBeast(901, 7u, new Vector3(0, 0, 0), cavernLayer: 3);
        float startIntegrity = beast.StructuralIntegrity01;

        bool hit = DfBeastSimulationEngine.ApplyKineticStrike(ref beast, strikeForceNewtons: 8000f, strikerContactAreaMm2: 12f, strikerSharpness: 1.5f, out float shearKPa, out _);
        Assert.True(hit);
        Assert.True(shearKPa > 0f);
        Assert.True(beast.StructuralIntegrity01 < startIntegrity);

        // Verify PawnHealthSet + DfSyndromeEngine integration
        var health = PawnHealthSet.CreateFresh();
        Span<DfActiveSyndrome> syndromes = stackalloc DfActiveSyndrome[1];
        Assert.True(DfSyndromeDefinition.TryGetById(104, out var burnDef));
        syndromes[0] = new DfActiveSyndrome { Definition = burnDef, InoculationMicroTick = 0, IsActive = true };

        DfSyndromeEngine.Step(syndromes, currentMicroTick: 120);
        Assert.True(syndromes[0].CurrentSeverity > 0.1f);
        health.InflictDamage(PawnBodyPartIndex.Torso, syndromes[0].CurrentSeverity * 10f);
        Assert.True(health.GetOverallHealthFraction() < 1.0f);
    }

    [Fact]
    public void CreatureRenderProjector_ProjectBeasts_All6MorphologiesRegistered()
    {
        foreach (DfBeastMorphology m in Enum.GetValues<DfBeastMorphology>())
        {
            var species = DfBeastSimulationEngine.GetSpeciesId(m);
            Assert.True(CreatureSpeciesCatalog.TryGetRecord(species, out var rec), $"Missing catalog record for {species}.");
            Assert.Equal(species, rec.SpeciesId);
        }

        Span<DfBeastInstance> beasts = stackalloc DfBeastInstance[2];
        beasts[0] = DfBeastSimulationEngine.SpawnBeast(901, 11u, new Vector3(1, 2, 3), 2);
        beasts[1] = DfBeastSimulationEngine.SpawnBeast(902, 22u, new Vector3(4, 5, 6), 3);

        Span<PawnRenderState> pawns = stackalloc PawnRenderState[4];
        CreatureRenderProjector.ProjectBeasts(beasts, pawns, startIndex: 2, out int written);
        Assert.Equal(2, written);
        Assert.Equal(901u, pawns[2].EntityId);
        Assert.Equal(902u, pawns[3].EntityId);
        Assert.True(pawns[2].Scale.X >= 1.2f);
    }
}
