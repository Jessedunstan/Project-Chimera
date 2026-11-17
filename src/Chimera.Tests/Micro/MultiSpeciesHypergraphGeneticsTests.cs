using System;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Staging.HypergraphGenetics;
using Xunit;

namespace Chimera.Tests.Micro;

public class MultiSpeciesHypergraphGeneticsTests
{
    [Fact]
    public void MultiSpeciesGenome_MustBeUnmanagedAndExactStructSize64()
    {
        Assert.Equal(64, Marshal.SizeOf<MultiSpeciesGenome>());
        Assert.Equal(64, Marshal.SizeOf<PleiotropicCouplingTensor>());
    }

    [Theory]
    [InlineData(SpeciesArchetype.Dwarf)]
    [InlineData(SpeciesArchetype.Troglodyte)]
    [InlineData(SpeciesArchetype.SubterraneanLizard)]
    [InlineData(SpeciesArchetype.Human)]
    [InlineData(SpeciesArchetype.Elf)]
    public void MultiSpeciesGenome_Archetypes_InstantiateWithDistinctBiomechanicalTopologies(SpeciesArchetype species)
    {
        var genome = MultiSpeciesGenome.CreateDefault(species, 9999UL);
        Assert.Equal(species, genome.Species);
        Assert.True(genome.BoneDensity > 0.1f);
        Assert.True(genome.Stature > 0.1f);

        var tensor = PleiotropicCouplingTensor.CreateForSpecies(species);
        Assert.True(tensor.C00 > 0.0f);

        if (species == SpeciesArchetype.Troglodyte)
        {
            // Troglodyte: climbing grip coupled to bone density and lung volume
            Assert.True(genome.PrehensileGripStrength > 1.8f);
            Assert.True((genome.Morphology & MorphologicalFlags.PrehensileClimbingDigits) != 0);
            Assert.True(tensor.GripToBoneDensity > 0.8f);
            Assert.True(tensor.OcularToEcholocation < -0.8f);
        }
        else if (species == SpeciesArchetype.SubterraneanLizard)
        {
            // Lizard: Heavy keratin armor scutes and infrared pit sensors
            Assert.True(genome.KeratinPlateThickness > 10.0f);
            Assert.True((genome.Morphology & MorphologicalFlags.SubterraneanChitinousCarapace) != 0);
            Assert.True(tensor.KeratinArmorToAgility < -0.7f);
        }
        else if (species == SpeciesArchetype.Elf)
        {
            // Elf: High optical acuity and fast twitch
            Assert.True(genome.OcularAcuity > 1.5f);
            Assert.True(genome.BoneDensity < 1.0f);
        }
    }

    [Fact]
    public void MultiSpeciesGenome_PleiotropicCoupling_GripIncreaseElasticTensionPullsBoneDensity()
    {
        var parentA = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Troglodyte, 100UL);
        var parentB = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Troglodyte, 200UL);

        // Child with high climbing grip pulls bone density upward via tensor
        parentA.PrehensileGripStrength = 2.8f;
        parentB.PrehensileGripStrength = 2.9f;

        var child = MultiSpeciesGenome.Recombine(parentA, parentB, 42UL);

        Assert.True(child.PrehensileGripStrength > 2.0f);
        Assert.True(child.BoneDensity > 1.2f, $"Expected BoneDensity > 1.2f due to pleiotropic grip coupling, but was {child.BoneDensity}");
    }

    [Fact]
    public void EnvironmentalRadiation_AcceleratesMeiosisMutationVariance()
    {
        var parentA = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Dwarf, 111UL);
        var parentB = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Dwarf, 222UL);

        // Control: 0 radiation
        float varianceZeroRad = 0.0f;
        float varianceHighRad = 0.0f;
        const int samples = 50;

        for (int i = 0; i < samples; i++)
        {
            var childNoRad = MultiSpeciesGenome.Recombine(parentA, parentB, (ulong)(1000 + i), ambientRadiationGray: 0.0f);
            var childHighRad = MultiSpeciesGenome.Recombine(parentA, parentB, (ulong)(1000 + i), ambientRadiationGray: 5.0f);

            varianceZeroRad += MathF.Abs(childNoRad.Stature - parentA.Stature);
            varianceHighRad += MathF.Abs(childHighRad.Stature - parentA.Stature);
        }

        Assert.True(varianceHighRad > varianceZeroRad * 1.5f,
            $"High radiation variance ({varianceHighRad}) must substantially exceed zero radiation variance ({varianceZeroRad})");
    }

    [Fact]
    public void MorphologicalBifurcations_HoxPhaseTransitions_TriggerDiscreteFlags()
    {
        var g = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Human, 500UL);
        Assert.Equal(MorphologicalFlags.None, g.Morphology);

        // 1. Drop ocular acuity below bifurcation threshold (0.20)
        g.OcularAcuity = 0.12f;
        MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref g);
        Assert.True((g.Morphology & MorphologicalFlags.AtrophiedBlindOcularPits) != 0);

        // 2. Increase grip strength above 1.80
        g.PrehensileGripStrength = 2.0f;
        MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref g);
        Assert.True((g.Morphology & MorphologicalFlags.PrehensileClimbingDigits) != 0);

        // 3. Supernumerary joints when grip > 2.20 and stature > 1.15
        g.PrehensileGripStrength = 2.4f;
        g.Stature = 1.30f;
        MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref g);
        Assert.True((g.Morphology & MorphologicalFlags.SupernumeraryJointSegments) != 0);

        // 4. Heavy radiation dose triggers Radioresistant Guanine Glands
        g.AccumulatedRadiationDose = 25.0f;
        MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref g);
        Assert.True((g.Morphology & MorphologicalFlags.RadioresistantGuanineGlands) != 0);
    }

    [Fact]
    public void CavernGeneticDriftSimulator_RunsDeterministicGenerations_WithZeroAllocations()
    {
        var sim = CavernGeneticDriftSimulator.Create(
            SpeciesArchetype.Troglodyte,
            initialCount: 32,
            seed: 7777UL,
            ambientRadiation: 1.5f,
            mutagenicSilt: 0.5f,
            ambientTempK: 265.0f);

        Assert.Equal(32, sim.CurrentPopulationCount);

        // Warm up JIT
        sim.StepGeneration();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int gen = 0; gen < 20; gen++)
        {
            sim.StepGeneration();
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long delta = afterAlloc - beforeAlloc;

        Assert.Equal(0, delta);
    }

    [Fact]
    public void CavernGeneticDriftSimulator_IsolatedPopulation_DivergesOrganically()
    {
        // Simulate an isolated population under severe cold and high vertical climbing pressure
        var sim = CavernGeneticDriftSimulator.Create(
            SpeciesArchetype.Dwarf,
            initialCount: 48,
            seed: 8888UL,
            ambientRadiation: 0.1f,
            mutagenicSilt: 0.2f,
            ambientTempK: 250.0f); // Sub-zero subterranean cavern

        sim.ComputePopulationAverages(
            out float initBone,
            out float initOcular,
            out float initGrip,
            out float initSensory,
            out _, out _);

        for (int gen = 0; gen < 30; gen++)
        {
            sim.StepGeneration();
        }

        sim.ComputePopulationAverages(
            out float endBone,
            out float endOcular,
            out float endGrip,
            out float endSensory,
            out int blindCount,
            out int clawCount);

        // Natural selection favors climbing grip and metabolic efficiency in this cavern
        Assert.True(endGrip > initGrip * 0.95f);
        Assert.True(sim.SimulationTick == 30);
    }

    [Fact]
    public void MultiSpeciesSensoryPerceptionEngine_Troglodyte_SensesSeismicVibrationsInTotalDarkness()
    {
        var troglodyte = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Troglodyte, 101UL);
        var world = new VoxelWorld();

        Vector3 observerPos = new Vector3(0, 10, 0);
        Vector3 observerForward = new Vector3(0, 0, 1);
        Vector3 targetPos = new Vector3(0, 10, 6); // 6m away

        // In pitch black cavern (ambientLight = 0.0f)
        var reading = MultiSpeciesSensoryPerceptionEngine.EvaluatePerception(
            world,
            troglodyte,
            observerPos,
            observerForward,
            targetPos,
            targetLoudnessPa: 8.0f,
            targetTemperatureK: 310.0f,
            ambientLightLevel: 0.0f);

        Assert.Equal(1, reading.TargetDetected);
        Assert.Equal(2, reading.DominantModality); // 2 = Seismic / Acoustic Vibration
        Assert.True(reading.SeismicVibrationStrength > 0.4f);
        Assert.Equal(0.0f, reading.VisualPerceptionStrength);
    }

    [Fact]
    public void MultiSpeciesSensoryPerceptionEngine_SubterraneanLizard_SensesInfraredPlumeInPitchBlack()
    {
        var lizard = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.SubterraneanLizard, 202UL);
        var world = new VoxelWorld();

        Vector3 observerPos = new Vector3(0, 5, 0);
        Vector3 observerForward = new Vector3(1, 0, 0);
        Vector3 warmPreyPos = new Vector3(5, 5, 0); // 5m away

        var reading = MultiSpeciesSensoryPerceptionEngine.EvaluatePerception(
            world,
            lizard,
            observerPos,
            observerForward,
            warmPreyPos,
            targetLoudnessPa: 0.01f, // Silent target
            targetTemperatureK: 320.0f, // Warm mammal / dwarf body
            ambientLightLevel: 0.0f);

        Assert.Equal(1, reading.TargetDetected);
        Assert.Equal(3, reading.DominantModality); // 3 = Infrared Thermal Pit
        Assert.True(reading.InfraredThermalStrength > 0.4f);
    }

    [Fact]
    public void MultiSpeciesSensoryPerceptionEngine_Elf_SensesViaHypertrophicAuditoryConchs()
    {
        var elf = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Elf, 303UL);
        var world = new VoxelWorld();

        Vector3 observerPos = new Vector3(0, 20, 0);
        Vector3 observerForward = new Vector3(0, 0, 1);
        Vector3 targetPos = new Vector3(0, 20, 10);

        var reading = MultiSpeciesSensoryPerceptionEngine.EvaluatePerception(
            world,
            elf,
            observerPos,
            observerForward,
            targetPos,
            targetLoudnessPa: 0.05f,
            targetTemperatureK: 295.0f,
            ambientLightLevel: 0.0f);

        Assert.Equal(1, reading.TargetDetected);
        Assert.Equal(4, reading.DominantModality); // 4 = Echolocation
        Assert.True(reading.EcholocationClarity > 0.3f);
    }

    [Fact]
    public void MultiSpeciesSensoryPerceptionEngine_MustBeZeroGcAlloc()
    {
        var troglodyte = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Troglodyte, 404UL);
        var world = new VoxelWorld();
        Vector3 observerPos = new Vector3(0, 10, 0);
        Vector3 observerForward = new Vector3(0, 0, 1);
        Vector3 targetPos = new Vector3(0, 10, 5);

        // Warmup JIT
        MultiSpeciesSensoryPerceptionEngine.EvaluatePerception(world, troglodyte, observerPos, observerForward, targetPos);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            MultiSpeciesSensoryPerceptionEngine.EvaluatePerception(world, troglodyte, observerPos, observerForward, targetPos, 5.0f, 310.0f, 0.1f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, afterAlloc - beforeAlloc);
    }

    [Fact]
    public void EvolutionaryPhenotypeCreatureAI_TroglodyteHuntsDwarfInPitchBlackCavern()
    {
        var world = new VoxelWorld();

        // Spawn a Troglodyte at (0, 10, 0) and a Dwarf at (0, 10, 6)
        var trogGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Troglodyte, 501UL);
        var dwarfGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Dwarf, 502UL);

        var troglodyte = new EvolutionaryPhenotypeCreatureAI(1001UL, trogGenome, new Vector3(0, 10, 0));
        var dwarf = new EvolutionaryPhenotypeCreatureAI(2002UL, dwarfGenome, new Vector3(0, 10, 6));

        // Troglodyte is hungry
        troglodyte.HungerRatio = 0.85f;

        var nearby = new EvolutionaryPhenotypeCreatureAI[] { dwarf };

        // Step AI tick in total darkness (ambientLight = 0.0f)
        troglodyte.StepTick(60UL, world, nearby, ambientLightLevel: 0.0f);

        // Troglodyte's vibrissal whiskers and acoustic pit organs sense dwarf footsteps/tremor
        Assert.Equal(RealizedBehaviorState.Hunting, troglodyte.State);
        Assert.Equal(2002UL, troglodyte.CurrentTargetEntityId);
        Assert.Equal(2, troglodyte.LatestSensoryReading.DominantModality); // Seismic
    }

    [Fact]
    public void EvolutionaryPhenotypeCreatureAI_SubterraneanLizard_HuntsViaThermalPitOrgans()
    {
        var world = new VoxelWorld();

        var lizardGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.SubterraneanLizard, 601UL);
        var humanGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Human, 602UL);

        var lizard = new EvolutionaryPhenotypeCreatureAI(3001UL, lizardGenome, new Vector3(0, 5, 0));
        var human = new EvolutionaryPhenotypeCreatureAI(4002UL, humanGenome, new Vector3(4, 5, 0));

        lizard.HungerRatio = 0.90f;
        var nearby = new EvolutionaryPhenotypeCreatureAI[] { human };

        // Total darkness
        lizard.StepTick(60UL, world, nearby, ambientLightLevel: 0.0f);

        // Lizard senses warm human body via facial thermal pit organs
        Assert.Equal(RealizedBehaviorState.Hunting, lizard.State);
        Assert.Equal(4002UL, lizard.CurrentTargetEntityId);
        Assert.Equal(3, lizard.LatestSensoryReading.DominantModality); // Infrared Thermal
    }

    [Fact]
    public void GroundVibrationPhysicsEngine_EmitsAcousticImpulse_FromBothAvatarsAndCreatures()
    {
        var world = new VoxelWorld();

        // 1. Heavy armored Dwarf avatar landing on solid granite
        Vector3 dwarfFoot = new Vector3(0, 10, 0);
        Vector3 dwarfVel = new Vector3(0, -6.5f, 0); // Landing impact
        bool didEmitDwarf = GroundVibrationPhysicsEngine.TryEvaluateFootstepImpulse(
            world,
            dwarfFoot,
            dwarfVel,
            entityMassKg: 85.0f,
            wasGrounded: false,
            isGrounded: true,
            entityId: 1UL,
            tickIndex: 60UL,
            out var dwarfPulse);

        Assert.True(didEmitDwarf);
        Assert.True(dwarfPulse.AmplitudePa > 15.0f, $"Dwarf landing impact must be loud, was {dwarfPulse.AmplitudePa} Pa");
        Assert.Equal(1UL, dwarfPulse.EmittingEntityId);

        // 2. Sprinting Troglodyte NPC taking stride on soil
        Vector3 trogFoot = new Vector3(5, 10, 5);
        Vector3 trogVel = new Vector3(3.2f, 0, 0); // Sprinting
        bool didEmitTrog = GroundVibrationPhysicsEngine.TryEvaluateFootstepImpulse(
            world,
            trogFoot,
            trogVel,
            entityMassKg: 55.0f,
            wasGrounded: true,
            isGrounded: true,
            entityId: 99UL,
            tickIndex: 72UL, // tick % 18 == 0
            out var trogPulse);

        Assert.True(didEmitTrog);
        Assert.True(trogPulse.AmplitudePa > 1.0f);
        Assert.Equal(99UL, trogPulse.EmittingEntityId);

        // 3. In-air airborne creature emits 0 ground vibrations
        bool inAir = GroundVibrationPhysicsEngine.TryEvaluateFootstepImpulse(
            world,
            trogFoot,
            trogVel,
            entityMassKg: 55.0f,
            wasGrounded: false,
            isGrounded: false,
            entityId: 99UL,
            tickIndex: 72UL,
            out _);

        Assert.False(inAir);
    }

    [Fact]
    public void EpigeneticState_And_AtavisticGenomeState_MustBeUnmanaged32Bytes()
    {
        Assert.Equal(32, Marshal.SizeOf<EpigeneticState>());
        Assert.Equal(32, Marshal.SizeOf<AtavisticGenomeState>());
    }

    [Fact]
    public void PleiotropicCouplingTensor_Mutate_ModulatesStiffnessAndRigidity()
    {
        var baseline = PleiotropicCouplingTensor.CreateForSpecies(SpeciesArchetype.Troglodyte);
        float baselineRigidity = baseline.GetRigidityScalar();

        var mutated = PleiotropicCouplingTensor.Mutate(baseline, driftRate: 0.15f, rngSeed: 7777UL);

        Assert.NotEqual(baseline.C00, mutated.C00);
        Assert.True(mutated.C00 > 0.0f);
        Assert.True(mutated.GetRigidityScalar() > 0.0f && mutated.GetRigidityScalar() <= 1.0f);

        // Test coupling pull force evaluation
        baseline.EvaluateCouplingPulls(1.0f, 0.0f, 0.0f, 0.0f, out float p0, out float p1, out float p2, out float p3);
        Assert.Equal(baseline.C00, p0);
        Assert.Equal(baseline.C01, p1);
    }

    [Fact]
    public void Epigenetics_StepExposure_AccumulatesStressAndModulatesMasks()
    {
        var epi = EpigeneticState.CreateDefault();
        Assert.Equal(0.0f, epi.RadiationDoseGray);
        Assert.Equal(0.0f, epi.ChronicStressIndex);

        // Subject organism to high subterranean radiation (5 Gy/s) and spore plume for 10 seconds
        for (int i = 0; i < 10; i++)
        {
            epi.StepExposure(
                ambientRadiationGrayPerSec: 5.0f,
                ambientSporeDensity: 0.85f,
                ambientTempDeltaK: 35.0f,
                ambientPressureAtm: 12.0f,
                dtSeconds: 1.0f);
        }

        Assert.True(epi.RadiationDoseGray >= 50.0f, $"Expected Radiation >= 50 Gy, got {epi.RadiationDoseGray}");
        Assert.True(epi.ChronicStressIndex > 0.60f, $"Expected ChronicStress > 0.60, got {epi.ChronicStressIndex}");

        // High chronic stress induces histone acetylation of stress pathways (bits 16..31)
        Assert.True((epi.HistoneAcetylationMask & 0xFFFF0000) == 0xFFFF0000);
        // And somatic growth methylation silencing (bits 0..7)
        Assert.True((epi.MethylationMask & 0x000000FF) == 0x000000FF);
    }

    [Fact]
    public void AtavisticGenomeState_UnlocksAncestralPhenotypes_UnderSevereChronicStress()
    {
        var trog = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Troglodyte, 1234UL);
        var atavism = AtavisticGenomeState.CreateForSpecies(SpeciesArchetype.Troglodyte);
        var epi = EpigeneticState.CreateDefault();

        // Control: Low stress -> No atavistic resurgence
        atavism.EvaluateAtavisticResurgence(in epi, ref trog);
        Assert.Equal(0.0f, atavism.ExpressionIntensity);

        // Chronic severe stress: radiation + environmental hostility
        epi.RadiationDoseGray = 60.0f;
        epi.ChronicStressIndex = 0.88f;

        atavism.EvaluateAtavisticResurgence(in epi, ref trog);

        Assert.True(atavism.ExpressionIntensity > 0.0f, "Atavistic penetrance must activate under severe stress");
        // Ancestral blind ocular pit and chitinous carapace flags should be forced into the genome
        Assert.True((trog.Morphology & MorphologicalFlags.AtrophiedBlindOcularPits) != 0);
        Assert.True((trog.Morphology & MorphologicalFlags.SubterraneanChitinousCarapace) != 0);
        Assert.True(trog.BoneDensity >= 1.5f, "Bone density must pull towards heavy ancestral skeleton");
    }

    [Fact]
    public void HillBifurcation_ProducesSharpBistablePhaseSwitch()
    {
        float x0 = 2.0f;
        // Below critical threshold x0
        Assert.False(MultiSpeciesGenome.EvaluateHillBifurcation(1.7f, x0));
        Assert.False(MultiSpeciesGenome.EvaluateHillBifurcation(1.9f, x0));

        // Crossing threshold
        Assert.True(MultiSpeciesGenome.EvaluateHillBifurcation(2.1f, x0));
        Assert.True(MultiSpeciesGenome.EvaluateHillBifurcation(2.5f, x0));
    }

    [Fact]
    public void Meiosis_And_EpigeneticExposure_AllocatesZeroBytesOnHeap_Across10000Iterations()
    {
        var parentA = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Dwarf, 111UL);
        var parentB = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Troglodyte, 222UL);
        var tensor = PleiotropicCouplingTensor.CreateForSpecies(SpeciesArchetype.Dwarf);
        var epi = EpigeneticState.CreateDefault();
        var atavism = AtavisticGenomeState.CreateForSpecies(SpeciesArchetype.Dwarf);

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            var child = MultiSpeciesGenome.Recombine(parentA, parentB, (ulong)i);
            tensor = PleiotropicCouplingTensor.Mutate(tensor, 0.05f, (ulong)i);
            epi.StepExposure(1.0f, 0.2f, 5.0f, 2.0f, 0.016f);
            atavism.EvaluateAtavisticResurgence(in epi, ref child);
            MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref child, in epi);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 10_000; i++)
        {
            var child = MultiSpeciesGenome.Recombine(parentA, parentB, (ulong)i);
            tensor = PleiotropicCouplingTensor.Mutate(tensor, 0.01f, (ulong)i);
            epi.StepExposure(0.5f, 0.1f, 2.0f, 1.5f, 0.016f);
            atavism.EvaluateAtavisticResurgence(in epi, ref child);
            MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref child, in epi);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long deltaAlloc = afterAlloc - beforeAlloc;

        Assert.Equal(0L, deltaAlloc);
    }
}
