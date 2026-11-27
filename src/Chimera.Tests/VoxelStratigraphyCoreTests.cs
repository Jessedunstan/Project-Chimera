using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class VoxelStratigraphyCoreTests
{
    [Fact]
    public void ZeroAllocation_StratigraphyAndHydrologyEvaluation()
    {
        // Warm up JIT
        _ = VoxelStratigraphyEngine.ClassifyLayer(MaterialId.RockGranite);
        _ = VoxelStratigraphyEngine.IsSurfaceGrassTurf(MaterialId.SoilLoam, true, true);
        _ = VoxelStratigraphyEngine.GetHueShiftedRamp(MaterialId.RockLimestone);
        _ = VoxelStratigraphyEngine.EvaluateHydrology(1.0f, 7, true, 1337, 5, 10, 5);
        _ = VoxelStratigraphyEngine.EvaluateOreMatrix(MaterialId.OreNativeGold, MaterialId.RockGranite, new Vector3(0.5f, 0.5f, 0f), 5, 10, 5);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long startBytes = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 5000; i++)
        {
            var layer = VoxelStratigraphyEngine.ClassifyLayer((MaterialId)(1 + (i % 350)));
            bool turf = VoxelStratigraphyEngine.IsSurfaceGrassTurf(MaterialId.SoilLoam, (i & 1) == 0, (i & 2) == 0);
            var ramp = VoxelStratigraphyEngine.GetHueShiftedRamp(MaterialId.RockGranite);
            var hydro = VoxelStratigraphyEngine.EvaluateHydrology((i % 5) * 0.7f, (byte)(i % 8), true, 1337, i, 12, i);
            var ore = VoxelStratigraphyEngine.EvaluateOreMatrix(MaterialId.OreNativeGold, MaterialId.RockGranite, new Vector3(0.25f, 0.75f, 0f), i, 14, i);

            // Prevent optimization
            if (layer == StratigraphyLayer.Unknown && turf && ramp.Highlight.X < 0 && hydro.Wetness < 0 && ore.IsFleck)
            {
                break;
            }
        }

        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - startBytes;
        Assert.Equal(0, allocatedBytes);
    }

    [Theory]
    [InlineData(MaterialId.SoilLoam, StratigraphyLayer.Subsoil)]
    [InlineData(MaterialId.SoilClay, StratigraphyLayer.Subsoil)]
    [InlineData(MaterialId.SoilPeat, StratigraphyLayer.Subsoil)]
    [InlineData(MaterialId.RockLimestone, StratigraphyLayer.SedimentaryStrata)]
    [InlineData(MaterialId.RockSandstone, StratigraphyLayer.SedimentaryStrata)]
    [InlineData(MaterialId.RockShale, StratigraphyLayer.SedimentaryStrata)]
    [InlineData(MaterialId.RockMarble, StratigraphyLayer.MetamorphicStrata)]
    [InlineData(MaterialId.RockBasalt, StratigraphyLayer.IgneousExtrusive)]
    [InlineData(MaterialId.RockObsidian, StratigraphyLayer.IgneousExtrusive)]
    [InlineData(MaterialId.RockGranite, StratigraphyLayer.IgneousIntrusive)]
    [InlineData(MaterialId.OreHematite, StratigraphyLayer.MineralOreVein)]
    [InlineData(MaterialId.OreMalachite, StratigraphyLayer.MineralOreVein)]
    [InlineData(MaterialId.OreNativeGold, StratigraphyLayer.MineralOreVein)]
    [InlineData(MaterialId.OreCassiterite, StratigraphyLayer.MineralOreVein)]
    [InlineData(MaterialId.GemDiamond, StratigraphyLayer.CrystallineGemPocket)]
    public void StratigraphyLayer_Classification_MatchesGeologicalExpectations(MaterialId material, StratigraphyLayer expected)
    {
        var layer = VoxelStratigraphyEngine.ClassifyLayer(material);
        Assert.Equal(expected, layer);
    }

    [Fact]
    public void SurfaceGrassTurf_StrictTopsoilInvariant()
    {
        // Topsoil open to air -> HasGrassTurf == true
        Assert.True(VoxelStratigraphyEngine.IsSurfaceGrassTurf(MaterialId.SoilLoam, isUpwardFacing: true, isAirAbove: true));
        Assert.True(VoxelStratigraphyEngine.IsSurfaceGrassTurf(MaterialId.SoilClay, isUpwardFacing: true, isAirAbove: true));
        Assert.True(VoxelStratigraphyEngine.IsSurfaceGrassTurf(MaterialId.SoilPeat, isUpwardFacing: true, isAirAbove: true));

        // Buried dirt underneath other blocks -> false
        Assert.False(VoxelStratigraphyEngine.IsSurfaceGrassTurf(MaterialId.SoilLoam, isUpwardFacing: true, isAirAbove: false));
        // Side face of soil -> false (grass top only; side uses fringe shader)
        Assert.False(VoxelStratigraphyEngine.IsSurfaceGrassTurf(MaterialId.SoilLoam, isUpwardFacing: false, isAirAbove: true));
        // Rock surface open to air -> false (stone does not have turf)
        Assert.False(VoxelStratigraphyEngine.IsSurfaceGrassTurf(MaterialId.RockGranite, isUpwardFacing: true, isAirAbove: true));
        Assert.False(VoxelStratigraphyEngine.IsSurfaceGrassTurf(MaterialId.RockLimestone, isUpwardFacing: true, isAirAbove: true));
    }

    [Theory]
    [InlineData(MaterialId.SoilLoam)]
    [InlineData(MaterialId.SoilClay)]
    [InlineData(MaterialId.SoilPeat)]
    [InlineData(MaterialId.RockLimestone)]
    [InlineData(MaterialId.RockSandstone)]
    [InlineData(MaterialId.RockShale)]
    [InlineData(MaterialId.RockGranite)]
    [InlineData(MaterialId.RockBasalt)]
    [InlineData(MaterialId.RockObsidian)]
    [InlineData(MaterialId.OreHematite)]
    [InlineData(MaterialId.OreMalachite)]
    [InlineData(MaterialId.OreNativeGold)]
    [InlineData(MaterialId.OreCassiterite)]
    [InlineData(MaterialId.GemDiamond)]
    public void LawX_PixelArtRamps_EnforcesContrastAndLuminanceDirection(MaterialId material)
    {
        var ramp = VoxelStratigraphyEngine.GetHueShiftedRamp(material);

        float lumHighlight = PixelArtRamp.GetLuminance(ramp.Highlight);
        float lumMidtone = PixelArtRamp.GetLuminance(ramp.Midtone);
        float lumShadow = PixelArtRamp.GetLuminance(ramp.Shadow);
        float lumDeep = PixelArtRamp.GetLuminance(ramp.DeepCrevice);

        // Highlight should be brighter than Midtone, which is brighter than Shadow, which is brighter than DeepCrevice
        Assert.True(lumHighlight > lumMidtone, $"{material} Highlight ({lumHighlight}) must exceed Midtone ({lumMidtone})");
        Assert.True(lumMidtone > lumShadow, $"{material} Midtone ({lumMidtone}) must exceed Shadow ({lumShadow})");
        Assert.True(lumShadow > lumDeep, $"{material} Shadow ({lumShadow}) must exceed DeepCrevice ({lumDeep})");

        // Law X 3:1 Contrast Ratio between Highlight and Deep Crevice
        float contrastRatio = ramp.GetContrastRatio();
        Assert.True(contrastRatio >= 3.0f, $"{material} contrast ratio ({contrastRatio:F2}) must be >= 3.0:1");
    }

    [Fact]
    public void HydrologicalWetness_DynamicDarkeningAndRoughnessCoupling()
    {
        // 0.0m from water with full depth 7/7
        var wetSample = VoxelStratigraphyEngine.EvaluateHydrology(
            distanceToWater: 0.0f,
            waterDepth: 7,
            isExposedToAir: true,
            worldSeed: 1337,
            blockX: 10,
            blockY: 15,
            blockZ: 10);

        Assert.Equal(1.0f, wetSample.Wetness);
        Assert.True(wetSample.DarkeningFactor <= 0.65f, "Fully saturated rock should darken by ~38%");
        Assert.True(wetSample.Roughness <= 0.25f, "Wet rock must have glossy low roughness");
        Assert.True(wetSample.SpecularBoost >= 0.40f, "Wet rock must exhibit high specular reflection");
        Assert.True(wetSample.MossDensity > 0.0f, "Exposed damp rock must develop bryophyte moss");

        // 4.0m from water (outside 3m radius)
        var drySample = VoxelStratigraphyEngine.EvaluateHydrology(
            distanceToWater: 4.0f,
            waterDepth: 7,
            isExposedToAir: true,
            worldSeed: 1337,
            blockX: 20,
            blockY: 15,
            blockZ: 20);

        Assert.Equal(0.0f, drySample.Wetness);
        Assert.Equal(1.0f, drySample.DarkeningFactor);
        Assert.Equal(0.85f, drySample.Roughness);
        Assert.Equal(0.04f, drySample.SpecularBoost);
        Assert.Equal(0.0f, drySample.MossDensity);
    }

    [Fact]
    public void SubterraneanMoss_OnlyFormsWhenExposedToAirAndDamp()
    {
        // Damp block buried underground (isExposedToAir = false)
        var buriedDamp = VoxelStratigraphyEngine.EvaluateHydrology(
            distanceToWater: 0.5f,
            waterDepth: 7,
            isExposedToAir: false,
            worldSeed: 1337,
            blockX: 10,
            blockY: 12,
            blockZ: 10);

        Assert.Equal(0.0f, buriedDamp.MossDensity); // No moss underground without air interface

        // Damp block exposed to cavern air
        var exposedDamp = VoxelStratigraphyEngine.EvaluateHydrology(
            distanceToWater: 0.5f,
            waterDepth: 7,
            isExposedToAir: true,
            worldSeed: 1337,
            blockX: 10,
            blockY: 12,
            blockZ: 10);

        Assert.True(exposedDamp.MossDensity > 0.0f);
    }

    [Fact]
    public void OreAndGemInclusions_ReadabilityAndMaterialProperties()
    {
        // Test 100 sample points across an OreNativeGold face
        int fleckCount = 0;
        for (int y = 0; y < 10; y++)
        {
            for (int x = 0; x < 10; x++)
            {
                var sample = VoxelStratigraphyEngine.EvaluateOreMatrix(
                    MaterialId.OreNativeGold,
                    MaterialId.RockGranite,
                    new Vector3(x / 10f, y / 10f, 0f),
                    blockX: 5,
                    blockY: 8,
                    blockZ: 5);

                if (sample.IsFleck)
                {
                    fleckCount++;
                    Assert.Equal(0.95f, sample.Metallic);
                    Assert.True(sample.Roughness <= 0.20f);
                }
            }
        }

        Assert.True(fleckCount > 0, "Native Gold vein must contain visible metallic gold nuggets");
    }

    [Fact]
    public void GemDiamond_ExhibitsScintillationEmissionSparkle()
    {
        bool foundDiamondSparkle = false;
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                var sample = VoxelStratigraphyEngine.EvaluateOreMatrix(
                    MaterialId.GemDiamond,
                    MaterialId.OreKimberlite,
                    new Vector3(x / 16f, y / 16f, 0f),
                    blockX: 2,
                    blockY: 4,
                    blockZ: 2);

                if (sample.IsFleck && sample.EmissionSparkle > 1.0f)
                {
                    foundDiamondSparkle = true;
                    break;
                }
            }
            if (foundDiamondSparkle) break;
        }

        Assert.True(foundDiamondSparkle, "Diamond inclusions must exhibit brilliant crystalline scintillation sparkle");
    }

    [Fact]
    public void ZeroAllocation_CrystallineFacetsAndCapillaryRipples()
    {
        // Warm up JIT
        _ = VoxelStratigraphyEngine.EvaluateCrystallineFacet(MaterialId.GemDiamond, new Vector3(0.5f, 0.5f, 0f), Vector3.UnitZ, Vector3.UnitY, 1, 2, 3);
        _ = VoxelStratigraphyEngine.EvaluateCapillaryWetnessRipples(0.85f, Vector3.UnitY, new Vector2(0.5f, 0.5f), 1.0f, 1, 2, 3);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long startBytes = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 5000; i++)
        {
            var facet = VoxelStratigraphyEngine.EvaluateCrystallineFacet(
                (MaterialId)(300 + (i % 60)),
                new Vector3((i % 16) / 16f, ((i * 3) % 16) / 16f, 0f),
                Vector3.UnitZ,
                Vector3.UnitY,
                i,
                10,
                i);

            var ripple = VoxelStratigraphyEngine.EvaluateCapillaryWetnessRipples(
                0.20f + (i % 80) * 0.01f,
                Vector3.UnitY,
                new Vector2((i % 16) / 16f, ((i * 7) % 16) / 16f),
                i * 0.016f,
                i,
                8,
                i);

            // Prevent optimization
            if (facet.System == CrystalSystemType.None && ripple.SpecularShimmer < -1f)
            {
                break;
            }
        }

        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - startBytes;
        Assert.Equal(0, allocatedBytes);
    }

    [Theory]
    [InlineData(MaterialId.GemDiamond, CrystalSystemType.IsometricOctahedral, 0.1720f, 55.3f)]
    [InlineData(MaterialId.OreHematite, CrystalSystemType.TrigonalSpecular, 0.280f, 20.0f)]
    [InlineData(MaterialId.OreNativeGold, CrystalSystemType.IsometricCubic, 0.850f, 0.0f)]
    [InlineData(MaterialId.OreMalachite, CrystalSystemType.MonoclinicBotryoidal, 0.065f, 15.0f)]
    [InlineData(MaterialId.OreCassiterite, CrystalSystemType.TetragonalPrismatic, 0.111f, 30.0f)]
    [InlineData(MaterialId.GemOpal, CrystalSystemType.AmorphousPhotonic, 0.034f, 40.0f)]
    [InlineData(MaterialId.RockObsidian, CrystalSystemType.AmorphousVitreous, 0.040f, 50.0f)]
    [InlineData(MaterialId.GemLapisLazuli, CrystalSystemType.IsometricLazuritePyrite, 0.045f, 25.0f)]
    public void CrystallineFacet_ConformsToMineralCrystalSystems(
        MaterialId ore,
        CrystalSystemType expectedSystem,
        float expectedF0,
        float expectedAbbe)
    {
        var sample = VoxelStratigraphyEngine.EvaluateCrystallineFacet(
            ore,
            new Vector3(0.25f, 0.75f, 0f),
            Vector3.UnitZ,
            Vector3.UnitY,
            blockX: 3,
            blockY: 10,
            blockZ: 5);

        Assert.Equal(expectedSystem, sample.System);
        Assert.InRange(sample.FresnelReflectanceF0, expectedF0 - 0.005f, expectedF0 + 0.005f);
        Assert.Equal(expectedAbbe, sample.DispersionAbbe);
        Assert.True(MathF.Abs(sample.FacetNormal.Length() - 1.0f) < 0.01f, "Facet normal must be normalized");
    }

    [Fact]
    public void CapillaryRipples_FollowsPhysicalDispersionRelation()
    {
        // Dry surface (moisture < 0.25) -> no active ripples
        var drySample = VoxelStratigraphyEngine.EvaluateCapillaryWetnessRipples(
            moisture01: 0.15f,
            surfaceNormal: Vector3.UnitY,
            localUv: new Vector2(0.5f, 0.5f),
            timeSeconds: 2.5f,
            blockX: 4,
            blockY: 8,
            blockZ: 4);

        Assert.Equal(0f, drySample.FilmThicknessMm);
        Assert.Equal(0f, drySample.AngularFrequencyRadPerSec);
        Assert.Equal(Vector3.UnitY, drySample.PerturbedNormal);

        // Saturated surface (moisture = 0.85) -> active capillary waves
        var wetSample = VoxelStratigraphyEngine.EvaluateCapillaryWetnessRipples(
            moisture01: 0.85f,
            surfaceNormal: Vector3.UnitY,
            localUv: new Vector2(0.5f, 0.5f),
            timeSeconds: 2.5f,
            blockX: 4,
            blockY: 8,
            blockZ: 4);

        Assert.InRange(wetSample.FilmThicknessMm, 0.05f, 0.50f);
        Assert.True(wetSample.AngularFrequencyRadPerSec > 10.0f, "Capillary wave frequency must be positive");
        Assert.True(MathF.Abs(wetSample.PerturbedNormal.Length() - 1.0f) < 0.01f, "Perturbed normal must remain normalized");
        Assert.True(wetSample.SpecularShimmer >= 0f && wetSample.SpecularShimmer <= 1f);
    }
}
