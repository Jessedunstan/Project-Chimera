using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests;

public class SporeBioluminescenceEngineTests
{
    [Fact]
    public void StructPacking_SporeEmitterNode_MustBeBlittableAndExpectedSize()
    {
        int emitterSize = Marshal.SizeOf<SporeEmitterNode>();
        int sampleSize = Marshal.SizeOf<CavernLightGradientSample>();

        // Assert 4-byte packed memory invariants
        Assert.Equal(56, emitterSize);
        Assert.Equal(32, sampleSize);
    }

    [Fact]
    public void ZeroAllocation_Across1000Ticks_MustHaveZeroGcDelta()
    {
        Span<SporeEmitterNode> emitters = stackalloc SporeEmitterNode[4];
        emitters[0] = SporeBioluminescenceEngine.CreateEmitter(1, new Vector3(0, 0, 0), DfSubterraneanFloraType.PlumpHelmet);
        emitters[1] = SporeBioluminescenceEngine.CreateEmitter(2, new Vector3(2, 0, 0), DfSubterraneanFloraType.TowerCap);
        emitters[2] = SporeBioluminescenceEngine.CreateEmitter(3, new Vector3(0, 0, 2), DfSubterraneanFloraType.CaveWheat);
        emitters[3] = SporeBioluminescenceEngine.CreateEmitter(4, new Vector3(2, 0, 2), DfSubterraneanFloraType.NetherCap);

        var queryPos = new Vector3(1.0f, 0.5f, 1.0f);

        // Warm up JIT
        for (int i = 0; i < 10; i++)
        {
            for (int e = 0; e < emitters.Length; e++)
            {
                SporeBioluminescenceEngine.StepEmitterMicroTick(ref emitters[e], (ulong)i, 0.85f);
            }
            _ = SporeBioluminescenceEngine.SampleCavernLightingGradient(emitters, in queryPos);
        }

        // Measure steady-state heap allocations
        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 1000; tick++)
        {
            ulong tickIndex = (ulong)tick;
            for (int e = 0; e < emitters.Length; e++)
            {
                SporeBioluminescenceEngine.StepEmitterMicroTick(ref emitters[e], tickIndex, 0.88f);
            }
            var sample = SporeBioluminescenceEngine.SampleCavernLightingGradient(emitters, in queryPos);
            Assert.True(sample.TotalIlluminanceLux > 0.0f);
        }

        long afterBytes = GC.GetAllocatedBytesForCurrentThread();
        long delta = afterBytes - beforeBytes;

        Assert.Equal(0L, delta);
    }

    [Fact]
    public void HumidityThreshold_Below40Percent_MustSuppressLuminescence()
    {
        var emitter = SporeBioluminescenceEngine.CreateEmitter(1, Vector3.Zero, DfSubterraneanFloraType.PlumpHelmet, growthStage: 2, humidityRatio: 0.35f);
        SporeBioluminescenceEngine.StepEmitterMicroTick(ref emitter, 100, 0.35f);

        var queryPos = new Vector3(0.5f, 0, 0);
        float luxAt35Percent = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, in queryPos);

        Assert.Equal(0, emitter.IsActive);
        Assert.Equal(0.0f, luxAt35Percent);

        // Scale humidity above threshold (85% RH)
        SporeBioluminescenceEngine.StepEmitterMicroTick(ref emitter, 101, 0.85f);
        float luxAt85Percent = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, in queryPos);

        Assert.Equal(1, emitter.IsActive);
        Assert.True(luxAt85Percent > 1.0f);
    }

    [Fact]
    public void DistanceFalloff_BeerLambertDecay_MustBeMonotonicallyDecreasing()
    {
        var emitter = SporeBioluminescenceEngine.CreateEmitter(10, Vector3.Zero, DfSubterraneanFloraType.TowerCap, growthStage: 2, humidityRatio: 0.90f);

        float lux05 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, new Vector3(0.5f, 0, 0));
        float lux10 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, new Vector3(1.0f, 0, 0));
        float lux25 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, new Vector3(2.5f, 0, 0));
        float lux50 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, new Vector3(5.0f, 0, 0));
        float luxOutside = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitter, new Vector3(15.0f, 0, 0));

        Assert.True(lux05 > lux10);
        Assert.True(lux10 > lux25);
        Assert.True(lux25 > lux50);
        Assert.Equal(0.0f, luxOutside);
    }

    [Fact]
    public void SpeciesChromaticity_PlumpHelmetAndTowerCap_EmitAuthenticSpectra()
    {
        var plump = SporeBioluminescenceEngine.CreateEmitter(1, Vector3.Zero, DfSubterraneanFloraType.PlumpHelmet);
        var tower = SporeBioluminescenceEngine.CreateEmitter(2, Vector3.Zero, DfSubterraneanFloraType.TowerCap);
        var nether = SporeBioluminescenceEngine.CreateEmitter(3, Vector3.Zero, DfSubterraneanFloraType.NetherCap);

        // Plump Helmet: Deep teal-cyan (Blue > Red, Green > Red)
        Assert.True(plump.LightColorRgb.Z > plump.LightColorRgb.X);
        Assert.True(plump.LightColorRgb.Y > plump.LightColorRgb.X);

        // Tower Cap: Pale spectral ghost-green (Green dominates)
        Assert.True(tower.LightColorRgb.Y > tower.LightColorRgb.X);
        Assert.True(tower.LightColorRgb.Y > tower.LightColorRgb.Z);

        // Nether Cap: Radiant azure-blue (Blue dominates)
        Assert.True(nether.LightColorRgb.Z > nether.LightColorRgb.X);
        Assert.True(nether.LightColorRgb.Z > nether.LightColorRgb.Y);
    }

    [Fact]
    public void CompositeCavernGradient_MultipleEmitters_AccumulatesAccurately()
    {
        Span<SporeEmitterNode> emitters = stackalloc SporeEmitterNode[2];
        emitters[0] = SporeBioluminescenceEngine.CreateEmitter(1, new Vector3(0, 0, 0), DfSubterraneanFloraType.PlumpHelmet, growthStage: 2, humidityRatio: 0.90f);
        emitters[1] = SporeBioluminescenceEngine.CreateEmitter(2, new Vector3(4, 0, 0), DfSubterraneanFloraType.CaveWheat, growthStage: 2, humidityRatio: 0.90f);

        var queryPos = new Vector3(2, 0, 0);

        float lux0 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitters[0], in queryPos);
        float lux1 = SporeBioluminescenceEngine.CalculateEffectiveIlluminanceAtPoint(in emitters[1], in queryPos);

        var sample = SporeBioluminescenceEngine.SampleCavernLightingGradient(emitters, in queryPos);

        Assert.True(lux0 > 0.0f);
        Assert.True(lux1 > 0.0f);
        Assert.Equal(lux0 + lux1, sample.TotalIlluminanceLux, 4);
        Assert.True(sample.SporeCloudAerosolDensity > 0.0f);
    }

    [Fact]
    public void DualContourMesher_Carved1x1x1CavernFlora_EmitsCrispVisibleTriangles()
    {
        var world = new VoxelWorld();
        var chunk = world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));

        // Isolated 1x1x1 mushrooms in pure air (zero floor triangles!)
        chunk.SetVoxel(6, 4, 6, Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus, 290, bioluminescence: 235));
        chunk.SetVoxel(8, 4, 8, Voxel.CreateSolid(MaterialId.FloraSporeCap, 290, bioluminescence: 245));
        chunk.SetVoxel(10, 4, 10, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 290, bioluminescence: 80));

        var mesher = new DualContourMesher();
        var mesh = new ChunkMeshData();
        mesher.GenerateMesh(chunk, mesh, world);

        // Each isolated 1x1x1 flora voxel has 6 faces * 2 triangles * 3 indices = 36 indices -> 108 total
        Assert.Equal(108, mesh.IndexCount);
        int bioVerts = 0;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            if (mesh.Colors[i].W > 0.25f) bioVerts++;
        }
        Assert.True(bioVerts >= 24, $"All 3 isolated flora voxels must preserve bioluminescence vertex alpha (got {bioVerts}).");
    }

    [Fact]
    public void ScanActiveWorldEmitters_TestSeed3249654f4f44954_ZeroGcAndCavern3GlowsAt15PercentRh()
    {
        const ulong seed = 0x03249654F4F44954UL;
        var world = new VoxelWorld();
        var cavernGen = new DfCavernStratigraphyGenerator(seed);

        // Real Cavern 3 depth band: world Y = -68..-44 -> chunk Y = -5..-3
        var minC = new ChunkCoord(-1, -5, -1);
        var maxC = new ChunkCoord(1, -3, 1);
        for (int cy = minC.Y; cy <= maxC.Y; cy++)
            for (int cz = minC.Z; cz <= maxC.Z; cz++)
                for (int cx = minC.X; cx <= maxC.X; cx++)
                {
                    var ch = world.GetOrCreateChunk(new ChunkCoord(cx, cy, cz));
                    for (int y = 0; y < 16; y++)
                        for (int z = 0; z < 16; z++)
                            for (int x = 0; x < 16; x++)
                                ch.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockBasalt));
                }

        CavernRegionCarver.CarveRegion(world, cavernGen, minC, maxC);

        // Locate a real CavernRegionCarver-generated Cavern 3 flora voxel (zero synthetic SetVoxel cheat!)
        Vector3 foundFloraCenter = Vector3.Zero;
        bool found = false;
        for (int cy = minC.Y; cy <= maxC.Y && !found; cy++)
            for (int cz = minC.Z; cz <= maxC.Z && !found; cz++)
                for (int cx = minC.X; cx <= maxC.X && !found; cx++)
                {
                    if (!world.TryGetChunk(new ChunkCoord(cx, cy, cz), out var ch)) continue;
                    for (int y = 0; y < 16 && !found; y++)
                        for (int z = 0; z < 16 && !found; z++)
                            for (int x = 0; x < 16 && !found; x++)
                            {
                                var v = ch.GetVoxel(x, y, z);
                                if (v.IsSolid && (v.Material == MaterialId.FloraBioluminescentFungus || v.Material == MaterialId.FloraSporeCap))
                                {
                                    foundFloraCenter = new Vector3((cx << 4) + x + 0.5f, (cy << 4) + y + 0.5f, (cz << 4) + z + 0.5f);
                                    found = true;
                                }
                            }
                }

        Assert.True(found, "CavernRegionCarver must deterministically generate real Cavern 3 bioluminescent flora on TEST SEED 3249654f4f44954.");

        Span<SporeEmitterNode> buffer = stackalloc SporeEmitterNode[16];
        int count = SporeBioluminescenceEngine.ScanActiveWorldEmitters(world, in foundFloraCenter, 10.0f, buffer, ambientHumidityRatio: 0.15f, microTickIndex: 1);
        Assert.True(count >= 1, "World scanner must discover real carved Cavern 3 flora voxels.");

        var sample = SporeBioluminescenceEngine.SampleCavernLightingGradient(buffer.Slice(0, count), in foundFloraCenter);
        Assert.True(sample.TotalIlluminanceLux > 0.0f, "Cavern 3 extremophile flora must glow at 15% RH.");

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 100; t++)
        {
            _ = SporeBioluminescenceEngine.ScanActiveWorldEmitters(world, in foundFloraCenter, 10.0f, buffer, ambientHumidityRatio: 0.15f, microTickIndex: (ulong)t);
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }
}
