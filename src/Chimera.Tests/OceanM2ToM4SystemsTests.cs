using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Xunit;

namespace Chimera.Tests;

public class OceanM2ToM4SystemsTests
{
    [Fact]
    public void HydrothermalVentEngine_AccumulatesSulfideOre_AndWarmsLocalWater()
    {
        var vents = new HydrothermalVentEngine();
        var origin = new Vector3(120f, 56f, -80f);
        vents.SpawnDefaultVents(origin, 56f, 0x3249654F4F44954UL);

        Assert.True(vents.VentCount >= 4);
        for (ulong t = 0; t < 180; t++)
        {
            vents.StepMicroTick(t);
        }

        ref readonly var v0 = ref vents.Vents[0];
        Assert.True(v0.AccumulatedSulfideOreKg > 0.05f, "Vent should precipitate sulfide ore over time.");

        float nearWarmth = vents.SampleThermalWarmthKelvin(v0.BasePosition + new Vector3(0.5f, 2.0f, 0.5f));
        float farWarmth = vents.SampleThermalWarmthKelvin(v0.BasePosition + new Vector3(60f, 2.0f, 60f));
        Assert.True(nearWarmth > 10.0f, $"Expected significant thermal plume warmth near vent, got {nearWarmth}");
        Assert.True(farWarmth < 0.01f, $"Expected negligible warmth 85m away, got {farWarmth}");
    }

    [Fact]
    public void BoidSchoolEngine_Steps128BoidsWithZeroSteadyStateAllocation()
    {
        var boids = new BoidSchoolEngine(192);
        var center = new Vector3(200f, 56f, 200f);
        boids.SpawnSchool(center, 56f, 42UL, 128);
        Assert.Equal(128, boids.BoidCount);

        var hero = new Vector3(205f, 44f, 205f);
        boids.StepMicroTick(0, center, hero, 56f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 1; t <= 120; t++)
        {
            boids.StepMicroTick(t, center, hero, 56f);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.True(boids.Boids[0].Position.Y < 56f, "Boids should remain submerged below sea level.");
    }

    [Fact]
    public void BioScannerCodexEngine_DiscoversNearestCreature_AndPopulatesRigTelemetry()
    {
        var codex = new BestiaryLoreLensEngine();
        var creatures = new MarineCreatureRenderState[]
        {
            new()
            {
                EntityId = 1,
                SpeciesId = CreatureSpeciesId.ReefMantaRay,
                Position = new Vector3(10f, 40f, 10f),
                DepthMeters = 16f,
                Scale = 1f
            },
            new()
            {
                EntityId = 2,
                SpeciesId = CreatureSpeciesId.AbyssalAngler,
                Position = new Vector3(80f, 10f, 80f),
                DepthMeters = 46f,
                Scale = 1f
            }
        };

        bool found = codex.TryScanNearest(new Vector3(12f, 40f, 11f), creatures, 50f, out var entry, out bool newlyDiscovered);
        Assert.True(found);
        Assert.True(newlyDiscovered);
        Assert.Equal(CreatureSpeciesId.ReefMantaRay, entry.SpeciesId);
        Assert.True(entry.BoneCount > 0);
        Assert.True(entry.TendonCount > 0);
        Assert.True(entry.SeverPointCount > 0);
        Assert.Equal(1, codex.DiscoveredCount);

        // Rescanning same species updates entry without incrementing discovery count
        bool foundAgain = codex.TryScanNearest(new Vector3(12f, 40f, 11f), creatures, 50f, out _, out bool newlyAgain);
        Assert.True(foundAgain);
        Assert.False(newlyAgain);
        Assert.Equal(1, codex.DiscoveredCount);
    }

    [Fact]
    public void HydrothermalVentEngine_TryHarvestNearestVent_ExtractsPrecipitatedOre()
    {
        var vents = new HydrothermalVentEngine();
        var origin = new Vector3(50f, 56f, 50f);
        vents.SpawnDefaultVents(origin, 56f, 99UL);
        for (ulong t = 0; t < 180; t++) vents.StepMicroTick(t);

        var v0Pos = vents.Vents[0].BasePosition;
        bool harvested = vents.TryHarvestNearestVent(v0Pos + new Vector3(1f, 1f, 1f), 10f, out var mat, out float kg);
        Assert.True(harvested);
        Assert.NotEqual(MaterialId.None, mat);
        Assert.True(kg > 0.05f);
        Assert.Equal(0f, vents.Vents[0].AccumulatedSulfideOreKg);
    }

    [Fact]
    public void BioScannerCodexEngine_TryEvaluateSeverYield_SeversWhenShearExceedsThreshold()
    {
        bool severed = BestiaryLoreLensEngine.TryEvaluateSeverYield(
            CreatureSpeciesId.ReefMantaRay,
            0,
            50000f,
            out string partName,
            out float massKg);
        Assert.True(severed);
        Assert.False(string.IsNullOrWhiteSpace(partName));
        Assert.True(massKg > 0f);
    }

    [Fact]
    public void FlyingPhotographerEngine_NeverEntersSolidObstacle()
    {
        var cam = new FlyingPhotographerEngine();
        var target = new Vector3(10f, 10f, 10f);
        cam.ResetAt(new Vector3(15f, 11f, 15f));

        // Solid wall box around x in [12, 14]
        static bool IsSolidWall(Vector3 p) => p.X >= 12f && p.X <= 14f && p.Y <= 15f;

        for (int i = 0; i < 60; i++)
        {
            cam.StepMicroTick(target, 4f, 1.5f, IsSolidWall);
            Assert.False(IsSolidWall(cam.Position), $"Camera clipped into solid wall at {cam.Position}");
        }
    }
}
