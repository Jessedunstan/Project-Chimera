using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests.Behaviour;

/// <summary>
/// Runtime test for the smooth terrain snow line. It replaces the source-text check
/// "DualContourMesher.cs contains AlpineSurfaceClimate.FrostIndex01" of ContractsAndArchitectureTests.
/// The same summit geometry is meshed under three climates: if the mesher used a fixed altitude, the frost would not change.
/// </summary>
public sealed class SurfaceFrostBehaviourTests
{
    private const string TestSeed = "3249654f4f44954";

    private static (int ChunkX, int ChunkY, int ChunkZ) FindSeedSummit(GeologicalStratigraphyGenerator strata)
    {
        ulong seed = WorldConfig.HashSeed(TestSeed);
        int bestX = 0, bestZ = 0, bestY = int.MinValue;
        for (int z = -2048; z <= 2048; z += 64)
        {
            for (int x = -2048; x <= 2048; x += 64)
            {
                int y = strata.GetSurfaceElevation(x, z);
                // Pick a temperate-latitude peak (90..125m, temp > 0) so normal climate frosts only the crest and frozen frosts lower slopes
                if (y >= 90 && y <= 125 && Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleTemperature(seed, x, z) > 0.0f && y > bestY)
                {
                    bestY = y; bestX = x; bestZ = z;
                }
            }
        }
        return (bestX >> 4, bestY >> 4, bestZ >> 4);
    }

    private static int CountFrostedVertices(AlpineClimateSettings climate)
    {
        ulong seed = WorldConfig.HashSeed(TestSeed);
        var strata = new GeologicalStratigraphyGenerator(seed);
        var caverns = new DfCavernStratigraphyGenerator(seed);
        var (scx, scy, scz) = FindSeedSummit(strata);
        var world = new VoxelWorld();
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int cy = scy - 2; cy <= scy + 1; cy++)
                {
                    world.GenerateSingleChunk(strata, caverns, new ChunkCoord(scx + dx, cy, scz + dz));
                }
            }
        }

        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(new DualContourMesher(strata, climate), meshes);

        int frosted = 0;
        foreach (ChunkMeshData mesh in meshes)
        {
            ReadOnlySpan<System.Numerics.Vector2> uv2 = mesh.UV2sSpan;
            for (int i = 0; i < uv2.Length; i++)
            {
                // UV2.X carries the frost index as a negative value in [-1, 0).
                if (uv2[i].X < 0f)
                {
                    Assert.True(uv2[i].X >= -1f, $"frost index {uv2[i].X} is out of range");
                    frosted++;
                }
            }
        }
        return frosted;
    }

    private static AlpineClimateSettings WithSeaLevelTemperature(in AlpineClimateSettings d, float seaLevelMeanK)
    {
        static float Deg(float cos) => MathF.Acos(cos) * (180f / MathF.PI);
        return new AlpineClimateSettings(seaLevelMeanK, d.TemperatureAmplitudeK, d.AltitudeExaggeration,
            d.FrostOnsetAboveFreezingK, d.DeepFrostBelowFreezingK, Deg(d.SnowHoldSlopeCos), Deg(d.SnowShedSlopeCos));
    }

    [Fact]
    public void DualContourMesher_SummitFrost_FollowsTheCoreClimateTemperature_NotAFixedAltitude()
    {
        AlpineClimateSettings normal = AlpineClimateSettings.Default;
        // 120 K warmer or colder at sea level moves the freezing line far above or far below even a 384 m summit.
        AlpineClimateSettings hot = WithSeaLevelTemperature(normal, normal.SeaLevelMeanTemperatureK + 120f);
        AlpineClimateSettings frozen = WithSeaLevelTemperature(normal, normal.SeaLevelMeanTemperatureK - 120f);

        int frostedNormal = CountFrostedVertices(normal);
        int frostedHot = CountFrostedVertices(hot);
        int frostedFrozen = CountFrostedVertices(frozen);

        Assert.True(frostedNormal > 0, "the default climate puts no frost on the summit of the test seed");
        Assert.Equal(0, frostedHot);
        Assert.True(frostedFrozen > frostedNormal,
            $"a colder climate must frost more of the same geometry (normal {frostedNormal}, frozen {frostedFrozen})");
    }
}
