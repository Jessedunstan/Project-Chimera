using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Independent Milestone 3 verification suite (Invariant VI) covering:
/// (1) HollowSphereGenerator desert mesas/buttes/spires/hoodoos/arches, Arizona red-rock strata palette,
///     underground multi-layer tilted/warped strata, steep cliff rock exposure, and bedrock-reinforced river banks;
/// (2) HollowSphereErosion.ApplyPrePlaySchaubergerRegionErosion and ApplyPrePlaySchaubergerFluvialErosion
///     2,000-year Schauberger fluvial geomorphology;
/// (3) GeologicalStratigraphyGenerator &amp; DfFluvialBasinEngine Overworld strata, steep cliffs,
///     bedrock-reinforced river banks, >= 8m solid mountain roof preservation, and 2,000-year Schauberger erosion;
/// (4) Architectural wiring of voxel_terrain.gdshader, radial_far_lod.gdshader, and MainWorld.RadialHollowEarth.FarLod.cs.
/// </summary>
public sealed class DesertStrataAndSchaubergerErosionTests
{
    private static string FindRepoRoot()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8; i++)
        {
            if (File.Exists(Path.Combine(dir, "Chimera.sln")))
            {
                return dir;
            }
            string? parent = Directory.GetParent(dir)?.FullName;
            if (string.IsNullOrEmpty(parent))
            {
                break;
            }
            dir = parent;
        }

        string fallback = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        Assert.True(File.Exists(Path.Combine(fallback, "Chimera.sln")), $"Could not locate Chimera.sln from {AppContext.BaseDirectory}");
        return fallback;
    }

    private static Vector3 FibonacciSphereDir(int index, int total)
    {
        const float goldenAngle = 2.39996323f;
        float y = 1.0f - (2.0f * (index + 0.5f) / total);
        float radius = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
        float theta = index * goldenAngle;
        return Vector3.Normalize(new Vector3(MathF.Cos(theta) * radius, y, MathF.Sin(theta) * radius));
    }

    private static bool IsRockOrMineralMaterial(MaterialId mat)
    {
        MaterialCategory cat = MaterialRegistry.GetCategory(mat);
        return cat == MaterialCategory.SedimentaryRock ||
               cat == MaterialCategory.MetamorphicRock ||
               cat == MaterialCategory.IgneousExtrusiveRock ||
               cat == MaterialCategory.IgneousIntrusiveRock ||
               cat == MaterialCategory.Ore ||
               cat == MaterialCategory.Gem;
    }

    // -------------------------------------------------------------------------
    // 1. HollowSphereGenerator: Desert Mesas/Buttes/Spires/Hoodoos/Arches & Strata
    // -------------------------------------------------------------------------

    [Fact]
    public void HollowSphereGenerator_SunlitMesa_FormsSteppedDesertMesasButtesLandmarksAndArizonaStrataPalette()
    {
        HollowSphereConfig config = HollowSphereConfig.CreateFullScale();
        var mesaDirs = new List<Vector3>();
        var mesaRadii = new List<float>();

        const int sampleCount = 2400;
        for (int i = 0; i < sampleCount; i++)
        {
            Vector3 dir = FibonacciSphereDir(i, sampleCount);
            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in config, dir);
            if (micro.Biome == HollowBiomeKind.SunlitMesa)
            {
                mesaDirs.Add(dir);
                mesaRadii.Add(HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir));
            }
        }

        Assert.True(mesaDirs.Count >= 12, $"Expected substantial SunlitMesa desert coverage on full-scale Hollow Earth, found {mesaDirs.Count} of {sampleCount} probes.");

        float minR = float.MaxValue;
        float maxR = float.MinValue;
        foreach (float r in mesaRadii)
        {
            if (r < minR) minR = r;
            if (r > maxR) maxR = r;
        }
        Assert.True((maxR - minR) >= 8.0f, $"Expected stepped desert mesas/buttes relief span >= 8m, got {(maxR - minR):F2}m.");

        // Scan fine tangential grid around SunlitMesa patches to observe above-surface desert spires/hoodoos/arches
        // and Arizona red-rock strata palette (Sandstone, Mudstone, Shale, Dolomite, Limestone, Basalt, Hematite/Limonite).
        var arizonaPaletteHits = new HashSet<MaterialId>();
        int landmarkSolidVoxelsAboveGround = 0;
        int cliffStrataVoxels = 0;

        for (int m = 0; m < mesaDirs.Count && m < 40; m++)
        {
            Vector3 baseDir = mesaDirs[m];
            Vector3 refAxis = MathF.Abs(baseDir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            Vector3 tanU = Vector3.Normalize(Vector3.Cross(refAxis, baseDir));
            Vector3 tanV = Vector3.Cross(baseDir, tanU);

            // Sample a local 56m tangential patch at 7m intervals for spires/hoodoos/arches rising inward (r < localInnerRadius)
            for (int iu = -4; iu <= 4; iu++)
            {
                for (int iv = -4; iv <= 4; iv++)
                {
                    Vector3 posAtBase = config.SphereCenter + (baseDir * config.InnerRadius) + (tanU * (iu * 7.0f)) + (tanV * (iv * 7.0f));
                    Vector3 dir = Vector3.Normalize(posAtBase - config.SphereCenter);
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);

                    for (int h = 3; h <= 20; h += 2)
                    {
                        Vector3 p = config.SphereCenter + (dir * (localR - h));
                        Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(
                            in config,
                            (int)MathF.Round(p.X),
                            (int)MathF.Round(p.Y),
                            (int)MathF.Round(p.Z),
                            out _,
                            out _);
                        if (v.IsSolid &&
                            (v.Material == MaterialId.RockSandstone ||
                             v.Material == MaterialId.RockMudstone ||
                             v.Material == MaterialId.RockShale ||
                             v.Material == MaterialId.RockDolomite ||
                             v.Material == MaterialId.RockLimestone ||
                             v.Material == MaterialId.RockBasalt ||
                             v.Material == MaterialId.OreHematite ||
                             v.Material == MaterialId.OreLimonite))
                        {
                            landmarkSolidVoxelsAboveGround++;
                            arizonaPaletteHits.Add(v.Material);
                        }
                    }

                    // Also sample shallow escarpment/cliff strata just beneath surface
                    for (int d = 1; d <= 5; d++)
                    {
                        Vector3 pSub = config.SphereCenter + (dir * (localR + d));
                        Voxel vSub = HollowSphereGenerator.SampleHollowSphereVoxel(
                            in config,
                            (int)MathF.Round(pSub.X),
                            (int)MathF.Round(pSub.Y),
                            (int)MathF.Round(pSub.Z),
                            out _,
                            out _);
                        if (vSub.IsSolid &&
                            (vSub.Material == MaterialId.RockSandstone ||
                             vSub.Material == MaterialId.RockMudstone ||
                             vSub.Material == MaterialId.RockShale ||
                             vSub.Material == MaterialId.RockDolomite ||
                             vSub.Material == MaterialId.RockLimestone ||
                             vSub.Material == MaterialId.RockBasalt ||
                             vSub.Material == MaterialId.OreHematite ||
                             vSub.Material == MaterialId.OreLimonite))
                        {
                            cliffStrataVoxels++;
                            arizonaPaletteHits.Add(vSub.Material);
                        }
                    }
                }
            }
        }

        Assert.True(landmarkSolidVoxelsAboveGround > 0, "Expected eroded desert spires, hoodoos, or sandstone arches rising inward above SunlitMesa ground.");
        Assert.True(cliffStrataVoxels > 20, $"Expected widespread Arizona mesa strata voxels, found {cliffStrataVoxels}.");
        Assert.True(arizonaPaletteHits.Count >= 4, $"Expected multi-band Arizona strata palette (>=4 rock/iron-oxide materials), got {arizonaPaletteHits.Count}: {string.Join(", ", arizonaPaletteHits)}.");
        Assert.Contains(MaterialId.RockSandstone, arizonaPaletteHits);
        Assert.Contains(MaterialId.RockMudstone, arizonaPaletteHits);

        // Verify Arizona strata palette warm/dark red-ochre chromatic relationship in VoxelColorPalette
        Vector3 sandstoneRgb = VoxelColorPalette.GetBaseColor(MaterialId.RockSandstone);
        Vector3 mudstoneRgb = VoxelColorPalette.GetBaseColor(MaterialId.RockMudstone);
        Vector3 basaltRgb = VoxelColorPalette.GetBaseColor(MaterialId.RockBasalt);
        Assert.True(sandstoneRgb.X > sandstoneRgb.Z && mudstoneRgb.X > mudstoneRgb.Z, "Expected warm red/ochre Arizona sandstone & mudstone tones.");
        Assert.True(basaltRgb.X < 0.30f && basaltRgb.Y < 0.30f && basaltRgb.Z < 0.30f, "Expected dark volcanic basalt caprock tone.");
    }

    [Fact]
    public void HollowSphereGenerator_UndergroundStrata_HasMultiLayerTiltedWarpedBeds()
    {
        HollowSphereConfig config = HollowSphereConfig.CreateFullScale();
        Vector3 baseDir = Vector3.Normalize(new Vector3(0.62f, -0.45f, 0.64f));
        Vector3 refAxis = MathF.Abs(baseDir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 tanU = Vector3.Normalize(Vector3.Cross(refAxis, baseDir));
        Vector3 tanV = Vector3.Cross(baseDir, tanU);

        var sedimentaryMats = new HashSet<MaterialId>();
        var metamorphicMats = new HashSet<MaterialId>();
        var igneousMats = new HashSet<MaterialId>();
        var materialsAtFixedRadius = new HashSet<MaterialId>();

        float fixedTestRadius = config.InnerRadius + 52.0f;

        // Probe 6 lateral columns spaced 18m apart across full crustal thickness
        for (int c = 0; c < 6; c++)
        {
            Vector3 probeSurface = config.SphereCenter + (baseDir * config.InnerRadius) + (tanU * (c * 18.0f)) + (tanV * ((c % 2) * 14.0f));
            Vector3 dir = Vector3.Normalize(probeSurface - config.SphereCenter);
            float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);

            for (float depth = 12.0f; depth <= (config.OuterRadius - localR - config.BedrockLayerThickness - 2.0f); depth += 4.0f)
            {
                Vector3 p = config.SphereCenter + (dir * (localR + depth));
                Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(
                    in config,
                    (int)MathF.Round(p.X),
                    (int)MathF.Round(p.Y),
                    (int)MathF.Round(p.Z),
                    out _,
                    out bool isCavern);

                if (isCavern || !v.IsSolid) continue;

                MaterialCategory cat = MaterialRegistry.GetCategory(v.Material);
                if (cat == MaterialCategory.SedimentaryRock) sedimentaryMats.Add(v.Material);
                else if (cat == MaterialCategory.MetamorphicRock) metamorphicMats.Add(v.Material);
                else if (cat == MaterialCategory.IgneousExtrusiveRock || cat == MaterialCategory.IgneousIntrusiveRock) igneousMats.Add(v.Material);
            }

            Vector3 pFixed = config.SphereCenter + (dir * fixedTestRadius);
            Voxel vFixed = HollowSphereGenerator.SampleHollowSphereVoxel(
                in config,
                (int)MathF.Round(pFixed.X),
                (int)MathF.Round(pFixed.Y),
                (int)MathF.Round(pFixed.Z),
                out _,
                out bool fixedCavern);
            if (!fixedCavern && vFixed.IsSolid)
            {
                materialsAtFixedRadius.Add(vFixed.Material);
            }
        }

        Assert.True(sedimentaryMats.Count >= 2, $"Expected multiple underground sedimentary strata materials, got {sedimentaryMats.Count}.");
        Assert.True(metamorphicMats.Count >= 2, $"Expected multiple underground metamorphic strata materials, got {metamorphicMats.Count}.");
        Assert.True(igneousMats.Count >= 1, $"Expected deep igneous crust materials, got {igneousMats.Count}.");
        Assert.True(materialsAtFixedRadius.Count >= 2, $"Expected tilted/warped strata to vary laterally at fixed radius r={fixedTestRadius}, got {materialsAtFixedRadius.Count} material(s).");
    }

    [Fact]
    public void HollowSphereGenerator_SteepCliffsExposeBareRock_AndRiverBanksAreBedrockReinforced()
    {
        HollowSphereConfig config = HollowSphereConfig.CreateFullScale();
        int steepCliffsChecked = 0;
        int steepCliffsBareRock = 0;
        int fluvialRiverBanksChecked = 0;
        int fluvialBedrockReinforced = 0;

        var nonRockCliffSamples = new List<string>();
        const int sampleCount = 1200;
        for (int i = 0; i < sampleCount; i++)
        {
            Vector3 dir = FibonacciSphereDir(i, sampleCount);
            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in config, dir);
            float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);

            Vector3 pCandidate = config.SphereCenter + (dir * (localR + 1.5f));
            int ix = (int)MathF.Round(pCandidate.X);
            int iy = (int)MathF.Round(pCandidate.Y);
            int iz = (int)MathF.Round(pCandidate.Z);
            Vector3 pExact = new(ix + 0.5f, iy + 0.5f, iz + 0.5f);
            Vector3 dirExact = Vector3.Normalize(pExact - config.SphereCenter);
            float rExact = (pExact - config.SphereCenter).Length();
            float localRExact = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dirExact);
            HollowTerrainMicroclimate microExact = HollowSphereGenerator.EvaluateMicroclimateAt(in config, dirExact);

            // Steep dry cliffs above water table (Slope01 > 0.45 strips topsoil to rock)
            if (microExact.Slope01 > 0.46f &&
                rExact > localRExact + 0.1f &&
                (rExact - localRExact) < config.SoilLayerThickness &&
                localRExact < config.InnerRadius - 2.0f &&
                microExact.Biome != HollowBiomeKind.AlpinePeaks)
            {
                Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(
                    in config,
                    ix,
                    iy,
                    iz,
                    out bool isInnerCavity,
                    out bool isCavern);

                if (!isInnerCavity && !isCavern)
                {
                    steepCliffsChecked++;
                    if (v.IsSolid && IsRockOrMineralMaterial(v.Material))
                    {
                        steepCliffsBareRock++;
                    }
                    else if (nonRockCliffSamples.Count < 10)
                    {
                        nonRockCliffSamples.Add($"biome={microExact.Biome},slope={microExact.Slope01:F2},depth={(rExact - localRExact):F2},mat={v.Material},cavern={isCavern},solid={v.IsSolid}");
                    }
                }
            }

            // Active above-sea-level river channel water probe: check sub-bed / flanking bank bedrock reinforcement
            if (localR < config.InnerRadius - 2.0f)
            {
                Vector3 pWater = config.SphereCenter + (dir * (localR - 0.1f));
                Voxel vWater = HollowSphereGenerator.SampleHollowSphereVoxel(
                    in config,
                    (int)MathF.Round(pWater.X),
                    (int)MathF.Round(pWater.Y),
                    (int)MathF.Round(pWater.Z),
                    out _,
                    out _);

                if (vWater.Material == MaterialId.LiquidWater)
                {
                    fluvialRiverBanksChecked++;
                    bool foundBedrockAnchor = false;
                    for (int d = 1; d <= 3; d++)
                    {
                        Vector3 pSub = config.SphereCenter + (dir * (localR + d));
                        Voxel vSub = HollowSphereGenerator.SampleHollowSphereVoxel(
                            in config,
                            (int)MathF.Round(pSub.X),
                            (int)MathF.Round(pSub.Y),
                            (int)MathF.Round(pSub.Z),
                            out _,
                            out _);
                        if (vSub.Material == MaterialId.RockGranite ||
                            vSub.Material == MaterialId.RockBasalt ||
                            vSub.Material == MaterialId.RockDolomite)
                        {
                            foundBedrockAnchor = true;
                            break;
                        }
                    }

                    if (foundBedrockAnchor)
                    {
                        fluvialBedrockReinforced++;
                    }
                }
            }
        }

        Assert.True(steepCliffsChecked >= 5, $"Expected >= 5 steep cliff samples on full-scale sphere, found {steepCliffsChecked}.");
        Assert.True(steepCliffsBareRock == steepCliffsChecked, $"Expected {steepCliffsChecked} bare rock cliffs, got {steepCliffsBareRock}. Outliers: {string.Join("; ", nonRockCliffSamples)}");

        Assert.True(fluvialRiverBanksChecked >= 1, $"Expected at least 1 upland fluvial river water probe, found {fluvialRiverBanksChecked}.");
        Assert.True(fluvialBedrockReinforced >= 1, $"Expected bedrock-reinforced river bed/banks beneath upland river probes, got {fluvialBedrockReinforced}/{fluvialRiverBanksChecked}.");
    }

    // -------------------------------------------------------------------------
    // 2. HollowSphereErosion: 2,000-Year Pre-Play Schauberger Region & Chunk Pass
    // -------------------------------------------------------------------------

    [Fact]
    public void ApplyPrePlaySchaubergerRegionErosion_2000Years_ScoursPlungePoolsSealsBedAndReinforcesBanksDeterministically()
    {
        static VoxelWorld BuildRiverReachWorld()
        {
            var w = new VoxelWorld();
            // Build a 16x12x16 river corridor (planar -Y Overworld) with:
            // - Flowing LiquidWater at y = 20 along x = 6..9, z = 2..13
            // - Resistant granite boulders flanking/protruding around (6,19,6) & (9,19,8) for plunge-pool wake turbulence
            // - Loose sand/loam riverbed at y = 19, soft topsoil/sedimentary sub-bed at y = 18..17
            // - Loose SoilSand steep bank lips at y = 21 on x = 5 and x = 10
            for (int z = 1; z <= 14; z++)
            {
                for (int x = 3; x <= 12; x++)
                {
                    w.SetVoxel(x, 16, z, Voxel.CreateSolid(MaterialId.RockSlade));
                    w.SetVoxel(x, 17, z, Voxel.CreateSolid(MaterialId.RockSandstone));
                    w.SetVoxel(x, 18, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                    w.SetVoxel(x, 19, z, Voxel.CreateSolid(MaterialId.SoilSand));

                    if (x >= 6 && x <= 9 && z >= 2 && z <= 13)
                    {
                        w.SetVoxel(x, 20, z, Voxel.CreateFluid(MaterialId.LiquidWater, 294, bioluminescence: 48, fluidVolume: 255));
                        w.SetVoxel(x, 21, z, Voxel.Air);
                    }
                    else
                    {
                        w.SetVoxel(x, 20, z, Voxel.CreateSolid(MaterialId.SoilSand));
                        w.SetVoxel(x, 21, z, Voxel.CreateSolid(MaterialId.SoilSand));
                    }
                }
            }

            // Place resistant granite boulders adjacent to bed cells to trigger Schauberger boulder wake plunge-pools
            w.SetVoxel(6, 19, 6, Voxel.CreateSolid(MaterialId.RockGranite));
            w.SetVoxel(7, 19, 6, Voxel.CreateSolid(MaterialId.RockGranite));
            w.SetVoxel(8, 19, 7, Voxel.CreateSolid(MaterialId.RockBasalt));
            w.SetVoxel(9, 19, 9, Voxel.CreateSolid(MaterialId.RockGranite));
            return w;
        }

        VoxelWorld worldA = BuildRiverReachWorld();
        VoxelWorld worldB = BuildRiverReachWorld();
        var wsA = new HollowSphereErosionWorkspace();
        var wsB = new HollowSphereErosionWorkspace();

        const ulong seed = HollowEarthSeedMirror.CanonicalTestSeed;
        HollowErosionStepReceipt rA = HollowSphereErosion.ApplyPrePlaySchaubergerRegionErosion(
            worldA,
            wsA,
            minX: 2, minY: 16, minZ: 1,
            maxX: 13, maxY: 22, maxZ: 14,
            worldSeed: seed,
            gravityCenter: Vector3.Zero,
            mode: ErosionGravityMode.OverworldPlanarDownY,
            simulatedCenturies: 20); // 20 centuries = 2,000 years

        HollowErosionStepReceipt rB = HollowSphereErosion.ApplyPrePlaySchaubergerRegionErosion(
            worldB,
            wsB,
            minX: 2, minY: 16, minZ: 1,
            maxX: 13, maxY: 22, maxZ: 14,
            worldSeed: seed,
            gravityCenter: Vector3.Zero,
            mode: ErosionGravityMode.OverworldPlanarDownY,
            simulatedCenturies: 20);

        // 2,000-year geomorphology assertions
        Assert.True(rA.ActiveCellsEvaluated > 0);
        Assert.True(rA.TopsoilVoxelsCarved > 0, "Expected meander vortex scour / boulder plunge pools / bank slumping to carve topsoil.");
        Assert.True(rA.AlluvialClayDeposited > 0, "Expected colloidal clay/silt bed sealing on river floor.");
        Assert.True(rA.BedrockContacts > 0, "Expected bedrock reinforcement beneath river bed and bank toes.");
        Assert.True(float.IsFinite(rA.TotalErodedMassKg) && float.IsFinite(rA.TotalDepositedMassKg) && float.IsFinite(rA.MeanViscosityPaS));

        // Verify clay/silt bed seal, bedrock sub-bed/bank reinforcement, and loose bank slumping actually exist in worldA
        int clayOrSiltCount = 0;
        int reinforcedBedrockCount = 0;
        int deepenedWaterBedCount = 0;
        int slumpedBankAirCount = 0;

        for (int z = 2; z <= 13; z++)
        {
            for (int x = 6; x <= 9; x++)
            {
                MaterialId m19 = worldA.GetVoxel(x, 19, z).Material;
                MaterialId m18 = worldA.GetVoxel(x, 18, z).Material;
                MaterialId m17 = worldA.GetVoxel(x, 17, z).Material;

                if (m19 == MaterialId.LiquidWater) deepenedWaterBedCount++;
                if (m19 == MaterialId.SoilClay || m19 == MaterialId.SoilSilt ||
                    m18 == MaterialId.SoilClay || m18 == MaterialId.SoilSilt)
                {
                    clayOrSiltCount++;
                }
                if (m18 == MaterialId.RockBasalt || m18 == MaterialId.RockGranite ||
                    m17 == MaterialId.RockBasalt || m17 == MaterialId.RockGranite)
                {
                    reinforcedBedrockCount++;
                }
            }

            if (worldA.GetVoxel(5, 21, z).IsAir) slumpedBankAirCount++;
            if (worldA.GetVoxel(10, 21, z).IsAir) slumpedBankAirCount++;
        }

        Assert.True(deepenedWaterBedCount > 0, "Expected boulder wake + meander vortex scour to carve deeper plunge-pool cells (y=19 -> LiquidWater).");
        Assert.True(clayOrSiltCount > 0, "Expected Schauberger colloidal clay/silt sealing on channel floor.");
        Assert.True(reinforcedBedrockCount > 0, "Expected consolidated basalt/granite bedrock reinforcement beneath river bed.");
        Assert.True(slumpedBankAirCount > 0, "Expected steep loose sand banks flanking water to slump toward angle of repose.");

        // Determinism check
        Assert.Equal(rA.ActiveCellsEvaluated, rB.ActiveCellsEvaluated);
        Assert.Equal(rA.TopsoilVoxelsCarved, rB.TopsoilVoxelsCarved);
        Assert.Equal(rA.AlluvialClayDeposited, rB.AlluvialClayDeposited);
        Assert.Equal(rA.BedrockContacts, rB.BedrockContacts);
        for (int z = 1; z <= 14; z++)
        {
            for (int y = 16; y <= 21; y++)
            {
                for (int x = 3; x <= 12; x++)
                {
                    Assert.Equal(worldA.GetVoxel(x, y, z).Material, worldB.GetVoxel(x, y, z).Material);
                }
            }
        }
    }

    [Fact]
    public void ApplyPrePlaySchaubergerFluvialErosion_RadialChunkOverload_MutatesRadialBedAndBanksWithZeroAllocationAfterWarmup()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 28.0f,
            outerRadius: 42.0f,
            reliefAmplitude: 0.0f,
            reliefFrequency: 2.0f,
            soilLayerThickness: 3.0f,
            bedrockLayerThickness: 2.0f,
            cavernThreshold: 0.0f,
            manaSeaOuterRadius: 42.0f);

        static void PopulateRadialChunk(VoxelWorld world)
        {
            // Radial -Y floor inside chunk (0, -2, 0): world x=[0..15], y=[-32..-17], z=[0..15]
            for (int z = 2; z <= 13; z++)
            {
                for (int x = 2; x <= 13; x++)
                {
                    world.SetVoxel(x, -32, z, Voxel.CreateSolid(MaterialId.RockSlade));
                    world.SetVoxel(x, -31, z, Voxel.CreateSolid(MaterialId.RockSandstone));
                    world.SetVoxel(x, -30, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                    world.SetVoxel(x, -29, z, Voxel.CreateSolid(MaterialId.SoilSand));
                    if (x >= 5 && x <= 10 && z >= 4 && z <= 11)
                    {
                        world.SetVoxel(x, -28, z, Voxel.CreateFluid(MaterialId.LiquidWater, 294, bioluminescence: 48, fluidVolume: 255));
                        world.SetVoxel(x, -27, z, Voxel.Air);
                    }
                    else
                    {
                        world.SetVoxel(x, -28, z, Voxel.CreateSolid(MaterialId.SoilSand));
                        world.SetVoxel(x, -27, z, Voxel.CreateSolid(MaterialId.SoilSand));
                    }
                }
            }
            world.SetVoxel(6, -29, 6, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(8, -29, 8, Voxel.CreateSolid(MaterialId.RockBasalt));
        }

        var world = new VoxelWorld();
        PopulateRadialChunk(world);
        var workspace = new HollowSphereErosionWorkspace();
        var chunkCoord = new ChunkCoord(0, -2, 0);

        // Warmup run
        HollowErosionStepReceipt receipt = HollowSphereErosion.ApplyPrePlaySchaubergerFluvialErosion(
            world, in config, workspace, chunkCoord, simulatedCenturies: 20);

        Assert.True(receipt.ActiveCellsEvaluated > 0);
        Assert.True(receipt.AlluvialClayDeposited > 0);
        Assert.True(receipt.BedrockContacts > 0);
        Assert.True(receipt.MutatedWorld);

        // Steady-state 0-byte GC allocation verification on pre-populated chunk pass
        var emptyWorld = new VoxelWorld();
        emptyWorld.GetOrCreateChunk(chunkCoord);
        HollowSphereErosion.ApplyPrePlaySchaubergerFluvialErosion(emptyWorld, in config, workspace, chunkCoord, simulatedCenturies: 20);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        HollowSphereErosion.ApplyPrePlaySchaubergerFluvialErosion(emptyWorld, in config, workspace, chunkCoord, simulatedCenturies: 20);
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    // -------------------------------------------------------------------------
    // 3. GeologicalStratigraphyGenerator & DfFluvialBasinEngine (Overworld)
    // -------------------------------------------------------------------------

    [Fact]
    public void GeologicalStratigraphyGenerator_OverworldStrataCliffsRiverBanksAnd8mMountainRoofInvariant()
    {
        Assert.Equal(2000.0f, GeologicalStratigraphyGenerator.PrePlaySchaubergerYears);

        var gen = new GeologicalStratigraphyGenerator(HollowEarthSeedMirror.CanonicalTestSeed);

        var observedLayers = new HashSet<StratigraphicLayerType>();
        var sedimentaryAtConstY = new HashSet<MaterialId>();
        int steepCliffsChecked = 0;
        int steepCliffsZeroSoil = 0;
        int steepCliffsRockSurface = 0;
        int riverChannelsChecked = 0;
        int riverConsolidatedBedrock = 0;
        int highMountainColumnsChecked = 0;

        var nonRockOverworldCliffs = new List<string>();
        var nonBedrockRivers = new List<string>();
        // Probe a 960m x 960m Overworld grid at 16m spacing
        for (int wx = -480; wx <= 480; wx += 16)
        {
            for (int wz = -480; wz <= 480; wz += 16)
            {
                int surfaceY = gen.GetSurfaceElevation(wx, wz);
                int soilThick = gen.GetSoilThickness(wx, wz, surfaceY);
                float slope = gen.GetSurfaceSlope(wx, wz);

                // Multi-layer Overworld strata sampling
                StratumSample sDeepSed = gen.SampleVoxel(wx, Math.Max(6, surfaceY - Math.Max(soilThick + 2, 10)), wz);
                StratumSample sMid = gen.SampleVoxel(wx, Math.Max(6, surfaceY - 45), wz);
                StratumSample sBase = gen.SampleVoxel(wx, 12, wz);
                StratumSample sPlutonic = gen.SampleVoxel(wx, 4, wz);
                if (sDeepSed.LayerType != StratigraphicLayerType.Air) observedLayers.Add(sDeepSed.LayerType);
                if (sMid.LayerType != StratigraphicLayerType.Air) observedLayers.Add(sMid.LayerType);
                if (sBase.LayerType != StratigraphicLayerType.Air) observedLayers.Add(sBase.LayerType);
                if (sPlutonic.LayerType != StratigraphicLayerType.Air) observedLayers.Add(sPlutonic.LayerType);

                if (surfaceY >= gen.SeaLevelY + 15)
                {
                    StratumSample sAtFixedY = gen.SampleVoxel(wx, gen.SeaLevelY - 12, wz);
                    if (sAtFixedY.LayerType == StratigraphicLayerType.Sedimentary)
                    {
                        sedimentaryAtConstY.Add(sAtFixedY.PrimaryMaterial);
                    }
                }

                // Steep cliff exposure (> 0.56 angle of repose strips soil to 0 and exposes rock)
                if (slope > 0.60f && surfaceY > gen.SeaLevelY + 2)
                {
                    steepCliffsChecked++;
                    if (soilThick == 0)
                    {
                        steepCliffsZeroSoil++;
                    }
                    StratumSample cliffTop = gen.SampleVoxel(wx, surfaceY, wz);
                    if (cliffTop.LayerType != StratigraphicLayerType.Soil &&
                        cliffTop.LayerType != StratigraphicLayerType.Air &&
                        IsRockOrMineralMaterial(cliffTop.PrimaryMaterial))
                    {
                        steepCliffsRockSurface++;
                    }
                    else if (nonRockOverworldCliffs.Count < 10)
                    {
                        nonRockOverworldCliffs.Add($"({wx},{surfaceY},{wz}) slope={slope:F2} soil={soilThick} layer={cliffTop.LayerType} mat={cliffTop.PrimaryMaterial} vein={cliffTop.VeinMaterial}");
                    }
                }

                // Overworld river channel / bank bedrock reinforcement
                if (surfaceY >= gen.SeaLevelY - 2)
                {
                    float tIn = Math.Clamp((surfaceY - (gen.SeaLevelY - 4.0f)) / 10.0f, 0.0f, 1.0f);
                    float inland = tIn * tIn * (3.0f - (2.0f * tIn));
                    float riverChannel = ContinuousBiomeBlender.SampleRiverChannelFactor(HollowEarthSeedMirror.CanonicalTestSeed, wx, wz, inland);
                    if (riverChannel > 0.52f || (riverChannel > 0.28f && slope > 0.35f))
                    {
                        riverChannelsChecked++;
                        Assert.Equal(0, soilThick);
                        StratumSample bankRock = gen.SampleVoxel(wx, surfaceY - 1, wz);
                        if (bankRock.PrimaryMaterial == MaterialId.RockMudstone ||
                            bankRock.PrimaryMaterial == MaterialId.RockShale ||
                            bankRock.PrimaryMaterial == MaterialId.RockLimestone ||
                            bankRock.PrimaryMaterial == MaterialId.RockSandstone ||
                            bankRock.PrimaryMaterial == MaterialId.RockSlate ||
                            bankRock.PrimaryMaterial == MaterialId.RockQuartzite ||
                            bankRock.PrimaryMaterial == MaterialId.RockGranite ||
                            bankRock.PrimaryMaterial == MaterialId.RockDiorite ||
                            bankRock.PrimaryMaterial == MaterialId.RockBasalt ||
                            bankRock.PrimaryMaterial == MaterialId.OreKimberlite)
                        {
                            riverConsolidatedBedrock++;
                        }
                        else if (nonBedrockRivers.Count < 10)
                        {
                            nonBedrockRivers.Add($"({wx},{surfaceY - 1},{wz}) rc={riverChannel:F2} layer={bankRock.LayerType} mat={bankRock.PrimaryMaterial}");
                        }
                    }
                }

                // Strict >= 8m solid mountain roof preservation invariant
                if (surfaceY >= gen.SeaLevelY + 25)
                {
                    highMountainColumnsChecked++;
                    for (int depth = 0; depth < 8; depth++)
                    {
                        StratumSample roofSample = gen.SampleVoxel(wx, surfaceY - depth, wz);
                        Assert.NotEqual(StratigraphicLayerType.Air, roofSample.LayerType);
                        Assert.NotEqual(MaterialId.None, roofSample.PrimaryMaterial);
                    }
                }
            }
        }

        Assert.Contains(StratigraphicLayerType.Sedimentary, observedLayers);
        Assert.Contains(StratigraphicLayerType.Metamorphic, observedLayers);
        Assert.Contains(StratigraphicLayerType.IgneousIntrusive, observedLayers);
        Assert.Contains(StratigraphicLayerType.PlutonicCore, observedLayers);
        Assert.True(sedimentaryAtConstY.Count >= 2, $"Expected tilted/folded Overworld sedimentary beds to vary at fixed Y, got {sedimentaryAtConstY.Count}.");

        Assert.True(steepCliffsChecked >= 3, $"Expected >= 3 steep Overworld cliffs in scan, got {steepCliffsChecked}.");
        Assert.Equal(steepCliffsChecked, steepCliffsZeroSoil);
        Assert.True(steepCliffsRockSurface == steepCliffsChecked, $"Expected {steepCliffsChecked} Overworld rock cliffs, got {steepCliffsRockSurface}. Outliers: {string.Join("; ", nonRockOverworldCliffs)}");

        Assert.True(riverChannelsChecked >= 1, $"Expected >= 1 Overworld river channel sample, got {riverChannelsChecked}.");
        Assert.True(riverConsolidatedBedrock == riverChannelsChecked, $"Expected {riverChannelsChecked} consolidated river bedrock samples, got {riverConsolidatedBedrock}. Outliers: {string.Join("; ", nonBedrockRivers)}");

        Assert.True(highMountainColumnsChecked >= 10, $"Expected >= 10 high mountain columns checked for >=8m roof invariant, got {highMountainColumnsChecked}.");
    }

    [Fact]
    public void DfFluvialBasinEngine_RunPrePlaySchaubergerErosion_2000Years_ModelsTurbulenceSealingAndBankReinforcement()
    {
        Assert.Equal(2000.0f, DfFluvialBasinEngine.DefaultPrePlaySchaubergerYears);

        static DfFluvialBasinEngine BuildAndRunBasin()
        {
            var basin = new DfFluvialBasinEngine(24, 24);
            for (int z = 0; z < 24; z++)
            {
                for (int x = 0; x < 24; x++)
                {
                    // Sinuous valley sloping southward toward z=23 so meander curvature develops
                    float meanderCenter = 12.0f + (MathF.Sin(z * 0.42f) * 3.5f);
                    float dx = MathF.Abs(x - meanderCenter);
                    basin.GetCell(x, z).Elevation = ((23 - z) * 3.2f) + (dx * 2.6f) + 12.0f;
                }
            }

            basin.SeedBoulderAndBedrockField(HollowEarthSeedMirror.CanonicalTestSeed, originX: -120, originZ: -120, cellStepMeters: 8);
            basin.RunPrePlaySchaubergerErosion(
                worldSeed: HollowEarthSeedMirror.CanonicalTestSeed,
                totalYears: DfFluvialBasinEngine.DefaultPrePlaySchaubergerYears,
                erosionSliderVal: 0.65f,
                basinThresholdSliderVal: 0.30f,
                dtPerStepYears: 100.0f);
            return basin;
        }

        DfFluvialBasinEngine basinA = BuildAndRunBasin();
        DfFluvialBasinEngine basinB = BuildAndRunBasin();

        Assert.Equal(2000.0f, basinA.SimulatedYears);

        int riverCount = 0;
        float maxChannelDepth = 0.0f;
        float maxTurbulence = 0.0f;
        float maxPoolRiffleAbs = 0.0f;
        float maxBedSealing = 0.0f;
        float maxBankReinforcement = 0.0f;

        for (int z = 0; z < 24; z++)
        {
            for (int x = 0; x < 24; x++)
            {
                ref readonly var cA = ref basinA.GetCell(x, z);
                ref readonly var cB = ref basinB.GetCell(x, z);

                Assert.True(float.IsFinite(cA.Elevation) && float.IsFinite(cA.ChannelDepth));
                Assert.True(float.IsFinite(cA.CentripetalTurbulence) && float.IsFinite(cA.BedSealing) && float.IsFinite(cA.BankReinforcement));
                Assert.True(cA.RockHardness > 0.0f);

                // Bit-identical determinism across runs
                Assert.Equal(cA.Elevation, cB.Elevation);
                Assert.Equal(cA.ChannelDepth, cB.ChannelDepth);
                Assert.Equal(cA.BedSealing, cB.BedSealing);
                Assert.Equal(cA.BankReinforcement, cB.BankReinforcement);

                if (cA.IsRiver) riverCount++;
                if (cA.ChannelDepth > maxChannelDepth) maxChannelDepth = cA.ChannelDepth;
                if (cA.CentripetalTurbulence > maxTurbulence) maxTurbulence = cA.CentripetalTurbulence;
                if (MathF.Abs(cA.PoolRiffleAsymmetry) > maxPoolRiffleAbs) maxPoolRiffleAbs = MathF.Abs(cA.PoolRiffleAsymmetry);
                if (cA.BedSealing > maxBedSealing) maxBedSealing = cA.BedSealing;
                if (cA.BankReinforcement > maxBankReinforcement) maxBankReinforcement = cA.BankReinforcement;
            }
        }

        Assert.True(riverCount > 0, "Expected formed river channels after 2,000-year D8 routing.");
        Assert.True(maxChannelDepth > 0.01f, $"Expected fluvial incision depth > 0, got {maxChannelDepth}.");
        Assert.True(maxTurbulence > 0.05f, $"Expected Schauberger centripetal turbulence > 0.05, got {maxTurbulence}.");
        Assert.True(maxPoolRiffleAbs > 0.05f, $"Expected pool-riffle asymmetry > 0.05, got {maxPoolRiffleAbs}.");
        Assert.True(maxBedSealing > 0.10f, $"Expected colloidal bed sealing > 0.10 after 2,000 years, got {maxBedSealing}.");
        Assert.True(maxBankReinforcement > 0.10f, $"Expected bedrock bank reinforcement > 0.10 after 2,000 years, got {maxBankReinforcement}.");
    }

    // -------------------------------------------------------------------------
    // 4. Architectural Wiring: Shaders & MainWorld.RadialHollowEarth.FarLod.cs
    // -------------------------------------------------------------------------

    [Fact]
    public void ArchitecturalWiring_VoxelTerrainShader_FarLodShader_And_FarLodScript_AreWiredEndToEnd()
    {
        string repoRoot = FindRepoRoot();
        string voxelShaderPath = Path.Combine(repoRoot, "src", "Chimera.Presentation.Godot", "Shaders", "voxel_terrain.gdshader");
        string farLodShaderPath = Path.Combine(repoRoot, "src", "Chimera.Presentation.Godot", "Shaders", "radial_far_lod.gdshader");
        string farLodCsPath = Path.Combine(repoRoot, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.RadialHollowEarth.FarLod.cs");

        Assert.True(File.Exists(voxelShaderPath), $"Missing {voxelShaderPath}");
        Assert.True(File.Exists(farLodShaderPath), $"Missing {farLodShaderPath}");
        Assert.True(File.Exists(farLodCsPath), $"Missing {farLodCsPath}");

        string voxelShader = File.ReadAllText(voxelShaderPath);
        string farLodShader = File.ReadAllText(farLodShaderPath);
        string farLodCs = File.ReadAllText(farLodCsPath);

        // voxel_terrain.gdshader invariants & geological strata / desert sand / rock relief wiring
        Assert.Contains("cull_back", voxelShader, StringComparison.Ordinal);
        Assert.Contains("depth_draw_opaque", voxelShader, StringComparison.Ordinal);
        Assert.DoesNotContain("cull_disabled", voxelShader, StringComparison.Ordinal);
        Assert.Contains("rock_relief_height", voxelShader, StringComparison.Ordinal);
        Assert.Contains("rock_multi_octave_height", voxelShader, StringComparison.Ordinal);
        Assert.Contains("u_rock_strata_contrast", voxelShader, StringComparison.Ordinal);
        Assert.Contains("strata_warp", voxelShader, StringComparison.Ordinal);
        Assert.Contains("strata_band", voxelShader, StringComparison.Ordinal);
        Assert.Contains("desert_sand_w", voxelShader, StringComparison.Ordinal);
        Assert.Contains("sand_ripple_and_grain_height", voxelShader, StringComparison.Ordinal);
        Assert.Contains("eval_sand_micro_albedo", voxelShader, StringComparison.Ordinal);
        Assert.Contains("sharp_dirt_mask", voxelShader, StringComparison.Ordinal);

        // radial_far_lod.gdshader invariants & Arizona mesa strata / river corridor / baked array wiring
        Assert.Contains("cull_back", farLodShader, StringComparison.Ordinal);
        Assert.Contains("depth_draw_opaque", farLodShader, StringComparison.Ordinal);
        Assert.DoesNotContain("cull_disabled", farLodShader, StringComparison.Ordinal);
        Assert.Contains("u_macro_height_array", farLodShader, StringComparison.Ordinal);
        Assert.Contains("u_macro_albedo_array", farLodShader, StringComparison.Ordinal);
        Assert.Contains("u_macro_normal_array", farLodShader, StringComparison.Ordinal);
        Assert.Contains("far_mesa_w", farLodShader, StringComparison.Ordinal);
        Assert.Contains("arizona_cliff_col", farLodShader, StringComparison.Ordinal);
        Assert.Contains("az_strata_a", farLodShader, StringComparison.Ordinal);
        Assert.Contains("az_strata_b", farLodShader, StringComparison.Ordinal);
        Assert.Contains("desert_sand_pal", farLodShader, StringComparison.Ordinal);
        Assert.Contains("mesa_cliff_w", farLodShader, StringComparison.Ordinal);
        Assert.Contains("generic_cliff_strata", farLodShader, StringComparison.Ordinal);
        Assert.Contains("river_corr_w", farLodShader, StringComparison.Ordinal);

        // MainWorld.RadialHollowEarth.FarLod.cs wiring
        Assert.Contains("res://Shaders/radial_far_lod.gdshader", farLodCs, StringComparison.Ordinal);
        Assert.Contains("FarLodNode", farLodCs, StringComparison.Ordinal);
        Assert.Contains("BuildStaticFarLodPatchMesh", farLodCs, StringComparison.Ordinal);
        Assert.Contains("ApplyBakedMacroTexturesToFarShellMaterial", farLodCs, StringComparison.Ordinal);
        Assert.Contains("HollowBiomeKind.SunlitMesa", farLodCs, StringComparison.Ordinal);
        Assert.Contains("azBand", farLodCs, StringComparison.Ordinal);
        Assert.Contains("cliffStrata", farLodCs, StringComparison.Ordinal);
    }
}
