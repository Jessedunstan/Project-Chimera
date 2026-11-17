using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Genetics;
using Chimera.Core.Micro.Physiology;
using Chimera.Core.Micro.Psychology;
using Xunit;

namespace Chimera.Tests.Micro;

public class PlantToxicokineticsAndAtavismTests
{
    [Fact]
    public void Structs_MustBeUnmanagedAndExactStructSize32()
    {
        Assert.Equal(32, Marshal.SizeOf<PawnToxicoKineticProfile>());
        Assert.Equal(32, Marshal.SizeOf<AtavisticGenomeState>());
    }

    [Fact]
    public void Caffeine_AcuteBoost_AndChronicWithdrawalCycle()
    {
        var profile = PawnToxicoKineticProfile.CreateDefault();
        Assert.Equal(1.0f, profile.GetLocomotionVelocityMultiplier(), 2);

        // 1. Ingest acute dose of Caffeine (Sweet Pod / Coffee Fungus)
        profile.IngestCompound(PlantCompoundType.CaffeineAlkaloid, 0.80f);
        Assert.Equal(0.80f, profile.CaffeineConcentration, 2);
        // Locomotion velocity receives acute stimulant boost (+20%)
        Assert.True(profile.GetLocomotionVelocityMultiplier() > 1.15f);

        // 2. Simulate chronic high-dose intake over multiple ticks (habituation & adrenal burnout)
        for (int i = 0; i < 3600; i++) // 60 seconds of 60Hz ticks
        {
            // Keep dosing to maintain high stimulant concentration
            if (profile.CaffeineConcentration < 0.60f)
            {
                profile.IngestCompound(PlantCompoundType.CaffeineAlkaloid, 0.30f);
            }
            profile.StepSimulation(1.0f / 60.0f);
        }

        // Adrenal fatigue has accumulated from chronic overuse
        Assert.True(profile.AdrenalFatigue > 0.25f, $"Expected AdrenalFatigue > 0.25, actual: {profile.AdrenalFatigue}");

        // 3. Cease caffeine intake completely (Withdrawal onset)
        for (int i = 0; i < 3600; i++)
        {
            profile.StepSimulation(1.0f / 60.0f);
        }

        // Caffeine cleared, but withdrawal syndrome is active
        Assert.True(profile.CaffeineConcentration < 0.05f);
        Assert.True(profile.WithdrawalSeverity > 0.15f, $"Expected WithdrawalSeverity > 0.15, actual: {profile.WithdrawalSeverity}");
        // Locomotion velocity suffers severe sluggishness penalty (< 0.90)
        Assert.True(profile.GetLocomotionVelocityMultiplier() < 0.90f);

        // 4. Redosing immediately relieves withdrawal tremor
        profile.IngestCompound(PlantCompoundType.CaffeineAlkaloid, 0.50f);
        Assert.True(profile.WithdrawalSeverity < 0.05f);
    }

    [Fact]
    public void SlimeMoldAndSpore_TeratogenicMutagenTransmissionToOffspring()
    {
        var motherProfile = PawnToxicoKineticProfile.CreateDefault();
        // Mother dwells in deep cavern licking slime mold and breathing fungal spores
        motherProfile.IngestCompound(PlantCompoundType.SlimeMoldAlkaloid, 0.85f);
        motherProfile.IngestCompound(PlantCompoundType.ExoticFungalSpore, 0.75f);

        Assert.True(motherProfile.GestationalMutagenicBurden > 0.25f);

        var normalGenome = DwarfGenome.CreateDefault(1337UL);
        var mutatedOffspringGenome = DwarfGenome.CreateDefault(1337UL);

        // Apply gestational teratogenesis to offspring
        motherProfile.ApplyGestationalTeratogenesis(ref mutatedOffspringGenome, combinedParentalBurden: 0.40f);

        // Offspring has elevated mutation rate, lowered pain sensitivity, and loosened coupling rigidity
        Assert.True(mutatedOffspringGenome.MutationRate > normalGenome.MutationRate);
        Assert.True(mutatedOffspringGenome.PleiotropicCouplingRigidity < normalGenome.PleiotropicCouplingRigidity);
        Assert.True(mutatedOffspringGenome.PainSensitivity < normalGenome.PainSensitivity);
    }

    [Fact]
    public void Atavism_ChronicWaterSubmersion_UnsilencesGillsAndWebbing()
    {
        // Creature carries latent ancestral aquatic genes in dormant junk DNA
        ulong junkDna = (ulong)(AtavisticPhenotypeFlags.AmphibiousGills | AtavisticPhenotypeFlags.SyndactylyWebbing);
        var atavismState = AtavisticGenomeState.CreateDefault(junkDna);

        Assert.False(atavismState.IsAtavismActive(AtavisticPhenotypeFlags.AmphibiousGills));
        Assert.False(atavismState.IsAtavismActive(AtavisticPhenotypeFlags.SyndactylyWebbing));

        // Submerge creature in water for 65 seconds
        for (int i = 0; i < 65 * 60; i++)
        {
            atavismState.StepEnvironmentalTriggers(isSubmergedInWater: true, isInZeroLuxDarkness: false, ambientTeratogenInhalation: 0f, deltaSeconds: 1.0f / 60.0f);
        }

        // Gills have un-silenced!
        Assert.True(atavismState.IsAtavismActive(AtavisticPhenotypeFlags.AmphibiousGills));
        Assert.False(atavismState.IsAtavismActive(AtavisticPhenotypeFlags.SyndactylyWebbing)); // Requires 120s

        // Continue submerged to 125 seconds
        for (int i = 0; i < 60 * 60; i++)
        {
            atavismState.StepEnvironmentalTriggers(isSubmergedInWater: true, isInZeroLuxDarkness: false, ambientTeratogenInhalation: 0f, deltaSeconds: 1.0f / 60.0f);
        }

        // Both gills and paddle webbing are now active!
        Assert.True(atavismState.IsAtavismActive(AtavisticPhenotypeFlags.SyndactylyWebbing));
        Assert.Equal(2, atavismState.UnsilencedAtavismCount);
    }

    [Fact]
    public void Atavism_DarknessAndTeratogens_UnsilenceEyeShineAndChitinArmor()
    {
        ulong junkDna = (ulong)(AtavisticPhenotypeFlags.TapetumLucidum | AtavisticPhenotypeFlags.ChitinousExoskeleton);
        var state = AtavisticGenomeState.CreateDefault(junkDna);

        // 100 seconds in pitch darkness + heavy spore inhalation
        for (int i = 0; i < 100 * 60; i++)
        {
            state.StepEnvironmentalTriggers(
                isSubmergedInWater: false,
                isInZeroLuxDarkness: true,
                ambientTeratogenInhalation: 0.25f,
                deltaSeconds: 1.0f / 60.0f);
        }

        Assert.True(state.IsAtavismActive(AtavisticPhenotypeFlags.TapetumLucidum));
        Assert.True(state.IsAtavismActive(AtavisticPhenotypeFlags.ChitinousExoskeleton));
    }

    [Fact]
    public void Atavism_JunkDnaRecombination_PreservesAncientLociAcrossGenerations()
    {
        ulong parentAJunk = (ulong)AtavisticPhenotypeFlags.AmphibiousGills;
        ulong parentBJunk = (ulong)AtavisticPhenotypeFlags.LithicGizzardMill;

        var parentA = AtavisticGenomeState.CreateDefault(parentAJunk);
        var parentB = AtavisticGenomeState.CreateDefault(parentBJunk);
        parentA.UnsilenceTrait(AtavisticPhenotypeFlags.AmphibiousGills);
        parentB.UnsilenceTrait(AtavisticPhenotypeFlags.LithicGizzardMill);

        var offspring = AtavisticGenomeState.RecombineJunkDna(in parentA, in parentB, 4242UL);

        // Offspring retains junk DNA loci from BOTH parents
        Assert.True((offspring.DormantJunkDnaMask & (ulong)AtavisticPhenotypeFlags.AmphibiousGills) != 0);
        Assert.True((offspring.DormantJunkDnaMask & (ulong)AtavisticPhenotypeFlags.LithicGizzardMill) != 0);
        Assert.Equal(2, offspring.GenerationPreservedCount);
    }
}
