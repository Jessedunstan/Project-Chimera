using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class ThermoelectricPeltierCoolerEngineTests
{
    private static void PopulateNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId fillMaterial,
        ushort fillTempK,
        float moisture01 = 0.25f)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        var sliders = new VoxelSliderVector(
            moisture01: moisture01,
            floraGrowth01: 0.0f,
            aggregateGravel01: 0.0f,
            strain01: 0.0f,
            siltLevel03: 0);

        Voxel fill = fillMaterial switch
        {
            MaterialId.None => Voxel.Air,
            MaterialId.LiquidWater or MaterialId.LiquidMagma =>
                new Voxel(fillMaterial, fillTempK, 0, VoxelFlags.Fluid | VoxelFlags.Transparent, 0, 200, sliders),
            _ => Voxel.CreateSolid(fillMaterial, fillTempK, sliders: sliders)
        };

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, fill);
                }
            }
        }
    }

    [Fact]
    public void PeltierThermodynamicEquations_MatchAnalyticalFormula_AndSatisfyFirstLawEnergyBalance()
    {
        const float alpha = 0.45f;
        const float currentAmps = 18.0f;
        const float tc = 282.0f;
        const float th = 314.0f;
        const float deltaT = th - tc;
        const float resistance = 1.80f;
        const float conductance = 40.0f;

        // Q_c = alpha * I * T_c - 0.5 * I^2 * R - K * dT
        float expectedQc = (alpha * currentAmps * tc)
            - (0.5f * currentAmps * currentAmps * resistance)
            - (conductance * deltaT);
        float actualQc = ThermoelectricPeltierCoolerEngine.ComputeColdSideCoolingWatts(
            alpha, currentAmps, tc, resistance, conductance, deltaT);
        Assert.Equal(expectedQc, actualQc, precision: 3);

        // Q_h = alpha * I * T_h + 0.5 * I^2 * R - K * dT
        float expectedQh = (alpha * currentAmps * th)
            + (0.5f * currentAmps * currentAmps * resistance)
            - (conductance * deltaT);
        float actualQh = ThermoelectricPeltierCoolerEngine.ComputeHotSideHeatWatts(
            alpha, currentAmps, th, resistance, conductance, deltaT);
        Assert.Equal(expectedQh, actualQh, precision: 3);

        // First Law check: Q_h = Q_c + P_elec, where P_elec = alpha * I * dT + I^2 * R
        float pElec = (alpha * currentAmps * deltaT) + (currentAmps * currentAmps * resistance);
        Assert.Equal(actualQc + pElec, actualQh, precision: 2);

        // Negative current clamps to 0 -> purely passive Fourier conduction (-K * dT)
        float passiveQc = ThermoelectricPeltierCoolerEngine.ComputeColdSideCoolingWatts(
            alpha, -10.0f, tc, resistance, conductance, deltaT);
        Assert.Equal(-conductance * deltaT, passiveQc, precision: 3);

        // Non-finite inputs fail safely to 0
        Assert.Equal(0.0f, ThermoelectricPeltierCoolerEngine.ComputeColdSideCoolingWatts(
            float.NaN, currentAmps, tc, resistance, conductance, deltaT));
        Assert.Equal(0.0f, ThermoelectricPeltierCoolerEngine.ComputeHotSideHeatWatts(
            alpha, float.PositiveInfinity, th, resistance, conductance, deltaT));
    }

    [Fact]
    public void DewPointCondensation_HarvestsLiquidWater_AndCollectCondensateDrainsTank()
    {
        // Magnus-Tetens sanity checks
        float saturatedDewK = ThermoelectricPeltierCoolerEngine.ComputeDewPointTempK(300.0f, 1.0f);
        float halfHumidDewK = ThermoelectricPeltierCoolerEngine.ComputeDewPointTempK(300.0f, 0.50f);
        float dryDewK = ThermoelectricPeltierCoolerEngine.ComputeDewPointTempK(300.0f, 0.15f);

        Assert.Equal(300.0f, saturatedDewK, precision: 1);
        Assert.True(saturatedDewK > halfHumidDewK && halfHumidDewK > dryDewK);
        Assert.True(float.IsFinite(ThermoelectricPeltierCoolerEngine.ComputeDewPointTempK(float.NaN, float.NaN)));

        var engine = new ThermoelectricPeltierCoolerEngine();
        var world = new VoxelWorld();

        // Warm humid cavern: moist SoilLoam floor + warm LiquidWater mist cell + warm RockGranite walls
        Vector3 unitPos = new(16.5f, 40.5f, 16.5f);
        PopulateNeighborhood(world, unitPos, MaterialId.None, fillTempK: 300, moisture01: 0.72f);
        var humidSliders = new VoxelSliderVector(0.95f, 0.0f, 0.0f, 0.0f, 0);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                world.SetVoxel(16 + dx, 39, 16 + dz, Voxel.CreateSolid(MaterialId.SoilLoam, 302, sliders: humidSliders));
            }
        }
        world.SetVoxel(15, 40, 16, new Voxel(MaterialId.LiquidWater, 302, 0, VoxelFlags.Fluid | VoxelFlags.Transparent, 0, 200, humidSliders));
        world.SetVoxel(17, 40, 16, new Voxel(MaterialId.LiquidWater, 302, 0, VoxelFlags.Fluid | VoxelFlags.Transparent, 0, 200, humidSliders));

        // Moderate current cools cold plate below dew point (~291 K) while staying above 273.15 K
        uint unitId = engine.RegisterPeltierUnit(
            unitPos,
            targetCurrentAmps: 9.0f,
            seebeckCoeffVPerK: 0.45f,
            internalResistanceOhm: 1.50f,
            thermalConductanceWPerK: 18.0f,
            finHeatsinkConductanceWPerK: 140.0f,
            autoDefrostEnabled: true);

        Assert.NotEqual(0u, unitId);

        bool observedCondensing = false;
        float peakRateLph = 0.0f;

        for (ulong t = 1; t <= 3600; t++)
        {
            engine.Step(t, world);
            if (engine.TryGetNode(unitId, out ThermoelectricPeltierNode n) && n.IsCondensing)
            {
                observedCondensing = true;
                if (n.CondensateRateLitersPerHour > peakRateLph)
                {
                    peakRateLph = n.CondensateRateLitersPerHour;
                }
            }
        }

        Assert.True(observedCondensing, "Expected cold plate below dew point (> 273.15 K) to enter Condensing state.");
        Assert.True(peakRateLph > 0.02f, $"Expected positive condensate rate, got {peakRateLph} L/h.");

        Assert.True(engine.TryGetNode(unitId, out ThermoelectricPeltierNode condensingNode));
        Assert.True(condensingNode.ColdSideTempK < condensingNode.DewPointTempK);
        Assert.True(condensingNode.ColdSideTempK > 273.15f);
        Assert.True(condensingNode.CondensateLiters > 0.0f);
        Assert.Equal(ThermoelectricPeltierStatus.Condensing, condensingNode.Status);

        float expectedHarvest = condensingNode.CondensateLiters;
        float harvested = engine.CollectCondensate(unitId);
        Assert.Equal(expectedHarvest, harvested, precision: 5);
        Assert.Equal(0.0f, engine.CollectCondensate(unitId));
        Assert.Equal(0.0f, engine.CollectCondensate(99999u));

        Assert.True(engine.TryGetNode(unitId, out ThermoelectricPeltierNode drainedNode));
        Assert.Equal(0.0f, drainedNode.CondensateLiters);
    }

    [Fact]
    public void JouleHeatingSaturation_AndThermalRunaway_TripStates_AndPurgeDefrostRestoresNominal()
    {
        var engine = new ThermoelectricPeltierCoolerEngine();
        var world = new VoxelWorld();

        // Unit 1: High internal resistance + strong heatsink -> enters JouleSaturated (Q_c < 0) without runaway
        Vector3 satPos = new(12.5f, 40.5f, 12.5f);
        PopulateNeighborhood(world, satPos, MaterialId.None, fillTempK: 295, moisture01: 0.30f);

        uint satId = engine.RegisterPeltierUnit(
            satPos,
            targetCurrentAmps: 65.0f,
            seebeckCoeffVPerK: 0.35f,
            internalResistanceOhm: 3.40f,
            thermalConductanceWPerK: 48.0f,
            finHeatsinkConductanceWPerK: 260.0f,
            autoDefrostEnabled: false);

        // Unit 2: Weak heatsink + max current -> hot side exceeds ThermalRunawayTempK (435 K)
        Vector3 runawayPos = new(36.5f, 40.5f, 36.5f);
        PopulateNeighborhood(world, runawayPos, MaterialId.RockGranite, fillTempK: 340, moisture01: 0.15f);

        uint runawayId = engine.RegisterPeltierUnit(
            runawayPos,
            targetCurrentAmps: ThermoelectricPeltierCoolerEngine.MaxCurrentAmps,
            seebeckCoeffVPerK: 0.45f,
            internalResistanceOhm: 2.50f,
            thermalConductanceWPerK: 35.0f,
            finHeatsinkConductanceWPerK: 12.0f,
            autoDefrostEnabled: false);

        bool sawJouleSaturated = false;
        bool sawRunaway = false;

        for (ulong t = 1; t <= 3600; t++)
        {
            engine.Step(t, world);

            if (engine.TryGetNode(satId, out ThermoelectricPeltierNode satNode) &&
                satNode.Status == ThermoelectricPeltierStatus.JouleSaturated)
            {
                sawJouleSaturated = true;
                Assert.True(satNode.ColdSideCoolingKw < 0.0f,
                    $"Expected Joule-saturated node to exhibit negative Q_c, got {satNode.ColdSideCoolingKw} kW.");
                Assert.True(satNode.JouleHeatKw > satNode.PeltierPumpingKw);
            }

            if (engine.TryGetNode(runawayId, out ThermoelectricPeltierNode runNode) &&
                runNode.Status == ThermoelectricPeltierStatus.ThermalRunaway)
            {
                sawRunaway = true;
                Assert.True(runNode.IsThermalRunaway);
                Assert.True(runNode.HotSideTempK >= ThermoelectricPeltierCoolerEngine.ThermalRunawayTempK);
                Assert.Equal(0.0f, runNode.DriveCurrentAmps);
                Assert.True(runNode.ThermalRunawayCount >= 1u);
            }

            if (sawJouleSaturated && sawRunaway)
            {
                break;
            }
        }

        Assert.True(sawJouleSaturated, "Expected overdriven high-resistance Peltier unit to enter JouleSaturated.");
        Assert.True(sawRunaway, "Expected poorly-heatsunk Peltier unit to trip ThermalRunaway.");

        // Purge & defrost recovers runaway unit back to Nominal when current is reduced
        Assert.True(engine.SetUnitTargetCurrentAmps(runawayId, 16.0f));
        Assert.True(engine.PurgeAndDefrostNode(runawayId));
        Assert.False(engine.PurgeAndDefrostNode(99999u));

        engine.Step(3601UL, world);
        Assert.True(engine.TryGetNode(runawayId, out ThermoelectricPeltierNode recovered));
        Assert.False(recovered.IsThermalRunaway);
        Assert.Equal(ThermoelectricPeltierStatus.Nominal, recovered.Status);
        Assert.True(recovered.HotSideTempK < ThermoelectricPeltierCoolerEngine.ThermalRunawayTempK);
    }

    [Fact]
    public void VoxelWorld_DfThermodynamics_AndCausalFluxBus_BidirectionalCoupling()
    {
        var engine = new ThermoelectricPeltierCoolerEngine();
        var world = new VoxelWorld();
        var dfThermo = new DfThermodynamicsEngine(16, 16, 16);
        var fluxBus = new CausalFluxBus();

        engine.AttachDfThermodynamics(dfThermo);

        // Unit A: Cold-rock chamber freezing cold-face water (cz - 1) and melting hot-face ice (cy + 1, cz + 1)
        Vector3 posA = new(8.5f, 8.5f, 8.5f);
        PopulateNeighborhood(world, posA, MaterialId.RockGranite, fillTempK: 272, moisture01: 0.15f);

        int ax = 8;
        int ay = 8;
        int az = 8;
        Voxel coldWater = Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 273, fluidDepth: 7);
        world.SetVoxel(ax - 1, ay, az - 1, coldWater);
        world.SetVoxel(ax, ay, az - 1, coldWater);
        world.SetVoxel(ax + 1, ay, az - 1, coldWater);

        Voxel warmIce = Voxel.CreateSolid(MaterialId.SolidIce, temperatureK: 272);
        world.SetVoxel(ax - 1, ay + 1, az + 1, warmIce);
        world.SetVoxel(ax, ay + 1, az + 1, warmIce);
        world.SetVoxel(ax + 1, ay + 1, az + 1, warmIce);

        uint unitA = engine.RegisterPeltierUnit(
            posA,
            targetCurrentAmps: 24.0f,
            seebeckCoeffVPerK: 0.65f,
            internalResistanceOhm: 1.00f,
            thermalConductanceWPerK: 18.0f,
            finHeatsinkConductanceWPerK: 190.0f);

        // Unit B: Isolated unit receiving external CausalFluxBus Thermal + HydrologyPressure quanta
        Vector3 posB = new(44.5f, 8.5f, 44.5f);
        PopulateNeighborhood(world, posB, MaterialId.None, fillTempK: 290, moisture01: 0.20f);
        uint unitB = engine.RegisterPeltierUnit(posB, targetCurrentAmps: 14.0f);

        // Record initial DF thermal cells corresponding to Unit A hot (8,8,8) and cold (8,8,7)
        dfThermo.SetCell(8, 8, 8, DfMaterialManifest.MatGranite, 10080.0f);
        dfThermo.SetCell(8, 8, 7, DfMaterialManifest.MatGranite, 10080.0f);
        float initialHotUrist = dfThermo.GetCell(8, 8, 8).TemperatureUrist;
        float initialColdUrist = dfThermo.GetCell(8, 8, 7).TemperatureUrist;

        // Phase 1: VoxelWorld phase-change coupling + DfThermodynamicsEngine thermal coupling
        for (ulong t = 1; t <= 600; t++)
        {
            engine.Step(t, world, dfThermo, fluxBus: null);
        }

        // Verify VoxelWorld phase coupling on cold (-Z) and hot (+Y, +Z) faces
        Assert.True(engine.TryGetNode(unitA, out ThermoelectricPeltierNode phase1NodeA));
        Assert.True(phase1NodeA.ColdSideTempK <= 270.0f,
            $"Expected ColdSideTempK <= 270 K to freeze water; got Tc={phase1NodeA.ColdSideTempK}, Th={phase1NodeA.HotSideTempK}, Qc={phase1NodeA.ColdSideCoolingKw}, Status={phase1NodeA.Status}, Frost={phase1NodeA.FrostThicknessMm}.");
        Assert.Equal(MaterialId.SolidIce, world.GetVoxel(ax, ay, az - 1).Material);
        Assert.Equal(MaterialId.LiquidWater, world.GetVoxel(ax, ay + 1, az + 1).Material);

        // Verify DfThermodynamicsEngine thermal transfer
        float finalHotUrist = dfThermo.GetCell(8, 8, 8).TemperatureUrist;
        float finalColdUrist = dfThermo.GetCell(8, 8, 7).TemperatureUrist;
        Assert.True(finalHotUrist > initialHotUrist + 50.0f,
            $"Expected hot-side exhaust to heat DF cell above {initialHotUrist}, got {finalHotUrist}.");
        Assert.True(finalColdUrist < initialColdUrist - 10.0f,
            $"Expected cold-side pumping to cool DF cell below {initialColdUrist}, got {finalColdUrist}.");

        // Phase 2: Bidirectional CausalFluxBus Emit (from Unit A exhaust) + Sample (into Unit B)
        engine.AttachFluxBus(fluxBus);
        Assert.True(engine.TryGetNode(unitB, out ThermoelectricPeltierNode baseNodeB));
        float baseAmbientTempB = baseNodeB.AmbientTempK;
        float baseHumidityB = baseNodeB.AmbientHumidity01;

        for (ulong t = 601; t <= 720; t++)
        {
            if (t % 5 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    posB,
                    magnitude: 5.0f,
                    radiusMeters: 6.0f,
                    emittedTick: t,
                    CausalFluxKind.Thermal,
                    sourcePillarId: 99));
                fluxBus.Emit(CausalFluxQuantum.Create(
                    posB,
                    magnitude: 3.0f,
                    radiusMeters: 6.0f,
                    emittedTick: t,
                    CausalFluxKind.HydrologyPressure,
                    sourcePillarId: 99));
            }

            engine.Step(t, world, dfThermo, fluxBus);
        }

        // Verify CausalFluxBus Emit from Unit A exhaust
        float emittedThermalAtA = fluxBus.Sample(posA, CausalFluxKind.Thermal, 720UL);
        Assert.True(emittedThermalAtA > 0.0f, "Expected Peltier hot-side exhaust to emit Thermal flux onto CausalFluxBus.");
        Assert.True(fluxBus.TotalEmittedCount > 0UL);

        // Verify CausalFluxBus Sample into Unit B raised its sampled ambient temp & humidity
        Assert.True(engine.TryGetNode(unitB, out ThermoelectricPeltierNode fluxedNodeB));
        Assert.True(fluxedNodeB.AmbientTempK > baseAmbientTempB + 10.0f,
            $"Expected Thermal flux to raise ambient temp from {baseAmbientTempB} K, got {fluxedNodeB.AmbientTempK} K.");
        Assert.True(fluxedNodeB.AmbientHumidity01 > baseHumidityB + 0.15f,
            $"Expected HydrologyPressure flux to raise humidity from {baseHumidityB}, got {fluxedNodeB.AmbientHumidity01}.");
        Assert.True(engine.LatestSnapshot.CoupledDfCellsStepped >= 2);
        Assert.True(engine.LatestSnapshot.CoupledVoxelsStepped >= 27);
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldDfThermoFluxBusAndDoubleBufferedSnapshot_ZeroHeapAllocation()
    {
        var engine = new ThermoelectricPeltierCoolerEngine();
        var world = new VoxelWorld();
        var dfThermo = new DfThermodynamicsEngine(16, 16, 16);
        var fluxBus = new CausalFluxBus();

        engine.AttachDfThermodynamics(dfThermo);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(4.5f, 8.5f, 4.5f);
        Vector3 p2 = new(10.5f, 8.5f, 10.5f);
        Vector3 p3 = new(12.5f, 8.5f, 6.5f);

        PopulateNeighborhood(world, p1, MaterialId.None, fillTempK: 294, moisture01: 0.55f);
        PopulateNeighborhood(world, p2, MaterialId.RockGranite, fillTempK: 292, moisture01: 0.30f);
        PopulateNeighborhood(world, p3, MaterialId.None, fillTempK: 296, moisture01: 0.60f);

        uint id1 = engine.RegisterPeltierUnit(p1, targetCurrentAmps: 18.0f);
        uint id2 = engine.RegisterPeltierUnit(p2, targetCurrentAmps: 22.0f);
        uint id3 = engine.RegisterPeltierUnit(p3, targetCurrentAmps: 14.0f);

        Span<ThermoelectricPeltierNode> nodeScratch = stackalloc ThermoelectricPeltierNode[ThermoelectricPeltierCoolerEngine.MaxNodes];

        // Warmup ticks to populate chunks, JIT paths, and snapshot buffers
        for (ulong t = 1; t <= 120; t++)
        {
            if (t % 10 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 1.5f, 5.0f, t, CausalFluxKind.HydrologyPressure, sourcePillarId: 12));
            }

            _ = engine.Step(t, world, dfThermo, fluxBus);
            dfThermo.Step(t);
            _ = fluxBus.Sample(p1, CausalFluxKind.Thermal, t);
            _ = engine.ReadSnapshot();
            _ = engine.TryGetSnapshot(out _);
            _ = engine.TryGetNode(id1, out _);
            _ = engine.SnapshotBuffer.Current;
            _ = engine.CopyNodesTo(nodeScratch);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121; t <= 1120; t++)
        {
            if (t % 10 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 1.5f, 5.0f, t, CausalFluxKind.HydrologyPressure, sourcePillarId: 12));
            }

            ThermoelectricPeltierSnapshotFrame snap = engine.Step(t, world, dfThermo, fluxBus);
            dfThermo.Step(t);
            float sampledThermal = fluxBus.Sample(p1, CausalFluxKind.Thermal, t);

            ThermoelectricPeltierSnapshotFrame readback = engine.ReadSnapshot();
            Assert.True(engine.TryGetSnapshot(out ThermoelectricPeltierSnapshotFrame tryFrame));
            ThermoelectricPeltierSnapshotBuffer doubleBuf = engine.SnapshotBuffer.Current;

            Assert.True(doubleBuf.Initialized);
            Assert.True(doubleBuf.NodeCount == 3);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(readback.MicroTickIndex == t);
            Assert.True(tryFrame.MicroTickIndex == t);
            Assert.True(snap.ActiveNodeCount == 3);
            Assert.True(float.IsFinite(sampledThermal));
            Assert.True(float.IsFinite(snap.MeanColdSideTempK));
            Assert.True(float.IsFinite(snap.MeanHotSideTempK));
            Assert.True(float.IsFinite(snap.TotalColdSideCoolingKw));
            Assert.True(float.IsFinite(snap.TotalHotSideExhaustKw));
            Assert.True(float.IsFinite(snap.TotalElectricalPowerKw));
            Assert.True(float.IsFinite(snap.TotalCondensateLiters));
            Assert.True(float.IsFinite(snap.MeanFrostThicknessMm));

            int copied = engine.CopyNodesTo(nodeScratch);
            Assert.True(copied == 3);

            for (int i = 0; i < copied; i++)
            {
                ref readonly ThermoelectricPeltierNode n = ref nodeScratch[i];
                Assert.True(float.IsFinite(n.ColdSideTempK));
                Assert.True(float.IsFinite(n.HotSideTempK));
                Assert.True(float.IsFinite(n.ColdSideCoolingKw));
                Assert.True(float.IsFinite(n.HotSideExhaustKw));
                Assert.True(float.IsFinite(n.CondensateLiters));
                Assert.True(float.IsFinite(n.FrostThicknessMm));
            }

            Assert.True(engine.TryGetNode(id2, out ThermoelectricPeltierNode n2));
            Assert.True(engine.TryGetNode(id3, out ThermoelectricPeltierNode n3));
            Assert.True(float.IsFinite(n2.Cop));
            Assert.True(float.IsFinite(n3.DewPointTempK));
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
