using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class MoonstoneDewCondenserEngineTests
{
    private static void PopulateSporeMistCavernSite(
        VoxelWorld world,
        Vector3 position,
        Vector3 draftDir,
        ushort ambientTempK = 285,
        float sporeMoisture01 = 0.90f,
        bool includeWaterPool = true,
        bool includeSporeFlora = true)
    {
        int ix = (int)MathF.Floor(position.X);
        int iy = (int)MathF.Floor(position.Y);
        int iz = (int)MathF.Floor(position.Z);

        // Cavern floor and 3D mist sampling envelope (dx,dz in {-2,0,2}, dy in {0..3})
        Voxel cavernAir = new(MaterialId.None, ambientTempK, 0, VoxelFlags.Transparent, 0, 0);
        for (int dz = -2; dz <= 2; dz++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                world.SetVoxel(ix + dx, iy - 1, iz + dz, Voxel.CreateSolid(MaterialId.RockBasalt, ambientTempK));
                for (int dy = 0; dy <= 3; dy++)
                {
                    world.SetVoxel(ix + dx, iy + dy, iz + dz, cavernAir);
                }
            }
        }

        if (includeSporeFlora)
        {
            MaterialId[] fungalMats =
            {
                MaterialId.FloraSporeCap,
                MaterialId.FloraBioluminescentFungus,
                MaterialId.FloraPlumpHelmet,
                MaterialId.WoodTowerCap
            };

            int idx = 0;
            for (int dz = -2; dz <= 2; dz += 2)
            {
                for (int dx = -2; dx <= 2; dx += 2)
                {
                    if (dx == 0 && dz == 0)
                    {
                        continue;
                    }

                    MaterialId mat = fungalMats[idx++ % fungalMats.Length];
                    world.SetVoxel(
                        ix + dx,
                        iy,
                        iz + dz,
                        Voxel.CreateSolid(mat, ambientTempK).WithMoisture(sporeMoisture01));
                    world.SetVoxel(
                        ix + dx,
                        iy + 1,
                        iz + dz,
                        Voxel.CreateSolid(mat, ambientTempK).WithMoisture(sporeMoisture01));
                }
            }
        }

        if (includeWaterPool)
        {
            world.SetVoxel(
                ix,
                iy,
                iz,
                Voxel.CreateFluid(MaterialId.LiquidWater, ambientTempK, fluidVolume: 220).WithMoisture(1.0f));
            world.SetVoxel(
                ix + 2,
                iy + 2,
                iz,
                Voxel.CreateFluid(MaterialId.LiquidWater, ambientTempK, fluidVolume: 200).WithMoisture(1.0f));
        }

        // Ensure cistern outfall cell is unobstructed Air on top of solid rock
        Vector3 flatDraft = new(draftDir.X, 0.0f, draftDir.Z);
        Vector3 safeDraft = flatDraft.LengthSquared() > 1e-6f ? Vector3.Normalize(flatDraft) : Vector3.UnitX;
        Vector3 outfall = position + (safeDraft * 2.15f) - new Vector3(0.0f, 0.45f, 0.0f);
        int ox = (int)MathF.Floor(outfall.X);
        int oy = (int)MathF.Floor(outfall.Y);
        int oz = (int)MathF.Floor(outfall.Z);
        world.SetVoxel(ox, oy - 1, oz, Voxel.CreateSolid(MaterialId.RockBasalt, ambientTempK));
        world.SetVoxel(ox, oy, oz, Voxel.Air);
    }

    [Fact]
    public void AnalyticalHelpers_AndRegistrationBounds_AreDeterministicAndSafe()
    {
        float dewDry = MoonstoneDewCondenserEngine.ComputeDewPointTempK(285.15f, 0.25f);
        float dewHumid = MoonstoneDewCondenserEngine.ComputeDewPointTempK(285.15f, 0.88f);
        float dewNaN = MoonstoneDewCondenserEngine.ComputeDewPointTempK(float.NaN, float.NaN);

        Assert.True(dewHumid > dewDry);
        Assert.True(dewHumid <= 285.15f);
        Assert.True(float.IsFinite(dewNaN) &&
                    dewNaN >= MoonstoneDewCondenserEngine.MinTempK &&
                    dewNaN <= MoonstoneDewCondenserEngine.MaxTempK);

        float vaporCold = MoonstoneDewCondenserEngine.ComputeSaturationVaporDensityGM3(270.0f);
        float vaporWarm = MoonstoneDewCondenserEngine.ComputeSaturationVaporDensityGM3(295.0f);
        float vaporNaN = MoonstoneDewCondenserEngine.ComputeSaturationVaporDensityGM3(float.NaN);

        Assert.True(vaporWarm > vaporCold);
        Assert.True(float.IsFinite(vaporNaN) && vaporNaN >= 0.2f);

        var engine = new MoonstoneDewCondenserEngine();
        uint badId = engine.RegisterCondenser(
            new Vector3(float.NaN, 5.0f, float.PositiveInfinity),
            new Vector3(0.0f, 99.0f, 0.0f),
            MoonstoneCondenserKind.SilverMistWeaveTower,
            plateAreaM2: 999.0f,
            cisternCapacityLiters: 5.0f,
            weaveAperture01: 4.0f,
            moonstoneChillPower01: -2.0f,
            initialCisternLiters: 900.0f,
            drainValveOpen: true);

        Assert.NotEqual(0u, badId);
        Assert.True(engine.TryGetNode(badId, out MoonstoneDewCondenserNode clamped));
        Assert.Equal(Vector3.UnitX, clamped.PrevailingDraftDir);
        Assert.Equal(MoonstoneDewCondenserEngine.MaxPlateAreaM2, clamped.PlateAreaM2);
        Assert.Equal(MoonstoneDewCondenserEngine.MinCisternCapacityLiters, clamped.CisternCapacityLiters);
        Assert.Equal(1.0f, clamped.WeaveAperture01);
        Assert.Equal(0.0f, clamped.MoonstoneChillPower01);
        Assert.Equal(MoonstoneDewCondenserEngine.MinCisternCapacityLiters, clamped.CisternVolumeLiters);
        Assert.Equal(1, clamped.CisternDrainValveOpen);

        Vector3 plateWeavePos = MoonstoneDewCondenserEngine.ComputeMistWeavePosition(
            new MoonstoneDewCondenserNode { Position = Vector3.Zero, Kind = MoonstoneCondenserKind.MoonstonePlateArray });
        Vector3 towerWeavePos = MoonstoneDewCondenserEngine.ComputeMistWeavePosition(in clamped);
        Assert.True(towerWeavePos.Y > plateWeavePos.Y);

        Assert.False(engine.SetWeaveAperture(badId, float.NaN));
        Assert.False(engine.SetMoonstoneChill(badId, float.NegativeInfinity));
        Assert.Equal(0, engine.SetAllWeaveApertures(float.NaN));
        Assert.Equal(0.0f, engine.DrainCistern(badId, float.NaN));
        Assert.False(engine.TriggerDefrost(9999u));
        Assert.False(engine.CleanMistWeave(9999u));
        Assert.False(engine.SetCisternDrainValve(9999u, false));

        for (int i = 1; i < MoonstoneDewCondenserEngine.MaxCondensers; i++)
        {
            uint extraId = engine.RegisterCondenser(new Vector3(i * 4.0f, 5.0f, 0.0f), Vector3.UnitZ);
            Assert.NotEqual(0u, extraId);
        }

        Assert.Equal(MoonstoneDewCondenserEngine.MaxCondensers, engine.CondenserCount);
        Assert.Equal(0u, engine.RegisterCondenser(new Vector3(100.0f, 5.0f, 0.0f), Vector3.UnitX));

        engine.Reset();
        Assert.Equal(0, engine.CondenserCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.CondenserCount);
    }

    [Fact]
    public void LunarChillSubCooling_Nucleation_AndSilverMeshApertureScaling_WorkAsExpected()
    {
        var world = new VoxelWorld();
        var engine = new MoonstoneDewCondenserEngine();

        Vector3 pColdOpen = new(6.5f, 6.0f, 6.5f);
        Vector3 pWarmTight = new(20.5f, 6.0f, 6.5f);
        Vector3 pTowerFull = new(6.5f, 6.0f, 20.5f);

        PopulateSporeMistCavernSite(world, pColdOpen, Vector3.UnitX, ambientTempK: 286, sporeMoisture01: 0.92f);
        PopulateSporeMistCavernSite(world, pWarmTight, Vector3.UnitX, ambientTempK: 286, sporeMoisture01: 0.92f);
        PopulateSporeMistCavernSite(world, pTowerFull, Vector3.UnitZ, ambientTempK: 286, sporeMoisture01: 0.92f);

        uint idChilled = engine.RegisterCondenser(
            pColdOpen,
            Vector3.UnitX,
            MoonstoneCondenserKind.MoonstonePlateArray,
            plateAreaM2: 6.0f,
            weaveAperture01: 1.0f,
            moonstoneChillPower01: 0.92f,
            initialCisternLiters: 0.0f);

        uint idUnchilled = engine.RegisterCondenser(
            pWarmTight,
            Vector3.UnitX,
            MoonstoneCondenserKind.MoonstonePlateArray,
            plateAreaM2: 6.0f,
            weaveAperture01: 0.0f,
            moonstoneChillPower01: 0.0f,
            initialCisternLiters: 0.0f);

        uint idTower = engine.RegisterCondenser(
            pTowerFull,
            Vector3.UnitZ,
            MoonstoneCondenserKind.SilverMistWeaveTower,
            plateAreaM2: 6.0f,
            weaveAperture01: 1.0f,
            moonstoneChillPower01: 0.50f,
            initialCisternLiters: 0.0f);

        MoonstoneDewCondenserSnapshotFrame frame = default;
        for (ulong t = 1; t <= 180; t++)
        {
            frame = engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world);
        }

        Assert.True(engine.TryGetNode(idChilled, out MoonstoneDewCondenserNode chilled));
        Assert.True(engine.TryGetNode(idUnchilled, out MoonstoneDewCondenserNode unchilled));
        Assert.True(engine.TryGetNode(idTower, out MoonstoneDewCondenserNode tower));

        Assert.True(chilled.PlateSurfaceTempK < chilled.DewPointTempK);
        Assert.True(chilled.DewPointMarginC > 0.0f);
        Assert.True(chilled.VaporSupersaturation01 > 0.0f);
        Assert.True(chilled.NucleationRateKgPerSec > unchilled.NucleationRateKgPerSec);
        Assert.True(chilled.DripTrickleLitersPerSec > 0.035f);
        Assert.True(chilled.TotalHarvestedLiters > 0.5f);
        Assert.Equal(MoonstoneCondenserStatus.Trickling, chilled.Status);

        Assert.Equal(MoonstoneCondenserStatus.IdleDry, unchilled.Status);
        Assert.Equal(0.0f, unchilled.NucleationRateKgPerSec);
        Assert.True(frame.TricklingCount >= 2);

        // Reducing SilverMistWeaveTower aperture scales down mist capture & nucleation
        float nucleationFullAperture = tower.NucleationRateKgPerSec;
        Assert.True(engine.SetWeaveAperture(idTower, 0.15f));
        engine.UpdateSimulation(181, MoonstoneDewCondenserEngine.FixedDeltaTime, world);
        Assert.True(engine.TryGetNode(idTower, out MoonstoneDewCondenserNode towerPinched));
        Assert.True(towerPinched.NucleationRateKgPerSec < nucleationFullAperture);

        // Increasing Moonstone chill on previously unchilled plate cools it below dew point
        Assert.True(engine.SetMoonstoneChill(idUnchilled, 0.95f));
        for (ulong t = 182; t <= 360; t++)
        {
            engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world);
        }
        Assert.True(engine.TryGetNode(idUnchilled, out MoonstoneDewCondenserNode newlyChilled));
        Assert.True(newlyChilled.PlateSurfaceTempK < newlyChilled.DewPointTempK);
        Assert.True(newlyChilled.NucleationRateKgPerSec > 0.01f);

        Assert.Equal(3, engine.SetAllWeaveApertures(0.75f));
        Assert.True(engine.TryGetNode(idChilled, out MoonstoneDewCondenserNode afterAll));
        Assert.Equal(0.75f, afterAll.WeaveAperture01, precision: 4);
    }

    [Fact]
    public void FrostChokeAccretion_SuppressesTrickle_AndTriggerDefrostRestoresCondensation()
    {
        var world = new VoxelWorld();
        var engine = new MoonstoneDewCondenserEngine();

        Vector3 sitePos = new(8.5f, 6.0f, 8.5f);
        PopulateSporeMistCavernSite(world, sitePos, Vector3.UnitX, ambientTempK: 271, sporeMoisture01: 0.95f);

        uint id = engine.RegisterCondenser(
            sitePos,
            Vector3.UnitX,
            MoonstoneCondenserKind.MoonstonePlateArray,
            plateAreaM2: 7.0f,
            weaveAperture01: 0.90f,
            moonstoneChillPower01: 1.0f,
            initialCisternLiters: 0.0f);

        MoonstoneDewCondenserSnapshotFrame frame = default;
        for (ulong t = 1; t <= 6000; t++)
        {
            frame = engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world);
        }

        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode choked));
        Assert.True(choked.PlateSurfaceTempK < MoonstoneDewCondenserEngine.FreshWaterFreezeTempK);
        Assert.True(choked.FrostAccretion01 >= MoonstoneDewCondenserEngine.FrostChokeThreshold01);
        Assert.True(choked.IsFrostChoked);
        Assert.Equal(MoonstoneCondenserStatus.FrostChoked, choked.Status);
        Assert.Equal(1, frame.FrostChokedCount);

        float chokedTrickle = choked.DripTrickleLitersPerSec;

        Assert.True(engine.TriggerDefrost(id));
        for (ulong t = 6001; t <= 6031; t++)
        {
            frame = engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world);
        }

        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode defrosted));
        Assert.False(defrosted.IsFrostChoked);
        Assert.True(defrosted.FrostAccretion01 < 0.05f);
        Assert.True(defrosted.PlateSurfaceTempK >= MoonstoneDewCondenserEngine.FreshWaterFreezeTempK);
        Assert.True(defrosted.DripTrickleLitersPerSec > chokedTrickle);
        Assert.Equal(0, frame.FrostChokedCount);
        Assert.Equal(1, engine.DefrostAll());
    }

    [Fact]
    public void WeaveFouling_DegradesPorosity_AndCleanMistWeaveRestoresPorosity()
    {
        var world = new VoxelWorld();
        var fluxBus = new CausalFluxBus();
        var engine = new MoonstoneDewCondenserEngine();
        engine.AttachFluxBus(fluxBus);

        Vector3 sitePos = new(10.5f, 6.0f, 10.5f);
        PopulateSporeMistCavernSite(world, sitePos, Vector3.UnitX, ambientTempK: 287, sporeMoisture01: 0.95f);

        uint id = engine.RegisterCondenser(
            sitePos,
            Vector3.UnitX,
            MoonstoneCondenserKind.SilverMistWeaveTower,
            plateAreaM2: 8.0f,
            weaveAperture01: 1.0f,
            moonstoneChillPower01: 0.70f,
            initialCisternLiters: 0.0f);

        engine.UpdateSimulation(1, MoonstoneDewCondenserEngine.FixedDeltaTime, world, fluxBus: fluxBus);
        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode cleanNode));
        Vector3 weavePos = MoonstoneDewCondenserEngine.ComputeMistWeavePosition(in cleanNode);

        MoonstoneDewCondenserSnapshotFrame frame = default;
        for (ulong t = 2; t <= 420; t++)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(weavePos, 15.0f, 6.0f, t, CausalFluxKind.KineticShockwave, 1));
            fluxBus.Emit(CausalFluxQuantum.Create(weavePos, 12.0f, 6.0f, t, CausalFluxKind.SeismicStrain, 2));
            frame = engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world, fluxBus: fluxBus);
        }

        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode fouled));
        Assert.True(fouled.WeavePorosity01 <= MoonstoneDewCondenserEngine.WeaveFouledThreshold01);
        Assert.True(fouled.IsWeaveFouled);
        Assert.Equal(MoonstoneCondenserStatus.WeaveFouled, fouled.Status);
        Assert.Equal(1, frame.WeaveFouledCount);

        float fouledNucleation = fouled.NucleationRateKgPerSec;

        fluxBus.Clear();
        Assert.True(engine.CleanMistWeave(id));
        frame = engine.UpdateSimulation(421, MoonstoneDewCondenserEngine.FixedDeltaTime, world, fluxBus: fluxBus);

        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode cleaned));
        Assert.Equal(1.0f, cleaned.WeavePorosity01, precision: 4);
        Assert.False(cleaned.IsWeaveFouled);
        Assert.True(cleaned.NucleationRateKgPerSec > fouledNucleation);
        Assert.Equal(0, frame.WeaveFouledCount);
        Assert.Equal(1, engine.CleanAllMistWeaves());
    }

    [Fact]
    public void CisternFilling_DrainValve_DirectDrain_AndHydrologyOverflowCoupling_WorkEndToEnd()
    {
        var world = new VoxelWorld();
        var hydrology = new DfPressurizedHydrologyEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new MoonstoneDewCondenserEngine();

        engine.AttachHydrology(hydrology);
        engine.AttachFluxBus(fluxBus);

        Vector3 sitePos = new(8.5f, 6.0f, 8.5f);
        PopulateSporeMistCavernSite(world, sitePos, Vector3.UnitX, ambientTempK: 288, sporeMoisture01: 0.96f);

        uint id = engine.RegisterCondenser(
            sitePos,
            Vector3.UnitX,
            MoonstoneCondenserKind.SilverMistWeaveTower,
            plateAreaM2: 4.5f,
            cisternCapacityLiters: 120.0f,
            weaveAperture01: 1.0f,
            moonstoneChillPower01: 0.85f,
            initialCisternLiters: 119.0f,
            drainValveOpen: false);

        MoonstoneDewCondenserSnapshotFrame frame = default;
        for (ulong t = 1; t <= 600; t++)
        {
            hydrology.Step(t);
            frame = engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world, hydrology, fluxBus);
        }

        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode fullNode));
        Assert.Equal(MoonstoneCondenserStatus.CisternFull, fullNode.Status);
        Assert.True(fullNode.CisternFill01 >= 0.995f);
        Assert.True(fullNode.OverflowEventCount >= 1u);
        Assert.True(fullNode.CisternOverflowLitersPerSec > 0.08f);
        Assert.Equal(1, frame.CisternFullCount);
        Assert.True(frame.TotalOverflowEvents >= 1u);
        Assert.True(fluxBus.TotalEmittedCount > 0UL);

        // Verify overflow coupled into VoxelWorld LiquidWater and DfPressurizedHydrologyEngine at outfall
        Vector3 outfall = MoonstoneDewCondenserEngine.ComputeCisternOutfallPosition(in fullNode);
        int ox = (int)MathF.Floor(outfall.X);
        int oy = (int)MathF.Floor(outfall.Y);
        int oz = (int)MathF.Floor(outfall.Z);

        Voxel outVox = world.GetVoxel(ox, oy, oz);
        Assert.Equal(MaterialId.LiquidWater, outVox.Material);
        Assert.True(outVox.FluidVolume > 0);

        Assert.True(hydrology.TryGetCellSample(ox, oy, oz, out DfPressurizedFluidCell outCell));
        Assert.True(outCell.WaterDepth > 0);
        Assert.True(outCell.PressureHeadKPa > 0.0f);
        Assert.True(outCell.FlowVelocityX > 0.0f);

        // Close mist-weave aperture, idle lunar chill, and open sluice-gate drain valve to confirm cistern level draws down
        Assert.True(engine.SetWeaveAperture(id, 0.0f));
        Assert.True(engine.SetMoonstoneChill(id, 0.0f));
        Assert.True(engine.SetCisternDrainValve(id, true));
        for (ulong t = 601; t <= 1200; t++)
        {
            hydrology.Step(t);
            engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world, hydrology, fluxBus);
        }

        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode valved));
        Assert.True(valved.CisternVolumeLiters < fullNode.CisternVolumeLiters);
        Assert.True(valved.TotalDrainedLiters > 10.0f);

        // Direct DrainCistern call withdraws requested liters and updates totals
        float beforeDirectDrain = valved.CisternVolumeLiters;
        float withdrawn = engine.DrainCistern(id, 15.0f);
        Assert.Equal(15.0f, withdrawn, precision: 3);
        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode afterDirect));
        Assert.Equal(beforeDirectDrain - 15.0f, afterDirect.CisternVolumeLiters, precision: 3);

        // DrainAllCisterns empties remaining cistern volume
        float remaining = engine.DrainAllCisterns();
        Assert.True(remaining > 0.0f);
        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode emptied));
        Assert.Equal(0.0f, emptied.CisternVolumeLiters, precision: 3);
        Assert.Equal(1, engine.SetAllCisternDrainValves(false));
    }

    [Fact]
    public void VoxelWorldSporeHumidityCoupling_AndCausalFluxBusInteraction_ArePhysicallyConsistent()
    {
        var world = new VoxelWorld();
        var hydrology = new DfPressurizedHydrologyEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new MoonstoneDewCondenserEngine();

        Vector3 sitePos = new(8.5f, 6.0f, 8.5f);
        PopulateSporeMistCavernSite(world, sitePos, Vector3.UnitX, ambientTempK: 286, sporeMoisture01: 0.72f, includeWaterPool: false);

        int ix = (int)MathF.Floor(sitePos.X);
        int iy = (int)MathF.Floor(sitePos.Y);
        int iz = (int)MathF.Floor(sitePos.Z);
        float initialSporeMoisture = world.GetVoxel(ix - 2, iy, iz - 2).Sliders.MoistureSlider;

        uint id = engine.RegisterCondenser(
            sitePos,
            Vector3.UnitX,
            MoonstoneCondenserKind.SilverMistWeaveTower,
            plateAreaM2: 10.0f,
            weaveAperture01: 1.0f,
            moonstoneChillPower01: 0.85f,
            initialCisternLiters: 0.0f);

        for (ulong t = 1; t <= 240; t++)
        {
            engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world, hydrology, fluxBus);
        }

        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode coupled));
        Assert.True(coupled.CoupledVoxelsSampled > 0);
        Assert.True(coupled.CoupledDfCellsSampled > 0);
        Assert.True(coupled.TotalSporeMoistureDrawnKg > 0.1f);
        Assert.True(fluxBus.TotalEmittedCount > 0UL);

        // At least one neighboring spore voxel had its moisture depleted by mist harvesting
        bool anySporeDepleted = false;
        for (int dz = -2; dz <= 2 && !anySporeDepleted; dz += 2)
        {
            for (int dy = 0; dy <= 2 && !anySporeDepleted; dy++)
            {
                for (int dx = -2; dx <= 2; dx += 2)
                {
                    if (dx == 0 && dz == 0)
                    {
                        continue;
                    }
                    Voxel v = world.GetVoxel(ix + dx, iy + dy, iz + dz);
                    if (v.Material == MaterialId.FloraSporeCap ||
                        v.Material == MaterialId.FloraBioluminescentFungus ||
                        v.Material == MaterialId.FloraPlumpHelmet ||
                        v.Material == MaterialId.WoodTowerCap)
                    {
                        if (v.Sliders.MoistureSlider < initialSporeMoisture)
                        {
                            anySporeDepleted = true;
                            break;
                        }
                    }
                }
            }
        }
        Assert.True(anySporeDepleted);

        // Thermal flux warms plate & cavern, while HydrologyPressure flux elevates cavern humidity
        float tempBeforeThermal = coupled.AmbientCavernTempK;
        Vector3 weavePos = MoonstoneDewCondenserEngine.ComputeMistWeavePosition(in coupled);
        for (ulong t = 241; t <= 320; t++)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(weavePos, 5.0f, 6.0f, t, CausalFluxKind.Thermal, 1));
            fluxBus.Emit(CausalFluxQuantum.Create(sitePos, 4.0f, 6.0f, t, CausalFluxKind.HydrologyPressure, 2));
            engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world, hydrology, fluxBus);
        }

        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode heated));
        Assert.True(heated.AmbientCavernTempK > tempBeforeThermal);

        // Parched spore bed transitions node into SporeParched status
        fluxBus.Clear();
        PopulateSporeMistCavernSite(world, sitePos, Vector3.UnitX, ambientTempK: 286, sporeMoisture01: 0.04f, includeWaterPool: false);
        for (ulong t = 321; t <= 900; t++)
        {
            engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world, hydrology, fluxBus);
        }

        Assert.True(engine.TryGetNode(id, out MoonstoneDewCondenserNode parched));
        Assert.True(parched.SporeHumidityReserve01 <= MoonstoneDewCondenserEngine.SporeParchedThreshold01);
        Assert.Equal(MoonstoneCondenserStatus.SporeParched, parched.Status);
    }

    [Fact]
    public void DoubleBufferedSnapshot_PublishesAlternatingLockFreeBuffersAccurately()
    {
        var world = new VoxelWorld();
        var engine = new MoonstoneDewCondenserEngine();

        MoonstoneDewCondenserSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.True(initial.Initialized);
        Assert.Equal(0, initial.CondenserCount);

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(18.5f, 6.0f, 6.5f);
        PopulateSporeMistCavernSite(world, p1, Vector3.UnitX, ambientTempK: 286, sporeMoisture01: 0.90f);
        PopulateSporeMistCavernSite(world, p2, Vector3.UnitZ, ambientTempK: 286, sporeMoisture01: 0.90f);

        uint id1 = engine.RegisterCondenser(p1, Vector3.UnitX, MoonstoneCondenserKind.MoonstonePlateArray, weaveAperture01: 0.90f);
        uint id2 = engine.RegisterCondenser(p2, Vector3.UnitZ, MoonstoneCondenserKind.SilverMistWeaveTower, weaveAperture01: 0.50f);

        MoonstoneDewCondenserSnapshotFrame frame1 = engine.UpdateSimulation(1, MoonstoneDewCondenserEngine.FixedDeltaTime, world);
        MoonstoneDewCondenserSnapshot snap1 = engine.SnapshotBuffer.Current;

        Assert.NotSame(initial, snap1);
        Assert.True(snap1.Initialized);
        Assert.Equal(2, snap1.CondenserCount);
        Assert.Equal(frame1.MicroTickIndex, snap1.Frame.MicroTickIndex);
        Assert.Equal(0.70f, snap1.MeanWeaveAperture01, precision: 4);
        Assert.Equal(id1, snap1.Nodes[0].NodeId);
        Assert.Equal(id2, snap1.Nodes[1].NodeId);

        MoonstoneDewCondenserSnapshotFrame frame2 = engine.UpdateSimulation(2, MoonstoneDewCondenserEngine.FixedDeltaTime, world);
        MoonstoneDewCondenserSnapshot snap2 = engine.SnapshotBuffer.Current;

        Assert.Same(initial, snap2);
        Assert.NotSame(snap1, snap2);
        Assert.Equal(frame2.MicroTickIndex, snap2.Frame.MicroTickIndex);
        Assert.Equal(2, snap2.CondenserCount);

        var external = new MoonstoneDewCondenserSnapshot();
        engine.CaptureSnapshot(external);
        Assert.True(external.Initialized);
        Assert.Equal(2, external.CondenserCount);
        Assert.Equal(frame2.TotalNucleationKgPerSec, external.Frame.TotalNucleationKgPerSec);
        Assert.Equal(snap2.MeanWeaveAperture01, external.MeanWeaveAperture01, precision: 4);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytesAndProducesFiniteTelemetry()
    {
        var world = new VoxelWorld();
        var hydrology = new DfPressurizedHydrologyEngine(28, 16, 28);
        var fluxBus = new CausalFluxBus();
        var engine = new MoonstoneDewCondenserEngine();
        var externalSnapshot = new MoonstoneDewCondenserSnapshot();

        engine.AttachHydrology(hydrology);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(4.5f, 7.0f, 4.5f);
        Vector3 p2 = new(21.5f, 7.0f, 4.5f);
        Vector3 p3 = new(4.5f, 7.0f, 21.5f);
        Vector3 p4 = new(21.5f, 7.0f, 21.5f);

        PopulateSporeMistCavernSite(world, p1, Vector3.UnitX, ambientTempK: 286, sporeMoisture01: 0.92f);
        PopulateSporeMistCavernSite(world, p2, -Vector3.UnitX, ambientTempK: 276, sporeMoisture01: 0.85f);
        PopulateSporeMistCavernSite(world, p3, -Vector3.UnitZ, ambientTempK: 289, sporeMoisture01: 0.95f);
        PopulateSporeMistCavernSite(world, p4, Vector3.UnitZ, ambientTempK: 283, sporeMoisture01: 0.78f);

        uint id1 = engine.RegisterCondenser(p1, Vector3.UnitX, MoonstoneCondenserKind.MoonstonePlateArray, 5.5f, 650.0f, 0.90f, 0.82f, 40.0f, false);
        uint id2 = engine.RegisterCondenser(p2, -Vector3.UnitX, MoonstoneCondenserKind.MoonstonePlateArray, 7.2f, 320.0f, 0.75f, 0.98f, 150.0f, false);
        uint id3 = engine.RegisterCondenser(p3, -Vector3.UnitZ, MoonstoneCondenserKind.SilverMistWeaveTower, 9.0f, 200.0f, 1.00f, 0.70f, 195.0f, true);
        uint id4 = engine.RegisterCondenser(p4, Vector3.UnitZ, MoonstoneCondenserKind.SilverMistWeaveTower, 4.8f, 900.0f, 0.60f, 0.65f, 25.0f, false);

        // Warmup >= 10 ticks (60 ticks materializes all modulo-6 VoxelWorld writes, modulo-20 flux, hydrology, & both snapshot buffers)
        for (ulong t = 1; t <= 60; t++)
        {
            if ((t % 15UL) == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 2.5f, 6.0f, t, CausalFluxKind.HydrologyPressure, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 2.0f, 6.0f, t, CausalFluxKind.Thermal, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(
                    MoonstoneDewCondenserEngine.ComputeMistWeavePosition(in engine.Nodes[2]),
                    6.0f,
                    5.0f,
                    t,
                    CausalFluxKind.KineticShockwave,
                    3));
            }

            hydrology.Step(t);
            engine.UpdateSimulation(t, MoonstoneDewCondenserEngine.FixedDeltaTime, world, hydrology, fluxBus);
            _ = engine.SnapshotBuffer.Current;
            engine.CaptureSnapshot(externalSnapshot);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long before = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x5A17D3E1U;
        for (ulong t = 61; t <= 1060; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;
            uint targetId = (rng & 3U) switch
            {
                0U => id1,
                1U => id2,
                2U => id3,
                _ => id4
            };

            if ((t % 17UL) == 0UL)
            {
                float aperture = ((rng >> 4) & 7U) switch
                {
                    0U => 0.0f,
                    1U => 1.0f,
                    2U => -3.5f,
                    3U => 12.0f,
                    4U => float.NaN,
                    _ => ((rng >> 8) & 15U) / 15.0f
                };
                engine.SetWeaveAperture(targetId, aperture);
            }

            if ((t % 29UL) == 0UL)
            {
                float chill = ((rng >> 12) & 7U) switch
                {
                    0U => 0.0f,
                    1U => 1.0f,
                    2U => -1.5f,
                    3U => float.PositiveInfinity,
                    _ => ((rng >> 16) & 15U) / 15.0f
                };
                engine.SetMoonstoneChill(targetId, chill);
            }

            if ((t % 37UL) == 0UL)
            {
                engine.SetCisternDrainValve(targetId, ((rng >> 20) & 1U) == 0U);
            }

            if ((t % 53UL) == 0UL)
            {
                float reqDrain = ((rng >> 21) & 3U) switch
                {
                    0U => 0.0f,
                    1U => 18.5f,
                    2U => 9999.0f,
                    _ => float.NaN
                };
                engine.DrainCistern(targetId, reqDrain);
            }

            if ((t % 97UL) == 0UL)
            {
                engine.TriggerDefrost(id2);
                engine.CleanMistWeave(id3);
            }

            if ((t % 23UL) == 0UL)
            {
                float mag = 1.0f + ((rng >> 24) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 6.0f, t, CausalFluxKind.HydrologyPressure, 4));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, mag * 0.7f, 6.0f, t, CausalFluxKind.Thermal, 5));
                fluxBus.Emit(CausalFluxQuantum.Create(
                    MoonstoneDewCondenserEngine.ComputeMistWeavePosition(in engine.Nodes[2]),
                    mag * 1.1f,
                    5.0f,
                    t,
                    CausalFluxKind.KineticShockwave,
                    6));
                fluxBus.Emit(CausalFluxQuantum.Create(
                    MoonstoneDewCondenserEngine.ComputeMistWeavePosition(in engine.Nodes[3]),
                    mag * 0.9f,
                    5.0f,
                    t,
                    CausalFluxKind.SeismicStrain,
                    7));
            }

            hydrology.Step(t);
            MoonstoneDewCondenserSnapshotFrame frame = engine.UpdateSimulation(
                t,
                MoonstoneDewCondenserEngine.FixedDeltaTime,
                world,
                hydrology,
                fluxBus);
            MoonstoneDewCondenserSnapshot published = engine.SnapshotBuffer.Current;
            engine.CaptureSnapshot(externalSnapshot);

            Assert.True(frame.ActiveCondenserCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.CondenserCount == 4);
            Assert.True(externalSnapshot.CondenserCount == 4);
            Assert.True(float.IsFinite(frame.TotalNucleationKgPerSec) && frame.TotalNucleationKgPerSec >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalDripTrickleLitersPerSec) && frame.TotalDripTrickleLitersPerSec >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalCisternVolumeLiters) && frame.TotalCisternVolumeLiters >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalCisternCapacityLiters) && frame.TotalCisternCapacityLiters > 0.0f);
            Assert.True(float.IsFinite(frame.MeanCisternFill01) && frame.MeanCisternFill01 >= 0.0f && frame.MeanCisternFill01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanCavernHumidity01) && frame.MeanCavernHumidity01 >= 0.0f && frame.MeanCavernHumidity01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanSporeReserve01) && frame.MeanSporeReserve01 >= 0.0f && frame.MeanSporeReserve01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanPlateTempK) &&
                        frame.MeanPlateTempK >= MoonstoneDewCondenserEngine.MinTempK &&
                        frame.MeanPlateTempK <= MoonstoneDewCondenserEngine.MaxTempK);
            Assert.True(float.IsFinite(frame.MeanDewPointTempK) &&
                        frame.MeanDewPointTempK >= MoonstoneDewCondenserEngine.MinTempK &&
                        frame.MeanDewPointTempK <= MoonstoneDewCondenserEngine.MaxTempK);
            Assert.True(float.IsFinite(frame.TotalHarvestedLiters) && frame.TotalHarvestedLiters >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalDrainedLiters) && frame.TotalDrainedLiters >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalSporeMoistureDrawnKg) && frame.TotalSporeMoistureDrawnKg >= 0.0f);
            Assert.True(float.IsFinite(published.MeanWeaveAperture01) && published.MeanWeaveAperture01 >= 0.0f && published.MeanWeaveAperture01 <= 1.0f);

            for (int n = 0; n < published.CondenserCount; n++)
            {
                ref readonly MoonstoneDewCondenserNode node = ref published.Nodes[n];
                Assert.True(node.IsActive == 1);
                Assert.True(float.IsFinite(node.WeaveAperture01) && node.WeaveAperture01 >= 0.0f && node.WeaveAperture01 <= 1.0f);
                Assert.True(float.IsFinite(node.WeavePorosity01) && node.WeavePorosity01 >= 0.0f && node.WeavePorosity01 <= 1.0f);
                Assert.True(float.IsFinite(node.MoonstoneChillPower01) && node.MoonstoneChillPower01 >= 0.0f && node.MoonstoneChillPower01 <= 1.0f);
                Assert.True(float.IsFinite(node.AmbientCavernTempK) &&
                            node.AmbientCavernTempK >= MoonstoneDewCondenserEngine.MinTempK &&
                            node.AmbientCavernTempK <= MoonstoneDewCondenserEngine.MaxTempK);
                Assert.True(float.IsFinite(node.PlateSurfaceTempK) &&
                            node.PlateSurfaceTempK >= MoonstoneDewCondenserEngine.MinTempK &&
                            node.PlateSurfaceTempK <= MoonstoneDewCondenserEngine.MaxTempK);
                Assert.True(float.IsFinite(node.DewPointTempK) &&
                            node.DewPointTempK >= MoonstoneDewCondenserEngine.MinTempK &&
                            node.DewPointTempK <= MoonstoneDewCondenserEngine.MaxTempK);
                Assert.True(float.IsFinite(node.CavernHumidity01) && node.CavernHumidity01 >= 0.0f && node.CavernHumidity01 <= 1.0f);
                Assert.True(float.IsFinite(node.SporeHumidityReserve01) && node.SporeHumidityReserve01 >= 0.0f && node.SporeHumidityReserve01 <= 1.0f);
                Assert.True(float.IsFinite(node.SporeDepletionRatePerSec) && node.SporeDepletionRatePerSec >= 0.0f);
                Assert.True(float.IsFinite(node.VaporSupersaturation01) && node.VaporSupersaturation01 >= 0.0f && node.VaporSupersaturation01 <= 1.0f);
                Assert.True(float.IsFinite(node.NucleationRateKgPerSec) && node.NucleationRateKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.DripTrickleLitersPerSec) && node.DripTrickleLitersPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.CisternVolumeLiters) && node.CisternVolumeLiters >= 0.0f && node.CisternVolumeLiters <= node.CisternCapacityLiters);
                Assert.True(float.IsFinite(node.CisternFill01) && node.CisternFill01 >= 0.0f && node.CisternFill01 <= 1.0f);
                Assert.True(float.IsFinite(node.CisternOverflowLitersPerSec) && node.CisternOverflowLitersPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.FrostAccretion01) && node.FrostAccretion01 >= 0.0f && node.FrostAccretion01 <= 1.0f);
                Assert.True(float.IsFinite(node.TotalHarvestedLiters) && node.TotalHarvestedLiters >= 0.0f);
                Assert.True(float.IsFinite(node.TotalDrainedLiters) && node.TotalDrainedLiters >= 0.0f);
                Assert.True(float.IsFinite(node.TotalSporeMoistureDrawnKg) && node.TotalSporeMoistureDrawnKg >= 0.0f);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(after, before);
        Assert.True(engine.TryGetNode(id1, out _));
        Assert.True(engine.TryGetNode(id4, out _));
    }
}
