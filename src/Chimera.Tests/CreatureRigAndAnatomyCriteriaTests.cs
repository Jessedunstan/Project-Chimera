using System;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Anatomy;
using Xunit;

namespace Chimera.Tests;

public class CreatureRigAndAnatomyCriteriaTests
{
    [Fact]
    public void AllBasicCreatureBlueprints_PassAll12MandatoryStudioCriteria()
    {
        var all = BasicCreatureRigCatalog.AllBlueprints;
        Assert.True(all.Length >= 6);

        for (int i = 0; i < all.Length; i++)
        {
            ref readonly var bp = ref all[i];
            var res = CreatureRigCriteriaValidator.Validate(in bp);
            Assert.True(res.IsValid, $"Creature '{bp.AssetId}' failed criteria: {res.Flags}");
            Assert.True(CreatureSpeciesCatalog.TryGetRecord(bp.SpeciesId, out _), $"Species {bp.SpeciesId} missing from CreatureSpeciesCatalog");
        }
    }

    [Fact]
    public void Validator_RejectsBrokenRigs_MissingTendonsDecapitationOrBadLabel()
    {
        Assert.True(BasicCreatureRigCatalog.TryGetByAssetId("cre_marine_epipelagic_reef_manta_ray_v1", out var manta));

        var bad = manta with
        {
            AssetId = "BadMantaName",
            Tendons = Array.Empty<TendonConnectorDef>(),
            SeverPoints = Array.Empty<SeverDecapitationPointDef>()
        };

        var res = CreatureRigCriteriaValidator.Validate(in bad);
        Assert.False(res.IsValid);
        Assert.True((res.Flags & CreatureRigValidationFlags.InvalidAssetIdLabel) != 0);
        Assert.True((res.Flags & CreatureRigValidationFlags.MissingOrInvalidTendons) != 0);
        Assert.True((res.Flags & CreatureRigValidationFlags.MissingFatalDecapitationOrSeverPoint) != 0);
    }

    [Fact]
    public void ContinuousSliders_ModulateMassKleiberMetabolismTendonsAndDecapitationShear_ZeroAllocation()
    {
        Assert.True(BasicCreatureRigCatalog.TryGetByAssetId("cre_marine_abyssal_leviathan_v1", out var leviathan));

        var baseMetrics = CreatureRigCriteriaValidator.EvaluateScaledRig(in leviathan, 1.0f, 1.0f, 1.0f);
        var giantSoftFragile = CreatureRigCriteriaValidator.EvaluateScaledRig(in leviathan, 2.0f, 2.5f, 0.4f);

        Assert.Equal(leviathan.BaseMassKg * 8.0f, giantSoftFragile.ScaledMassKg, 1e-2f);
        Assert.True(giantSoftFragile.KleiberMetabolicPowerW > baseMetrics.KleiberMetabolicPowerW * 4.0f);
        Assert.True(giantSoftFragile.StrideFrequencyMultiplier < baseMetrics.StrideFrequencyMultiplier);
        Assert.True(giantSoftFragile.EffectivePrimaryTendonStiffnessNPerM < baseMetrics.EffectivePrimaryTendonStiffnessNPerM);
        Assert.True(giantSoftFragile.EffectivePrimaryDecapitationShearKPa < baseMetrics.EffectivePrimaryDecapitationShearKPa);

        // Warm JIT then check 0-byte steady-state GC allocation
        _ = CreatureRigCriteriaValidator.EvaluateScaledRig(in leviathan, 1.2f, 1.1f, 0.9f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        float acc = 0f;
        for (int i = 0; i < 1000; i++)
        {
            var m = CreatureRigCriteriaValidator.EvaluateScaledRig(in leviathan, 1.0f + i * 0.001f, 1.2f, 0.8f);
            acc += m.KleiberMetabolicPowerW;
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.False(float.IsNaN(acc));
        Assert.Equal(0L, alloc);
    }
}
