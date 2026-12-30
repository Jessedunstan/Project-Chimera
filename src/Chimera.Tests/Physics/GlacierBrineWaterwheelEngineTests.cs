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

public sealed class GlacierBrineWaterwheelEngineTests
{
    private static void PopulateBrineSluiceSite(
        VoxelWorld world,
        Vector3 intakePos,
        Vector3 flowDir,
        float sluiceLengthMeters,
        float sluiceSlopeDropMeters,
        int waterLayers = 3,
        ushort brineTempK = 266,
        bool addRockSaltSeam = false,
        bool addGlacialIceWall = false,
        bool blockPaddleWithRock = false)
    {
        int ix = (int)MathF.Floor(intakePos.X);
        int iy = (int)MathF.Floor(intakePos.Y);
        int iz = (int)MathF.Floor(intakePos.Z);

        // 3x3 intake reservoir well (floor at iy - 1, brine layers at iy..iy+2)
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                MaterialId floorMat = (addRockSaltSeam && dx == 1 && dz == 1)
                    ? MaterialId.RockRockSalt
                    : MaterialId.RockBasalt;
                world.SetVoxel(ix + dx, iy - 1, iz + dz, Voxel.CreateSolid(floorMat, brineTempK));

                for (int dy = 0; dy <= 2; dy++)
                {
                    if (dy < waterLayers)
                    {
                        world.SetVoxel(
                            ix + dx,
                            iy + dy,
                            iz + dz,
                            Voxel.CreateFluid(MaterialId.LiquidWater, brineTempK, fluidDepth: 7));
                    }
                    else if (addGlacialIceWall && dy == 2 && dx == -1)
                    {
                        world.SetVoxel(
                            ix + dx,
                            iy + dy,
                            iz + dz,
                            Voxel.CreateSolid(MaterialId.SolidIce, brineTempK));
                    }
                    else
                    {
                        world.SetVoxel(ix + dx, iy + dy, iz + dz, Voxel.Air);
                    }
                }
            }
        }

        Vector3 paddlePos = intakePos + (flowDir * (sluiceLengthMeters * 0.45f)) -
                            new Vector3(0.0f, sluiceSlopeDropMeters * 0.45f, 0.0f);
        int px = (int)MathF.Floor(paddlePos.X);
        int py = (int)MathF.Floor(paddlePos.Y);
        int pz = (int)MathF.Floor(paddlePos.Z);

        world.SetVoxel(px, py - 1, pz, Voxel.CreateSolid(MaterialId.RockBasalt, brineTempK));
        world.SetVoxel(
            px,
            py,
            pz,
            blockPaddleWithRock ? Voxel.CreateSolid(MaterialId.RockGranite, brineTempK) : Voxel.Air);

        Vector3 outfallPos = intakePos + (flowDir * sluiceLengthMeters) -
                             new Vector3(0.0f, sluiceSlopeDropMeters, 0.0f);
        int ox = (int)MathF.Floor(outfallPos.X);
        int oy = (int)MathF.Floor(outfallPos.Y);
        int oz = (int)MathF.Floor(outfallPos.Z);

        world.SetVoxel(ox, oy - 1, oz, Voxel.CreateSolid(MaterialId.RockBasalt, brineTempK));
        for (int dy = 0; dy <= 1; dy++)
        {
            world.SetVoxel(ox, oy + dy, oz, Voxel.Air);
        }
    }

    [Fact]
    public void AnalyticalHelpers_AndRegistrationBounds_AreDeterministicAndSafe()
    {
        float fpFresh = GlacierBrineWaterwheelEngine.ComputeBrineFreezePointK(0.0f);
        float fpBrine = GlacierBrineWaterwheelEngine.ComputeBrineFreezePointK(0.19f);
        float fpEutectic = GlacierBrineWaterwheelEngine.ComputeBrineFreezePointK(0.26f);
        float fpNaN = GlacierBrineWaterwheelEngine.ComputeBrineFreezePointK(float.NaN);

        Assert.Equal(GlacierBrineWaterwheelEngine.FreshWaterFreezeTempK, fpFresh, precision: 3);
        Assert.True(fpBrine < fpFresh);
        Assert.True(fpEutectic < fpBrine);
        Assert.Equal(GlacierBrineWaterwheelEngine.FreshWaterFreezeTempK, fpNaN, precision: 3);

        float rhoFresh = GlacierBrineWaterwheelEngine.ComputeBrineDensityKgM3(0.0f);
        float rhoBrine = GlacierBrineWaterwheelEngine.ComputeBrineDensityKgM3(0.22f);
        float rhoNaN = GlacierBrineWaterwheelEngine.ComputeBrineDensityKgM3(float.NaN);

        Assert.Equal(1000.0f, rhoFresh, precision: 3);
        Assert.True(rhoBrine > rhoFresh);
        Assert.True(float.IsFinite(rhoNaN) && rhoNaN >= 1000.0f);

        float viscWarm = GlacierBrineWaterwheelEngine.ComputeBrineViscosityFactor(285.0f, fpBrine);
        float viscSlush = GlacierBrineWaterwheelEngine.ComputeBrineViscosityFactor(fpBrine + 0.2f, fpBrine);
        float viscNaN = GlacierBrineWaterwheelEngine.ComputeBrineViscosityFactor(float.NaN, float.NaN);

        Assert.True(viscSlush > viscWarm);
        Assert.True(float.IsFinite(viscNaN) && viscNaN >= 1.0f);

        float inertiaSmall = GlacierBrineWaterwheelEngine.ComputeWheelMomentOfInertiaKgM2(1.2f, 0.7f, 0.0f);
        float inertiaLarge = GlacierBrineWaterwheelEngine.ComputeWheelMomentOfInertiaKgM2(2.6f, 1.4f, 0.0f);
        float inertiaIced = GlacierBrineWaterwheelEngine.ComputeWheelMomentOfInertiaKgM2(2.6f, 1.4f, 120.0f);
        float inertiaNaN = GlacierBrineWaterwheelEngine.ComputeWheelMomentOfInertiaKgM2(2.0f, 1.0f, float.NaN);

        Assert.True(inertiaLarge > inertiaSmall);
        Assert.True(inertiaIced > inertiaLarge);
        Assert.True(float.IsFinite(inertiaNaN) && inertiaNaN >= 15.0f);

        var engine = new GlacierBrineWaterwheelEngine();
        for (int i = 0; i < GlacierBrineWaterwheelEngine.MaxWheels; i++)
        {
            uint id = engine.RegisterWheel(new Vector3(i * 8.0f, 6.0f, 6.0f), Vector3.UnitX);
            Assert.NotEqual(0u, id);
        }

        Assert.Equal(GlacierBrineWaterwheelEngine.MaxWheels, engine.WheelCount);
        Assert.Equal(0u, engine.RegisterWheel(new Vector3(200.0f, 6.0f, 6.0f), Vector3.UnitX));

        Assert.False(engine.TryGetNode(9999u, out _));
        Assert.False(engine.TrySetDeIcerScraper(9999u, false));
        Assert.False(engine.TryTriggerDeIce(9999u));
        Assert.False(engine.TrySetSalinity(9999u, 0.15f));
        Assert.False(engine.TrySetSalinity(1u, float.NaN));
        Assert.False(engine.TrySetMillLoad(9999u, 50.0f));
        Assert.False(engine.TrySetMillLoad(1u, float.PositiveInfinity));
        Assert.False(engine.TryWarmFlush(9999u));
        Assert.False(engine.TryRepairAxle(9999u));

        Assert.True(engine.TryGetNode(1u, out GlacierBrineWaterwheelNode sampleNode));
        Vector3 paddle = GlacierBrineWaterwheelEngine.ComputePaddlePosition(in sampleNode);
        Vector3 outfall = GlacierBrineWaterwheelEngine.ComputeSluiceOutfallPosition(in sampleNode);
        Vector3 mill = GlacierBrineWaterwheelEngine.ComputeFrostMillPosition(in sampleNode);
        Assert.True(float.IsFinite(paddle.X) && float.IsFinite(outfall.X) && float.IsFinite(mill.X));
        Assert.NotEqual(paddle, outfall);
        Assert.NotEqual(paddle, mill);

        engine.Reset();
        Assert.Equal(0, engine.WheelCount);
        Assert.Equal(0, engine.LatestFrame.ActiveWheelCount);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.WheelCount);
    }

    [Fact]
    public void SubZeroBrineFreezingDepression_AndUndershotPaddleImpulseTorque_DriveSpinningWheel()
    {
        var world = new VoxelWorld();
        var engine = new GlacierBrineWaterwheelEngine();

        // Wheel 1: High-salinity sub-zero brine (266 K = -7.15 C, freeze point < 254 K) -> stays liquid & spins
        Vector3 pBrine = new(4.5f, 6.0f, 4.5f);
        PopulateBrineSluiceSite(
            world,
            pBrine,
            Vector3.UnitX,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            waterLayers: 3,
            brineTempK: 266,
            addRockSaltSeam: true);

        uint brineWheelId = engine.RegisterWheel(
            pBrine,
            Vector3.UnitX,
            wheelRadiusMeters: 1.9f,
            paddleWidthMeters: 1.1f,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            salinityMassFrac01: 0.22f,
            initialBrineTempK: 266.15f,
            frostMillLoadTorqueNm: 35.0f,
            wheelType: GlacierBrineWheelType.UndershotSluiceWheel,
            deIcerScraperEngaged: true,
            initialRimeIce01: 0.05f);

        // Wheel 2: Low-salinity water at same 266 K (-7.15 C > -1.3 C freeze point) -> slush freezes and locks
        Vector3 pFresh = new(4.5f, 6.0f, 16.5f);
        PopulateBrineSluiceSite(
            world,
            pFresh,
            Vector3.UnitX,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            waterLayers: 3,
            brineTempK: 266);

        uint freshWheelId = engine.RegisterWheel(
            pFresh,
            Vector3.UnitX,
            wheelRadiusMeters: 1.9f,
            paddleWidthMeters: 1.1f,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            salinityMassFrac01: 0.02f,
            initialBrineTempK: 266.15f,
            frostMillLoadTorqueNm: 35.0f,
            wheelType: GlacierBrineWheelType.UndershotSluiceWheel,
            deIcerScraperEngaged: true,
            initialRimeIce01: 0.05f);

        // Wheel 3: Dry sluice intake -> remains IdleDry with zero paddle impulse torque
        Vector3 pDry = new(18.5f, 6.0f, 4.5f);
        PopulateBrineSluiceSite(
            world,
            pDry,
            Vector3.UnitX,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            waterLayers: 0,
            brineTempK: 266);

        uint dryWheelId = engine.RegisterWheel(
            pDry,
            Vector3.UnitX,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            salinityMassFrac01: 0.22f,
            initialBrineTempK: 266.15f,
            initialRimeIce01: 0.0f);

        for (ulong t = 1; t <= 180; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(brineWheelId, out GlacierBrineWaterwheelNode brineNode));
        Assert.True(engine.TryGetNode(freshWheelId, out GlacierBrineWaterwheelNode freshNode));
        Assert.True(engine.TryGetNode(dryWheelId, out GlacierBrineWaterwheelNode dryNode));

        Assert.True(brineNode.BrineFreezePointK < freshNode.BrineFreezePointK);
        Assert.True(brineNode.SubZeroMarginC > 5.0f);
        Assert.True(brineNode.BrineTempC < 0.0f);
        Assert.True(brineNode.SluiceMassFlowKgPerSec > 50.0f);
        Assert.True(brineNode.PaddleImpulseTorqueNm > 50.0f);
        Assert.True(brineNode.AngularVelocityRadPerSec > 0.5f);
        Assert.True(brineNode.ShaftRpm > 5.0f);
        Assert.True(brineNode.TotalSluiceWaterKg > 50.0f);
        Assert.Equal(GlacierBrineWaterwheelStatus.Spinning, brineNode.Status);

        Assert.True(freshNode.SubZeroMarginC < 0.0f);
        Assert.True(freshNode.SlushBlockage01 > brineNode.SlushBlockage01);
        Assert.True(freshNode.IsFrozenLocked);
        Assert.Equal(0.0f, freshNode.AngularVelocityRadPerSec);
        Assert.Equal(GlacierBrineWaterwheelStatus.FrozenLocked, freshNode.Status);

        Assert.Equal(0.0f, dryNode.PaddleImpulseTorqueNm);
        Assert.Equal(0.0f, dryNode.SluiceMassFlowKgPerSec);
        Assert.Equal(GlacierBrineWaterwheelStatus.IdleDry, dryNode.Status);
    }

    [Fact]
    public void RimeIceRimAccretionAndDrag_VsDeIcingScraperShedding_AndManualDeIce()
    {
        var world = new VoxelWorld();
        var engine = new GlacierBrineWaterwheelEngine();

        // Wheel 1: Disengaged scraper in cold glacial spray -> rime ice accretes, drag climbs
        Vector3 pAccrete = new(4.5f, 6.0f, 4.5f);
        PopulateBrineSluiceSite(world, pAccrete, Vector3.UnitX, 5.0f, 0.9f, waterLayers: 3, brineTempK: 263, addGlacialIceWall: true);
        uint accreteId = engine.RegisterWheel(
            pAccrete,
            Vector3.UnitX,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            salinityMassFrac01: 0.24f,
            initialBrineTempK: 263.15f,
            frostMillLoadTorqueNm: 30.0f,
            deIcerScraperEngaged: false,
            initialRimeIce01: 0.26f);

        // Wheel 2: Engaged iron-shod scraper starting heavily rime-laden -> sheds rime ice & completes de-ice cycle
        Vector3 pScrape = new(4.5f, 6.0f, 16.5f);
        PopulateBrineSluiceSite(world, pScrape, Vector3.UnitX, 5.0f, 0.9f, waterLayers: 3, brineTempK: 263);
        uint scrapeId = engine.RegisterWheel(
            pScrape,
            Vector3.UnitX,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            salinityMassFrac01: 0.24f,
            initialBrineTempK: 263.15f,
            frostMillLoadTorqueNm: 30.0f,
            deIcerScraperEngaged: true,
            initialRimeIce01: 0.45f);

        // Step 1 tick first to capture baseline drag torque at initial speed/rime
        for (ulong t = 1; t <= 40; t++)
        {
            engine.Step(t, world);
        }
        Assert.True(engine.TryGetNode(accreteId, out GlacierBrineWaterwheelNode accreteEarly));

        for (ulong t = 41; t <= 600; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(accreteId, out GlacierBrineWaterwheelNode accreted));
        Assert.True(engine.TryGetNode(scrapeId, out GlacierBrineWaterwheelNode scraped));

        Assert.True(accreted.RimeIceThickness01 > accreteEarly.RimeIceThickness01);
        Assert.True(accreted.RimeIceThickness01 >= GlacierBrineWaterwheelEngine.RimeLadenThreshold01);
        Assert.True(accreted.RimeIceMassKg > accreteEarly.RimeIceMassKg);
        Assert.True(accreted.RimeRimDragTorqueNm > accreteEarly.RimeRimDragTorqueNm);
        Assert.Equal(0.0f, accreted.DeIcerScrapeRateKgPerSec);

        Assert.True(scraped.RimeIceThickness01 < 0.45f);
        Assert.True(scraped.RimeIceThickness01 < accreted.RimeIceThickness01);
        Assert.True(scraped.TotalDeIcedMassKg > 5.0f);
        Assert.True(scraped.DeIceCycleCount >= 1u);
        Assert.True(scraped.AngularVelocityRadPerSec > accreted.AngularVelocityRadPerSec);

        // Engage manual de-ice on the rime-laden wheel and verify rapid ice shedding & cycle tracking
        float rimeBeforeManual = accreted.RimeIceThickness01;
        Assert.True(engine.TryTriggerDeIce(accreteId));
        engine.Step(601, world);
        Assert.True(engine.TryGetNode(accreteId, out GlacierBrineWaterwheelNode deIcingNow));
        Assert.True(deIcingNow.DeIcerScrapeRateKgPerSec > 0.25f);
        Assert.Equal(GlacierBrineWaterwheelStatus.DeIcing, deIcingNow.Status);

        for (ulong t = 602; t <= 780; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(accreteId, out GlacierBrineWaterwheelNode deIced));
        Assert.True(deIced.RimeIceThickness01 < rimeBeforeManual);
        Assert.True(deIced.TotalDeIcedMassKg > 5.0f);
        Assert.True(deIced.DeIceCycleCount >= 1u);
    }

    [Fact]
    public void BronzeAxleTorqueCoupling_FrostMillPower_AndCouplingToVoxelHydrologyFluxBus()
    {
        var world = new VoxelWorld();
        var hydrology = new DfPressurizedHydrologyEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new GlacierBrineWaterwheelEngine();

        engine.AttachHydrology(hydrology);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(3.5f, 7.0f, 5.5f);
        PopulateBrineSluiceSite(world, p1, Vector3.UnitX, 5.0f, 0.9f, waterLayers: 3, brineTempK: 266);
        for (int dy = 0; dy <= 2; dy++)
        {
            hydrology.AddWater(3, 7 + dy, 5, 7);
        }
        ref DfPressurizedFluidCell intakeCell = ref hydrology.GetCell(3, 7, 5);
        intakeCell.FlowVelocityX = 2.6f;
        intakeCell.PressureHeadKPa = 24.0f;

        uint id1 = engine.RegisterWheel(
            p1,
            Vector3.UnitX,
            wheelRadiusMeters: 2.2f,
            paddleWidthMeters: 1.25f,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            salinityMassFrac01: 0.22f,
            initialBrineTempK: 266.15f,
            frostMillLoadTorqueNm: 60.0f,
            wheelType: GlacierBrineWheelType.DeepFrostMillWheel,
            deIcerScraperEngaged: true,
            initialRimeIce01: 0.10f);

        for (ulong t = 1; t <= 300; t++)
        {
            hydrology.Step(t);
            engine.Step(t, world, hydrology, fluxBus);
        }

        Assert.True(engine.TryGetNode(id1, out GlacierBrineWaterwheelNode coupled));
        Assert.True(coupled.CoupledVoxelsSampled > 0);
        Assert.True(coupled.CoupledDfCellsSampled > 0);
        Assert.True(coupled.BronzeAxleTorqueNm > 80.0f);
        Assert.True(coupled.FrostMillPowerWatts > 100.0f);
        Assert.True(coupled.TotalMechanicalWorkKj > 0.1f);
        Assert.True(fluxBus.TotalEmittedCount > 0UL);

        // Verify VoxelWorld & DfPressurizedHydrologyEngine outfall coupling
        Vector3 outfall = GlacierBrineWaterwheelEngine.ComputeSluiceOutfallPosition(in coupled);
        int ox = (int)MathF.Floor(outfall.X);
        int oy = (int)MathF.Floor(outfall.Y);
        int oz = (int)MathF.Floor(outfall.Z);

        Voxel outVox = world.GetVoxel(ox, oy, oz);
        Assert.True(outVox.Material == MaterialId.LiquidWater && outVox.FluidVolume > 0);

        Assert.True(hydrology.TryGetCellSample(ox, oy, oz, out DfPressurizedFluidCell outHydro));
        Assert.True(outHydro.WaterDepth > 0);
        Assert.True(outHydro.FlowVelocityX > 0.0f);
        Assert.True(outHydro.PressureHeadKPa > 0.0f);

        // Higher frost-mill shaft load slows angular velocity while continuing to transmit torque
        float rpmLightLoad = coupled.ShaftRpm;
        Assert.True(engine.TrySetMillLoad(id1, 1200.0f));
        for (ulong t = 301; t <= 480; t++)
        {
            hydrology.Step(t);
            engine.Step(t, world, hydrology, fluxBus);
        }
        Assert.True(engine.TryGetNode(id1, out GlacierBrineWaterwheelNode loaded));
        Assert.True(loaded.ShaftRpm < rpmLightLoad);
        Assert.True(loaded.BronzeAxleTorqueNm > 0.0f);

        // Incoming thermal flux warms brine; incoming shockwaves strain the bronze axle until repaired
        float tempBeforeThermal = loaded.BrineTempK;
        Vector3 paddlePos = GlacierBrineWaterwheelEngine.ComputePaddlePosition(in loaded);
        for (ulong t = 481; t <= 580; t++)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(paddlePos, 4.5f, 8.0f, t, CausalFluxKind.Thermal, 1));
            fluxBus.Emit(CausalFluxQuantum.Create(paddlePos, 18.0f, 8.0f, t, CausalFluxKind.KineticShockwave, 2));
            hydrology.Step(t);
            engine.Step(t, world, hydrology, fluxBus);
        }

        Assert.True(engine.TryGetNode(id1, out GlacierBrineWaterwheelNode strained));
        Assert.True(strained.BrineTempK > tempBeforeThermal);
        Assert.True(strained.AxleIntegrity01 < 1.0f);

        // Continue severe shockwaves until axle integrity drops below AxleStrainThreshold01
        for (ulong t = 581; t <= 840; t++)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(paddlePos, 45.0f, 8.0f, t, CausalFluxKind.KineticShockwave, 2));
            engine.Step(t, world, hydrology, fluxBus);
        }
        Assert.True(engine.TryGetNode(id1, out GlacierBrineWaterwheelNode broken));
        Assert.True(broken.IsAxleStrained);
        Assert.Equal(GlacierBrineWaterwheelStatus.AxleStrained, broken.Status);

        fluxBus.Clear();
        Assert.True(engine.TryRepairAxle(id1));
        engine.Step(841, world, hydrology, fluxBus);
        Assert.True(engine.TryGetNode(id1, out GlacierBrineWaterwheelNode repaired));
        Assert.False(repaired.IsAxleStrained);
        Assert.Equal(1.0f, repaired.AxleIntegrity01);
    }

    [Fact]
    public void DoubleBufferedSnapshot_PublishesLockFreeAlternatingBuffersWithoutAllocation()
    {
        var world = new VoxelWorld();
        var engine = new GlacierBrineWaterwheelEngine();

        GlacierBrineWaterwheelSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.True(initial.Initialized);
        Assert.Equal(0, initial.WheelCount);

        Vector3 p1 = new(4.5f, 6.0f, 4.5f);
        PopulateBrineSluiceSite(world, p1, Vector3.UnitX, 5.0f, 0.9f, waterLayers: 3, brineTempK: 266);

        uint id1 = engine.RegisterWheel(
            p1,
            Vector3.UnitX,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            salinityMassFrac01: 0.22f,
            deIcerScraperEngaged: true,
            initialRimeIce01: 0.12f);

        uint id2 = engine.RegisterWheel(
            p1 + new Vector3(0.0f, 0.0f, 10.0f),
            Vector3.UnitZ,
            sluiceLengthMeters: 5.0f,
            sluiceSlopeDropMeters: 0.9f,
            salinityMassFrac01: 0.20f,
            deIcerScraperEngaged: false,
            initialRimeIce01: 0.25f);

        GlacierBrineWaterwheelSnapshotFrame frame1 = engine.Step(1, world);
        GlacierBrineWaterwheelSnapshot snap1 = engine.SnapshotBuffer.Current;

        Assert.NotSame(initial, snap1);
        Assert.True(snap1.Initialized);
        Assert.Equal(2, snap1.WheelCount);
        Assert.Equal(frame1.MicroTickIndex, snap1.Frame.MicroTickIndex);
        Assert.Equal(0.5f, snap1.ScraperEngagedRatio, precision: 4);
        Assert.Equal(id1, snap1.Nodes[0].NodeId);
        Assert.Equal(id2, snap1.Nodes[1].NodeId);

        GlacierBrineWaterwheelSnapshotFrame frame2 = engine.Step(2, world);
        GlacierBrineWaterwheelSnapshot snap2 = engine.SnapshotBuffer.Current;

        Assert.Same(initial, snap2);
        Assert.NotSame(snap1, snap2);
        Assert.Equal(frame2.MicroTickIndex, snap2.Frame.MicroTickIndex);
        Assert.Equal(2, snap2.WheelCount);

        var external = new GlacierBrineWaterwheelSnapshot();
        engine.CaptureSnapshot(external);
        Assert.True(external.Initialized);
        Assert.Equal(2, external.WheelCount);
        Assert.Equal(frame2.TotalFrostMillPowerWatts, external.Frame.TotalFrostMillPowerWatts);
        Assert.Equal(snap2.ScraperEngagedRatio, external.ScraperEngagedRatio, precision: 4);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytesAndProducesFiniteTelemetry()
    {
        var world = new VoxelWorld();
        var hydrology = new DfPressurizedHydrologyEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new GlacierBrineWaterwheelEngine();
        var externalSnapshot = new GlacierBrineWaterwheelSnapshot();

        engine.AttachHydrology(hydrology);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(3.5f, 7.0f, 4.5f);
        Vector3 p2 = new(20.5f, 7.0f, 4.5f);
        Vector3 p3 = new(4.5f, 7.0f, 19.5f);
        Vector3 p4 = new(19.5f, 7.0f, 14.5f);

        PopulateBrineSluiceSite(world, p1, Vector3.UnitX, 5.0f, 0.9f, waterLayers: 3, brineTempK: 266, addRockSaltSeam: true);
        PopulateBrineSluiceSite(world, p2, -Vector3.UnitX, 5.0f, 1.1f, waterLayers: 3, brineTempK: 262, addGlacialIceWall: true);
        PopulateBrineSluiceSite(world, p3, -Vector3.UnitZ, 4.5f, 0.8f, waterLayers: 2, brineTempK: 268);
        PopulateBrineSluiceSite(world, p4, Vector3.UnitZ, 4.5f, 0.8f, waterLayers: 3, brineTempK: 265, addRockSaltSeam: true);

        for (int dy = 0; dy <= 2; dy++)
        {
            hydrology.AddWater(3, 7 + dy, 4, 7);
            hydrology.AddWater(20, 7 + dy, 4, 7);
            hydrology.AddWater(4, 7 + dy, 19, 6);
            hydrology.AddWater(19, 7 + dy, 14, 7);
        }

        uint id1 = engine.RegisterWheel(p1, Vector3.UnitX, 1.9f, 1.1f, 5.0f, 0.9f, 0.22f, 266.15f, 55.0f, GlacierBrineWheelType.UndershotSluiceWheel, deIcerScraperEngaged: true, initialRimeIce01: 0.15f);
        uint id2 = engine.RegisterWheel(p2, -Vector3.UnitX, 2.4f, 1.3f, 5.0f, 1.1f, 0.18f, 262.15f, 85.0f, GlacierBrineWheelType.DeepFrostMillWheel, deIcerScraperEngaged: false, initialRimeIce01: 0.35f);
        uint id3 = engine.RegisterWheel(p3, -Vector3.UnitZ, 1.6f, 0.9f, 4.5f, 0.8f, 0.08f, 268.15f, 40.0f, GlacierBrineWheelType.UndershotSluiceWheel, deIcerScraperEngaged: true, initialRimeIce01: 0.10f);
        uint id4 = engine.RegisterWheel(p4, Vector3.UnitZ, 2.1f, 1.2f, 4.5f, 0.8f, 0.24f, 265.15f, 110.0f, GlacierBrineWheelType.DeepFrostMillWheel, deIcerScraperEngaged: true, initialRimeIce01: 0.20f);

        // Warmup ticks to materialize all voxel chunks, hydrology state, flux buckets, and snapshot buffers
        for (ulong t = 1; t <= 160; t++)
        {
            if (t == 40)
            {
                engine.TryTriggerDeIce(id2);
                engine.TryWarmFlush(id3);
            }
            if (t == 80)
            {
                engine.TryRepairAxle(id2);
                engine.TrySetMillLoad(id4, 140.0f);
                engine.TrySetSalinity(id3, 0.21f);
            }
            if ((t % 16UL) == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 2.5f, 7.0f, t, CausalFluxKind.Thermal, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 3.0f, 7.0f, t, CausalFluxKind.HydrologyPressure, 1));
            }
            hydrology.Step(t);
            engine.Step(t, world, hydrology, fluxBus);
            _ = engine.SnapshotBuffer.Current;
            engine.CaptureSnapshot(externalSnapshot);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x6C4E8A29U;
        for (ulong t = 161; t <= 1160; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 37UL) == 0UL)
            {
                bool engageScrapers = (rng & 1U) == 0U;
                engine.SetAllDeIcerScrapers(engageScrapers);
            }

            if ((t % 53UL) == 0UL)
            {
                uint target = (rng & 3U) switch
                {
                    0U => id1,
                    1U => id2,
                    2U => id3,
                    _ => id4
                };
                engine.TryTriggerDeIce(target);
                engine.TrySetMillLoad(id4, 40.0f + (((rng >> 4) & 15U) * 18.0f));
                engine.TrySetSalinity(id3, 0.05f + (((rng >> 8) & 15U) * 0.012f));
            }

            if ((t % 79UL) == 0UL)
            {
                engine.TryWarmFlush(id2);
            }

            if ((t % 131UL) == 0UL)
            {
                engine.TryRepairAxle(id2);
            }

            if ((t % 23UL) == 0UL)
            {
                float mag = 1.0f + ((rng >> 12) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 7.0f, t, CausalFluxKind.HydrologyPressure, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, mag * 0.65f, 7.0f, t, CausalFluxKind.Thermal, 3));
                fluxBus.Emit(CausalFluxQuantum.Create(
                    GlacierBrineWaterwheelEngine.ComputePaddlePosition(in engine.Nodes[1]),
                    mag * 0.75f,
                    6.0f,
                    t,
                    CausalFluxKind.KineticShockwave,
                    4));
                fluxBus.Emit(CausalFluxQuantum.Create(
                    GlacierBrineWaterwheelEngine.ComputeFrostMillPosition(in engine.Nodes[3]),
                    mag * 0.55f,
                    6.0f,
                    t,
                    CausalFluxKind.SeismicStrain,
                    5));
            }

            hydrology.Step(t);
            GlacierBrineWaterwheelSnapshotFrame frame = engine.Step(t, world, hydrology, fluxBus);
            GlacierBrineWaterwheelSnapshot published = engine.SnapshotBuffer.Current;
            engine.CaptureSnapshot(externalSnapshot);

            Assert.True(frame.ActiveWheelCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.WheelCount == 4);
            Assert.True(externalSnapshot.WheelCount == 4);
            Assert.True(float.IsFinite(frame.TotalFrostMillPowerWatts) && frame.TotalFrostMillPowerWatts >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalBronzeAxleTorqueNm) && frame.TotalBronzeAxleTorqueNm >= 0.0f);
            Assert.True(float.IsFinite(frame.MeanShaftRpm) && frame.MeanShaftRpm >= -30.0f);
            Assert.True(float.IsFinite(frame.MeanBrineTempK) &&
                        frame.MeanBrineTempK >= GlacierBrineWaterwheelEngine.MinTempK &&
                        frame.MeanBrineTempK <= GlacierBrineWaterwheelEngine.MaxTempK);
            Assert.True(float.IsFinite(frame.MinBrineFreezePointK) &&
                        frame.MinBrineFreezePointK >= 248.0f &&
                        frame.MinBrineFreezePointK <= GlacierBrineWaterwheelEngine.FreshWaterFreezeTempK);
            Assert.True(float.IsFinite(frame.MeanRimeIce01) && frame.MeanRimeIce01 >= 0.0f && frame.MeanRimeIce01 <= 1.0f);
            Assert.True(float.IsFinite(frame.TotalSluiceFlowKgPerSec) && frame.TotalSluiceFlowKgPerSec >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalDeIcedMassKg) && frame.TotalDeIcedMassKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalMechanicalWorkKj) && frame.TotalMechanicalWorkKj >= 0.0f);
            Assert.True(float.IsFinite(published.ScraperEngagedRatio) && published.ScraperEngagedRatio >= 0.0f && published.ScraperEngagedRatio <= 1.0f);

            for (int n = 0; n < published.WheelCount; n++)
            {
                ref readonly GlacierBrineWaterwheelNode node = ref published.Nodes[n];
                Assert.True(node.IsActive == 1);
                Assert.True(float.IsFinite(node.SalinityMassFrac01) &&
                            node.SalinityMassFrac01 >= 0.0f &&
                            node.SalinityMassFrac01 <= GlacierBrineWaterwheelEngine.MaxSalinityMassFrac01);
                Assert.True(float.IsFinite(node.BrineTempK) &&
                            node.BrineTempK >= GlacierBrineWaterwheelEngine.MinTempK &&
                            node.BrineTempK <= GlacierBrineWaterwheelEngine.MaxTempK);
                Assert.True(float.IsFinite(node.BrineFreezePointK) &&
                            node.BrineFreezePointK >= 248.0f &&
                            node.BrineFreezePointK <= GlacierBrineWaterwheelEngine.FreshWaterFreezeTempK);
                Assert.True(float.IsFinite(node.BrineDensityKgM3) && node.BrineDensityKgM3 >= 1000.0f);
                Assert.True(float.IsFinite(node.SluiceHeadMeters) && node.SluiceHeadMeters >= 0.0f);
                Assert.True(float.IsFinite(node.SluiceFlowVelocityMps) && node.SluiceFlowVelocityMps >= 0.0f);
                Assert.True(float.IsFinite(node.SluiceMassFlowKgPerSec) && node.SluiceMassFlowKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.PaddleImpulseTorqueNm));
                Assert.True(float.IsFinite(node.RimeIceThickness01) && node.RimeIceThickness01 >= 0.0f && node.RimeIceThickness01 <= 1.0f);
                Assert.True(float.IsFinite(node.RimeIceMassKg) && node.RimeIceMassKg >= 0.0f);
                Assert.True(float.IsFinite(node.RimeRimDragTorqueNm));
                Assert.True(float.IsFinite(node.DeIcerScrapeRateKgPerSec) && node.DeIcerScrapeRateKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.BronzeAxleTorqueNm) && node.BronzeAxleTorqueNm >= 0.0f);
                Assert.True(float.IsFinite(node.FrostMillPowerWatts) && node.FrostMillPowerWatts >= 0.0f);
                Assert.True(float.IsFinite(node.AngularVelocityRadPerSec));
                Assert.True(float.IsFinite(node.WheelAngleRad) && node.WheelAngleRad >= 0.0f && node.WheelAngleRad <= MathF.Tau);
                Assert.True(float.IsFinite(node.ShaftRpm));
                Assert.True(float.IsFinite(node.AxleIntegrity01) && node.AxleIntegrity01 >= 0.0f && node.AxleIntegrity01 <= 1.0f);
                Assert.True(float.IsFinite(node.SlushBlockage01) && node.SlushBlockage01 >= 0.0f && node.SlushBlockage01 <= 1.0f);
                Assert.True(float.IsFinite(node.TotalDeIcedMassKg) && node.TotalDeIcedMassKg >= 0.0f);
                Assert.True(float.IsFinite(node.TotalSluiceWaterKg) && node.TotalSluiceWaterKg >= 0.0f);
                Assert.True(float.IsFinite(node.TotalMechanicalWorkKj) && node.TotalMechanicalWorkKj >= 0.0f);
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(engine.TryGetNode(id1, out _));
        Assert.True(engine.TryGetNode(id4, out _));
    }
}
