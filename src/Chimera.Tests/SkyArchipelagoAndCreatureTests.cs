using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class SkyArchipelagoAndCreatureTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;

    [Fact]
    public void VoxelWorld_GenerateSingleChunk_CreatesFloatingMalachorVIslandsWithVineRootsAndSoilCrowns()
    {
        var world = new VoxelWorld();
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var cavern = new DfCavernStratigraphyGenerator(TestSeed);

        int malachorCount = 0;
        int soilCount = 0;
        int vineCount = 0;

        for (int cx = -2; cx <= 2; cx++)
        {
            for (int cz = -2; cz <= 2; cz++)
            {
                for (int cy = 8; cy <= 12; cy++)
                {
                    var chunk = world.GenerateSingleChunk(strat, cavern, new ChunkCoord(cx, cy, cz));
                    for (int z = 0; z < VoxelChunk.SizeZ; z++)
                    {
                        for (int y = 0; y < VoxelChunk.SizeY; y++)
                        {
                            for (int x = 0; x < VoxelChunk.SizeX; x++)
                            {
                                MaterialId mat = chunk.GetVoxel(x, y, z).Material;
                                if (mat == MaterialId.ShatteredSpireStone) malachorCount++;
                                else if (mat == MaterialId.SoilLoam) soilCount++;
                                else if (mat == MaterialId.FloraVine) vineCount++;
                            }
                        }
                    }
                }
            }
        }

        Assert.True(malachorCount > 100, $"Expected >100 MalachorV voxels in sky archipelago, got {malachorCount}.");
        Assert.True(soilCount > 50, $"Expected SoilLoam crowns on floating islands, got {soilCount}.");
        Assert.True(vineCount > 10, $"Expected hanging FloraVine roots beneath floating islands, got {vineCount}.");
    }

    [Fact]
    public void VoxelWorld_GenerateSingleChunk_DeepUndergroundHasOnlySmallMalachorVTraceBits()
    {
        var world = new VoxelWorld();
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var cavern = new DfCavernStratigraphyGenerator(TestSeed);

        int traceCount = 0;
        int totalVoxels = 0;

        for (int cx = 0; cx <= 3; cx++)
        {
            for (int cz = 0; cz <= 3; cz++)
            {
                var chunk = world.GenerateSingleChunk(strat, cavern, new ChunkCoord(cx, 0, cz));
                for (int z = 0; z < VoxelChunk.SizeZ; z++)
                {
                    for (int y = 0; y < VoxelChunk.SizeY; y++)
                    {
                        for (int x = 0; x < VoxelChunk.SizeX; x++)
                        {
                            totalVoxels++;
                            if (chunk.GetVoxel(x, y, z).Material == MaterialId.ShatteredSpireStone)
                            {
                                traceCount++;
                            }
                        }
                    }
                }
            }
        }

        Assert.True(traceCount > 0, "Expected at least a few deep underground MalachorV trace bits.");
        Assert.True(traceCount < totalVoxels / 100, $"Deep underground MalachorV should only be sparse small bits, got {traceCount}/{totalVoxels}.");
    }

    [Fact]
    public void SkyCreatureEcology_MountAndExpandNomadDeck_LowersEquilibriumAltitudeAndZeroAlloc()
    {
        Assert.True(Marshal.SizeOf<SkyCreatureState>() <= 64, "SkyCreatureState should remain compact unmanaged struct.");

        var engine = new SkyCreatureEcologyEngine(16);
        int mantaId = engine.SpawnCreature(SkyCreatureKind.SoarManta, new Vector3(12f, 155f, 12f), 0.25f);
        int leviathanId = engine.SpawnCreature(SkyCreatureKind.SkyLeviathan, new Vector3(48f, 165f, 32f), 1.1f);

        Assert.Equal(2, engine.CreatureCount);
        Assert.True(engine.TryMountRider(mantaId, true));
        Assert.Equal((byte)1, engine.Creatures[mantaId].IsRiderMounted);

        float initialEqAlt = engine.Creatures[leviathanId].TargetCruiseAltitudeM;
        Assert.True(engine.TryExpandNomadDeck(leviathanId, 3500f));
        float loadedEqAlt = engine.Creatures[leviathanId].TargetCruiseAltitudeM;
        Assert.True(loadedEqAlt < initialEqAlt,
            $"Expanding nomad deck payload should lower equilibrium altitude ({loadedEqAlt:F2}m < {initialEqAlt:F2}m).");

        // Warmup
        for (ulong t = 0; t < 60; t++)
        {
            engine.StepMicroTick(t, 0.5f, 0.2f);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 60; t < 1260; t++)
        {
            engine.StepMicroTick(t, 0.25f, 0.1f);
        }
        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, afterAlloc - beforeAlloc);
        Assert.True(float.IsFinite(engine.Creatures[leviathanId].Position.Y));
        Assert.True(engine.Creatures[mantaId].Position.Y > 100f);
    }
}
