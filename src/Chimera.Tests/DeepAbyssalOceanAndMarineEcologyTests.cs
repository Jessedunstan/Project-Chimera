using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Physics;
using Chimera.Core.WorldGen.MacroGeometry;
using Xunit;

namespace Chimera.Tests;

public class DeepAbyssalOceanAndMarineEcologyTests
{
    [Fact]
    public void SeaLevelIsUnified_AndAbyssalTrenchSplineReachesNegativeDepths()
    {
        Assert.Equal(56.0f, MacroGeometryVolumeGenerator.SeaLevelElevation);

        var noise = new ContinentalNoiseEngine(1337UL);
        bool foundAbyssalSample = false;
        float minElev = float.MaxValue;
        for (int z = -4000; z <= 4000; z += 250)
        {
            for (int x = -4000; x <= 4000; x += 250)
            {
                float elev = noise.SampleTerrainAt(x, z).SurfaceElevation;
                if (elev < minElev) minElev = elev;
                if (elev < 0.0f) foundAbyssalSample = true;
            }
        }

        Assert.True(foundAbyssalSample, $"Expected deep abyssal ocean basin below Y=0m, min sampled={minElev}");
        Assert.True(minElev < -40.0f, $"Expected trench >96m deep below sea level 56m, got minElev={minElev}");
    }

    [Fact]
    public void BeerLambertUnderwaterLight_AttenuatesRedFirstAndDarkensIntoAbyss()
    {
        var shallow = ContinentalNoiseEngine.EvaluateBeerLambertUnderwaterLight(2.0f, 0.06f);
        var mid = ContinentalNoiseEngine.EvaluateBeerLambertUnderwaterLight(25.0f, 0.06f);
        var abyss = ContinentalNoiseEngine.EvaluateBeerLambertUnderwaterLight(200.0f, 0.06f);

        Assert.True(mid.X < mid.Y && mid.Y < mid.Z, $"Expected R < G < B at 25m, got {mid}");
        Assert.True(mid.Z < shallow.Z);
        Assert.True(abyss.X < 0.001f && abyss.Y < 0.001f && abyss.Z < 0.001f, $"Expected pitch-dark abyss at 200m, got {abyss}");
    }

    [Fact]
    public void HydrostaticCrushPressure_TriggersBarotraumaBeyondCrushTolerance()
    {
        float p150 = FluidSubmersionState.ComputeHydrostaticPressureMPa(150.0f);
        Assert.InRange(p150, 1.55f, 1.66f); // ~1.61 MPa at 150m

        var state = FluidSubmersionState.CreateDefault();
        var shallowBody = new KinematicBodyState(new Vector3(0f, 46f, 0f), new Vector3(0.35f, 0.9f, 0.35f))
        {
            Flags = KinematicCollisionFlags.InFluid | KinematicCollisionFlags.HeadSubmerged
        };
        state.StepWithDepth(in shallowBody, seaLevelY: 56.0f, crushToleranceMPa: 1.2f);
        Assert.False(state.IsUnderCrushPressure);
        Assert.Equal(0f, state.DrainBarotraumaDamage());

        var abyssBody = new KinematicBodyState(new Vector3(0f, -120f, 0f), new Vector3(0.35f, 0.9f, 0.35f))
        {
            Flags = KinematicCollisionFlags.InFluid | KinematicCollisionFlags.HeadSubmerged
        };
        for (int i = 0; i < 60; i++)
        {
            state.StepWithDepth(in abyssBody, seaLevelY: 56.0f, crushToleranceMPa: 1.2f);
        }
        Assert.True(state.IsUnderCrushPressure);
        Assert.True(state.HydrostaticPressureMPa > 1.8f);
        Assert.True(state.DrainBarotraumaDamage() > 5.0f);
    }

    [Fact]
    public void MarineEcologyEngine_SpawnsAll4Strata_RespondsToSliders_AndRunsZeroAlloc()
    {
        var eco = new MarineEcologyEngine(32);
        eco.SpawnDefaultMarineEcosystem(new Vector3(120f, 56f, -80f), seaLevelY: 56.0f, seed: 1337UL);
        Assert.True(eco.CreatureCount >= 14);

        var bufA = new MarineCreatureRenderState[16];
        var bufB = new MarineCreatureRenderState[16];

        eco.StepMicroTick(100UL, 56.0f, allometricScaleSlider: 1.0f, bioluminescenceSlider: 1.5f);
        eco.ProjectRenderStates(bufA, 56.0f, 1.0f, 1.5f, out int nA);

        eco.StepMicroTick(101UL, 56.0f, allometricScaleSlider: 2.5f, bioluminescenceSlider: 3.0f);
        eco.ProjectRenderStates(bufB, 56.0f, 2.5f, 3.0f, out int nB);

        Assert.Equal(nA, nB);
        bool sawRay = false, sawAngler = false, sawLeviathan = false, sawCrab = false;
        for (int i = 0; i < nA; i++)
        {
            switch (bufA[i].SpeciesId)
            {
                case CreatureSpeciesId.ReefMantaRay: sawRay = true; break;
                case CreatureSpeciesId.AbyssalAngler: sawAngler = true; break;
                case CreatureSpeciesId.AbyssalLeviathan: sawLeviathan = true; break;
                case CreatureSpeciesId.ArmoredTrenchCrab: sawCrab = true; break;
            }
            Assert.Equal(2.5f, bufB[i].Scale);
            Assert.True(bufB[i].BioluminescenceIntensity > bufA[i].BioluminescenceIntensity * 1.2f);
        }
        Assert.True(sawRay && sawAngler && sawLeviathan && sawCrab);

        // Warm JIT then assert 0-byte steady-state GC allocation
        _ = eco.CreatureCount;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 300; t++)
        {
            eco.StepMicroTick((ulong)(200 + t), 56.0f, 1.5f, 2.0f);
            eco.ProjectRenderStates(bufA, 56.0f, 1.5f, 2.0f, out _);
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, alloc);
    }
}
