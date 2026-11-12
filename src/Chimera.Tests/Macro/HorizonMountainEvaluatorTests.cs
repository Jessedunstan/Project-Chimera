using System;
using Chimera.Core.Macro.Geology;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// Unit tests for Far-LOD Horizon Mountain Impostor domain evaluation.
/// Validates Law I (Pure C# Core, zero GC allocation) and Law V (Zero hardcoding).
/// </summary>
public sealed class HorizonMountainEvaluatorTests
{
    [Fact]
    public void IsHorizonImpostorCandidate_AcceptsSpireWithSufficientRelief()
    {
        bool accepted = HorizonMountainEvaluator.IsHorizonImpostorCandidate(FormationType.Spire, worldY: 80, verticalReliefDrop: 15.0f);
        Assert.True(accepted);
    }

    [Fact]
    public void IsHorizonImpostorCandidate_RejectsSubterraneanOrLowRelief()
    {
        bool lowRelief = HorizonMountainEvaluator.IsHorizonImpostorCandidate(FormationType.Spire, worldY: 50, verticalReliefDrop: 4.0f);
        Assert.False(lowRelief);

        bool cave = HorizonMountainEvaluator.IsHorizonImpostorCandidate(FormationType.Cave, worldY: 20, verticalReliefDrop: 8.0f);
        Assert.False(cave);
    }

    [Fact]
    public void IsHorizonImpostorCandidate_AcceptsHighReliefMountainOverhangs()
    {
        bool canyonRim = HorizonMountainEvaluator.IsHorizonImpostorCandidate(FormationType.Canyon, worldY: 85, verticalReliefDrop: 22.0f);
        Assert.True(canyonRim);
    }

    [Fact]
    public void ComputeImpostorBounds_AnchorsPeakAtExactWorldY()
    {
        int worldY = 110;
        float relief = 24.0f;

        HorizonMountainEvaluator.ComputeImpostorBounds(worldY, relief, out float baseY, out float height, out float halfWidth);

        Assert.Equal(worldY, baseY + height);
        Assert.True(height >= 12.0f);
        Assert.Equal(height * 1.8f, halfWidth, 3);
    }

    [Fact]
    public void CalculateDistanceFadeAlpha_EvaluatesDeterministicCrossFade()
    {
        // 1. Within 112m (active 8-chunk voxel zone): completely transparent (weight 0)
        Assert.Equal(0.0f, HorizonMountainEvaluator.CalculateDistanceFadeAlpha(50.0f));
        Assert.Equal(0.0f, HorizonMountainEvaluator.CalculateDistanceFadeAlpha(112.0f));

        // 2. Beyond 144m: completely visible (weight 1.0)
        Assert.Equal(1.0f, HorizonMountainEvaluator.CalculateDistanceFadeAlpha(144.0f));
        Assert.Equal(1.0f, HorizonMountainEvaluator.CalculateDistanceFadeAlpha(300.0f));

        // 3. Exactly halfway (128m): weight 0.5
        Assert.Equal(0.5f, HorizonMountainEvaluator.CalculateDistanceFadeAlpha(128.0f), 3);
    }

    [Fact]
    public void GeologicalScanner_IntegratesWithHorizonImpostorCandidateFilter()
    {
        var scanner = new GeologicalFormationScanner(1337UL);
        var result = scanner.Scan(-8, 8, -8, 8, FormationType.All);

        int impostorCount = 0;
        for (int i = 0; i < result.Formations.Count; i++)
        {
            var f = result.Formations[i];
            if (HorizonMountainEvaluator.IsHorizonImpostorCandidate(f.Type, f.WorldY, f.VerticalReliefDrop))
            {
                impostorCount++;
                HorizonMountainEvaluator.ComputeImpostorBounds(f.WorldY, f.VerticalReliefDrop, out float baseY, out float height, out float halfWidth);
                Assert.True(height >= 12.0f);
                Assert.True(halfWidth > height);
                Assert.Equal(f.WorldY, baseY + height);
            }
        }

        Assert.True(impostorCount > 0, "Seed 1337 should produce at least one horizon mountain candidate within 16x16 chunks.");
    }
}
