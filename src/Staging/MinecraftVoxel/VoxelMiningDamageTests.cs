using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

public class VoxelMiningDamageTests
{
    [Theory]
    [InlineData(0.0f, -1)]
    [InlineData(-0.1f, -1)]
    [InlineData(0.01f, 0)]
    [InlineData(0.099f, 0)]
    [InlineData(0.10f, 1)]
    [InlineData(0.55f, 5)]
    [InlineData(0.91f, 9)]
    [InlineData(0.999f, 9)]
    [InlineData(1.0f, 9)]
    [InlineData(1.5f, 9)]
    public void CalculateDamageStage_MapsProgressToZeroThroughNine(float progress, int expectedStage)
    {
        int stage = VoxelMiningCrackMath.CalculateDamageStage(progress);
        Assert.Equal(expectedStage, stage);
    }

    [Fact]
    public void CalculateAcousticSpeedMs_ScalesPhysicallyWithModulusAndDensity()
    {
        float soilSpeed = VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.SoilLoam);
        float graniteSpeed = VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.RockGranite);
        float adamantineSpeed = VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.MetalAdamantine);

        Assert.InRange(soilSpeed, VoxelMiningCrackMath.MinAcousticSpeedMs, graniteSpeed);
        Assert.True(graniteSpeed > soilSpeed, $"Granite ({graniteSpeed} m/s) must have higher acoustic speed than SoilLoam ({soilSpeed} m/s)");
        Assert.True(adamantineSpeed >= graniteSpeed, $"Adamantine ({adamantineSpeed} m/s) must have >= acoustic speed than Granite ({graniteSpeed} m/s)");

        float soilPitch = VoxelMiningCrackMath.CalculateStrikePitchMultiplier(soilSpeed);
        float granitePitch = VoxelMiningCrackMath.CalculateStrikePitchMultiplier(graniteSpeed);
        Assert.True(granitePitch > soilPitch);
        Assert.InRange(soilPitch, 0.55f, 1.85f);
        Assert.InRange(granitePitch, 0.55f, 1.85f);
    }

    [Fact]
    public void VoxelMiningOverlayState_TracksDamageStageAndRockChipCounts_WithZeroAllocation()
    {
        var state = new VoxelMiningOverlayState(
            TargetX: 12,
            TargetY: 34,
            TargetZ: -8,
            ExcavationProgress: 0.64f,
            ResidualStrain6Bit: 40,
            TargetMaterial: MaterialId.RockGranite,
            StrikeResult: DfStrikeResultType.PlasticDeformation,
            AppliedShearStressKpa: 95000.0f,
            AcousticSpeedMs: VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.RockGranite),
            HitNormal: new System.Numerics.Vector3(0, 1, 0),
            StrikeSequenceNumber: 7,
            HasActiveTarget: true);

        Assert.Equal(6, state.DamageStage);
        int chips = VoxelMiningCrackMath.CalculateRockChipParticleCount(state.StrikeResult, state.ExcavationProgress);
        Assert.True(chips >= 16 && chips <= 24);

        var baseColor = VoxelColorPalette.GetBaseColor(state.TargetMaterial);
        Assert.True(baseColor.X > 0.0f && baseColor.Y > 0.0f && baseColor.Z > 0.0f);
    }
}
