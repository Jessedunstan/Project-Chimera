using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class GlacialBrineSluiceEngineTests
{
    private static VoxelWorld BuildGlacialVaultForSluice(
        in GlacialBrineSluiceNode sluice,
        bool includeSaltVein = false,
        bool includeSubZeroIce = false,
        ushort intakeTempK = 262)
    {
        var world = new VoxelWorld();
        int inX = (int)MathF.Floor(sluice.IntakePos.X);
        int inY = (int)MathF.Floor(sluice.IntakePos.Y);
        int inZ = (int)MathF.Floor(sluice.IntakePos.Z);

        // Intake water pool
        var brineWater = Voxel.CreateFluid(MaterialId.LiquidWater, intakeTempK, 0, 5);
        world.SetVoxel(inX, inY, inZ, brineWater);
        world.SetVoxel(inX + 1, inY, inZ, brineWater);

        if (includeSaltVein)
        {
            world.SetVoxel(inX - 1, inY, inZ, Voxel.CreateSolid(MaterialId.RockRockSalt, intakeTempK));
        }

        if (includeSubZeroIce)
        {
            var glacialIce = Voxel.CreateSolid(MaterialId.SolidIce, 250);
            world.SetVoxel(inX, inY, inZ + 1, glacialIce);
            world.SetVoxel(inX, inY, inZ - 1, glacialIce);
        }

        // Solid weir base voxel to receive frost-chill temperature coupling
        int wx = (int)MathF.Floor(sluice.WeirCrestPos.X);
        int wy = (int)MathF.Floor(sluice.WeirCrestPos.Y);
        int wz = (int)MathF.Floor(sluice.WeirCrestPos.Z);
        world.SetVoxel(wx, wy, wz, Voxel.CreateSolid(MaterialId.RockGranite, 272));

        return world;
    }

    [Fact]
    public void ColligativeBrineFreezePointDepression_RespondsMonotonicallyToSalinityAndClampsToEutectic()
    {
        var engine = new GlacialBrineSluiceEngine();

        uint freshId = engine.RegisterSluice(new Vector3(10.5f, 20.0f, 10.5f), salinityMassFrac01: 0.0f, initialBrineTempK: 274.0f);
        uint midId = engine.RegisterSluice(new Vector3(20.5f, 20.0f, 10.5f), salinityMassFrac01: 0.14f, initialBrineTempK: 264.0f);
        uint eutecticId = engine.RegisterSluice(new Vector3(30.5f, 20.0f, 10.5f), salinityMassFrac01: 0.26f, initialBrineTempK: 254.0f);

        Assert.True(engine.TryGetSluice(freshId, out GlacialBrineSluiceNode fresh));
        Assert.True(engine.TryGetSluice(midId, out GlacialBrineSluiceNode mid));
        Assert.True(engine.TryGetSluice(eutecticId, out GlacialBrineSluiceNode eutectic));

        Assert.Equal(GlacialBrineSluiceEngine.FreshWaterFreezeTempK, fresh.BrineFreezePointK, precision: 2);
        Assert.Equal(GlacialBrineSluiceEngine.FreshWaterFreezeTempK - (0.14f * 82.0f), mid.BrineFreezePointK, precision: 2);
        Assert.Equal(GlacialBrineSluiceEngine.EutecticBrineTempK, eutectic.BrineFreezePointK, precision: 2);

        Assert.True(fresh.BrineFreezePointK > mid.BrineFreezePointK);
        Assert.True(mid.BrineFreezePointK > eutectic.BrineFreezePointK);
        Assert.True(eutectic.BrineDensityKgM3 > mid.BrineDensityKgM3);
        Assert.True(mid.BrineDensityKgM3 > fresh.BrineDensityKgM3);

        // NaN / Infinity rejection preserves valid colligative properties
        Assert.False(engine.SetSalinity(midId, float.NaN));
        Assert.True(engine.SetSalinity(midId, 0.22f));
        Assert.True(engine.TryGetSluice(midId, out GlacialBrineSluiceNode updatedMid));
        Assert.True(updatedMid.BrineFreezePointK < mid.BrineFreezePointK);
        Assert.True(updatedMid.BrineDensityKgM3 > mid.BrineDensityKgM3);
    }

    [Fact]
    public void RimeIceWeirFreezeJamming_ChokesWeirPassRaisesOverflow_AndBrineFlushThaws()
    {
        var engine = new GlacialBrineSluiceEngine();
        uint id = engine.RegisterSluice(
            new Vector3(12.5f, 20.0f, 12.5f),
            salinityMassFrac01: 0.02f,
            initialBrineTempK: 258.0f,
            gateDiscipline: GlacialBrineSluiceGateDiscipline.ThrottledWeir,
            initialWeirRime01: 0.50f);

        Assert.True(engine.TryGetSluice(id, out GlacialBrineSluiceNode initial));
        var world = BuildGlacialVaultForSluice(in initial, includeSaltVein: false, includeSubZeroIce: true, intakeTempK: 254);

        // Step until weir rime freezes past WeirJamThreshold01 (0.58)
        for (ulong t = 1; t <= 420; t++)
        {
            engine.Step(t, world);
            if (engine.Sluices[0].IsWeirFrozenJammed) break;
        }

        ref readonly GlacialBrineSluiceNode jammed = ref engine.Sluices[0];
        Assert.True(jammed.IsWeirFrozenJammed);
        Assert.True(jammed.WeirFreezeJam01 >= GlacialBrineSluiceEngine.WeirJamThreshold01);
        Assert.True(jammed.EffectiveWeirPass01 < 0.50f);
        Assert.True(jammed.WeirOverflowLps > 0.0f);
        Assert.True(jammed.RimeJamResistanceNm > initial.RimeJamResistanceNm);

        float jammedRime = jammed.WeirRimeThickness01;
        float jammedTempK = jammed.BrineTempK;

        // Warm concentrated brine flush clears weir rime and restores flow
        Assert.True(engine.ApplyBrineFlush(id));
        for (ulong t = 421; t <= 540; t++)
        {
            engine.Step(t, world);
        }

        ref readonly GlacialBrineSluiceNode flushed = ref engine.Sluices[0];
        Assert.True(flushed.WeirRimeThickness01 < jammedRime);
        Assert.True(flushed.BrineTempK > jammedTempK);
        Assert.True(flushed.SalinityMassFrac01 >= 0.22f);
    }

    [Fact]
    public void DensitySortedOreSlurryTransport_ConservesMass_AndFavorsDenserOreGrades()
    {
        var engine = new GlacialBrineSluiceEngine();

        uint copperId = engine.RegisterSluice(
            new Vector3(10.5f, 20.0f, 10.5f),
            salinityMassFrac01: 0.22f,
            initialBrineTempK: 266.0f,
            oreGrade: GlacialBrineOreGrade.CopperTailings,
            gateDiscipline: GlacialBrineSluiceGateDiscipline.FullFlume,
            initialWeirRime01: 0.04f);

        uint goldId = engine.RegisterSluice(
            new Vector3(30.5f, 20.0f, 10.5f),
            salinityMassFrac01: 0.22f,
            initialBrineTempK: 266.0f,
            oreGrade: GlacialBrineOreGrade.GoldPlacer,
            gateDiscipline: GlacialBrineSluiceGateDiscipline.FullFlume,
            initialWeirRime01: 0.04f);

        Assert.True(engine.SetSlurryFeedRate(copperId, 6.0f));
        Assert.True(engine.SetSlurryFeedRate(goldId, 6.0f));

        for (ulong t = 1; t <= 240; t++)
        {
            engine.Step(t);
        }

        ref readonly GlacialBrineSluiceNode copper = ref engine.Sluices[0];
        ref readonly GlacialBrineSluiceNode gold = ref engine.Sluices[1];

        // Exact mass conservation: TotalOreSortedKg == HeavyOreRecoveredKg + LightGangueTailingKg
        Assert.Equal(copper.TotalOreSortedKg, copper.HeavyOreRecoveredKg + copper.LightGangueTailingKg, precision: 3);
        Assert.Equal(gold.TotalOreSortedKg, gold.HeavyOreRecoveredKg + gold.LightGangueTailingKg, precision: 3);

        Assert.True(gold.TotalOreSortedKg > 0.0f);
        Assert.True(gold.DenseSiltSortingRatio01 > copper.DenseSiltSortingRatio01);
        Assert.True(gold.HeavyOreRecoveredKg > copper.HeavyOreRecoveredKg);

        // Harvest drains recovered heavy ore cleanly
        float expectedGoldKg = gold.HeavyOreRecoveredKg;
        float harvested = engine.HarvestRecoveredOre(goldId);
        Assert.Equal(expectedGoldKg, harvested, precision: 3);
        Assert.True(engine.TryGetSluice(goldId, out GlacialBrineSluiceNode afterHarvest));
        Assert.Equal(0.0f, afterHarvest.HeavyOreRecoveredKg);
    }

    [Fact]
    public void SpillwaySolidIceFreezing_FreezesApronAndDepositsSolidIceVoxel()
    {
        var engine = new GlacialBrineSluiceEngine();
        uint id = engine.RegisterSluice(
            new Vector3(12.5f, 20.0f, 12.5f),
            channelWidthMeters: 0.60f,
            sluiceSlopeRad: 0.04f,
            salinityMassFrac01: 0.01f,
            initialBrineTempK: 256.0f,
            gateDiscipline: GlacialBrineSluiceGateDiscipline.SealedShut,
            initialWeirRime01: 0.35f);

        Assert.True(engine.TryGetSluice(id, out GlacialBrineSluiceNode initial));
        var world = BuildGlacialVaultForSluice(in initial, includeSaltVein: false, includeSubZeroIce: true, intakeTempK: 250);

        // Freeze the stagnant sub-zero spillway apron first while gate is shut so lip remains air, then open slightly to deposit SolidIce
        bool openedAfterFreeze = false;
        bool sawSolidIceVoxel = false;
        int lipVx = (int)MathF.Floor(initial.SpillwayLipPos.X);
        int lipVy = (int)MathF.Floor(initial.SpillwayLipPos.Y);
        int lipVz = (int)MathF.Floor(initial.SpillwayLipPos.Z);

        for (ulong t = 1; t <= 7200; t++)
        {
            if (!openedAfterFreeze && engine.Sluices[0].IsSpillwayFrozen)
            {
                openedAfterFreeze = true;
                Assert.True(engine.SetGateOpening(id, 0.45f));
            }
            engine.Step(t, world);
            if (engine.Sluices[0].IsSpillwayFrozen && world.GetVoxel(lipVx, lipVy, lipVz).Material == MaterialId.SolidIce)
            {
                sawSolidIceVoxel = true;
                break;
            }
        }

        ref readonly GlacialBrineSluiceNode frozen = ref engine.Sluices[0];
        Assert.True(frozen.IsSpillwayFrozen, $"Expected spillway frozen (>= {GlacialBrineSluiceEngine.SpillwayFrozenThreshold01}), got {frozen.SpillwayIceSheet01}.");
        Assert.True(frozen.SpillwayIceMassKg > 0.0f);
        Assert.True(sawSolidIceVoxel, "Expected spillway freeze-over to place MaterialId.SolidIce at SpillwayLipPos.");
        Assert.True(frozen.CoupledVoxelsCount > 0);
    }

    [Fact]
    public void RimeCrustShearBreakaway_ShedsIceEmitsShearEventAndReleasesFlow()
    {
        var engine = new GlacialBrineSluiceEngine();
        uint id = engine.RegisterSluice(
            new Vector3(14.5f, 20.0f, 14.5f),
            channelWidthMeters: 1.50f,
            sluiceSlopeRad: 0.40f,
            salinityMassFrac01: 0.22f,
            initialBrineTempK: 268.0f,
            gateDiscipline: GlacialBrineSluiceGateDiscipline.FullFlume,
            initialWeirRime01: 0.44f);

        // Step until hydraulic head & jet shear trigger automatic rime-crust shear breakaway
        bool sawBreakaway = false;
        Span<GlacialBrineShearEvent> events = stackalloc GlacialBrineShearEvent[GlacialBrineSluiceEngine.MaxShearEvents];
        int capturedEvents = 0;

        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t);
            if (engine.Sluices[0].BreakawayCount > 0u)
            {
                sawBreakaway = true;
                capturedEvents += engine.DrainShearEvents(events.Slice(capturedEvents));
                break;
            }
        }

        Assert.True(sawBreakaway, "Expected organic hydraulic shear stress to break away heavy rime crust.");
        ref readonly GlacialBrineSluiceNode postBreak = ref engine.Sluices[0];
        Assert.True(postBreak.TotalRimeShearedKg > 0.0f);
        Assert.True(postBreak.WeirRimeThickness01 < 0.44f);
        Assert.Equal((byte)1, postBreak.ShearBreakawayActive);
        Assert.Equal(GlacialBrineSluiceStatus.RimeShearBreakaway, postBreak.Status);
        Assert.True(capturedEvents >= 1);
        Assert.Equal((byte)1, events[0].IsRimeBreakaway);
        Assert.True(events[0].ShearedRimeMassKg > 0.0f);
        Assert.True(engine.Plumes.Length >= 1);
        Assert.Equal((byte)1, engine.Plumes[0].IsShearBreakawayBurst);

        // Also test explicit RimeBreakerPulse discipline
        Assert.True(engine.SetGateDiscipline(id, GlacialBrineSluiceGateDiscipline.RimeBreakerPulse));
        engine.Step(121);
        Assert.True(engine.Sluices[0].BreakawayCount >= 2u);
    }

    [Fact]
    public void SubsystemsCoupling_VoxelWorldDfHydrologyUnifiedFieldAndFluxBus_TransferBrineAndHeat()
    {
        var engine = new GlacialBrineSluiceEngine();
        uint id = engine.RegisterSluice(
            new Vector3(8.5f, 10.0f, 8.5f),
            facingYawRad: 0.0f,
            channelLengthMeters: 5.0f,
            salinityMassFrac01: 0.18f,
            initialBrineTempK: 263.0f,
            gateDiscipline: GlacialBrineSluiceGateDiscipline.FullFlume,
            initialWeirRime01: 0.05f);

        Assert.True(engine.TryGetSluice(id, out GlacialBrineSluiceNode s0));
        var world = BuildGlacialVaultForSluice(in s0, includeSaltVein: true, includeSubZeroIce: false, intakeTempK: 278);

        var hydrology = new DfPressurizedHydrologyEngine(24, 24, 24);
        int inX = (int)MathF.Floor(s0.IntakePos.X);
        int inY = (int)MathF.Floor(s0.IntakePos.Y);
        int inZ = (int)MathF.Floor(s0.IntakePos.Z);
        int lipX = (int)MathF.Floor(s0.SpillwayLipPos.X);
        int lipY = (int)MathF.Floor(s0.SpillwayLipPos.Y);
        int lipZ = (int)MathF.Floor(s0.SpillwayLipPos.Z);

        // Solid basin under intake & lip so water does not fall out of bounds
        for (int z = 0; z < 24; z++)
        {
            for (int x = 0; x < 24; x++)
            {
                hydrology.SetSolid(x, Math.Max(0, lipY - 1), z, MaterialId.RockGranite);
                hydrology.SetSolid(x, Math.Max(0, inY - 1), z, MaterialId.RockGranite);
            }
        }
        hydrology.AddWater(inX, inY, inZ, 7);

        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachHydrology(hydrology);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        float initialSalinity = s0.SalinityMassFrac01;
        int wx = (int)MathF.Floor(s0.WeirCrestPos.X);
        int wy = (int)MathF.Floor(s0.WeirCrestPos.Y);
        int wz = (int)MathF.Floor(s0.WeirCrestPos.Z);
        ushort initialWeirVoxelTemp = world.GetVoxel(wx, wy, wz).TemperatureK;

        // Distant thermal flux source (> 1.5m away)
        fluxBus.Emit(CausalFluxQuantum.Create(s0.Position + new Vector3(4.0f, 0.0f, 0.0f), 6.0f, 12.0f, 1UL, CausalFluxKind.Thermal, sourcePillarId: 19));

        float sampledHydroFlux = 0.0f;
        for (ulong t = 1; t <= 180; t++)
        {
            engine.Step(t, world, hydrology, unifiedField, fluxBus);
            hydrology.Step(t);
            if ((t % 6UL) == 0UL)
            {
                sampledHydroFlux = MathF.Max(sampledHydroFlux, fluxBus.Sample(s0.SpillwayLipPos, CausalFluxKind.HydrologyPressure, t));
            }
        }

        ref readonly GlacialBrineSluiceNode coupled = ref engine.Sluices[0];
        Assert.Equal((byte)1, coupled.HasHydrologyLink);
        Assert.Equal((byte)1, coupled.HasVoxelBrineLink);
        Assert.True(coupled.SalinityMassFrac01 > initialSalinity, "Expected RockRockSalt intake vein to dissolve into brine salinity.");
        Assert.True(coupled.CoupledVoxelsCount > 0);
        Assert.True(coupled.CoupledDfCellsCount > 0);
        Assert.True(coupled.HeatExtractedKj > 0.0f);
        Assert.True(sampledHydroFlux > 0.1f, "Expected HydrologyPressure emission on CausalFluxBus.");

        // Weir voxel chilled by frost-chill sink
        ushort chilledWeirTemp = world.GetVoxel(wx, wy, wz).TemperatureK;
        Assert.True(chilledWeirTemp < initialWeirVoxelTemp);

        // UnifiedPotentialField received negative enthalpy at weir and fluid mass at spillway lip
        Assert.True(unifiedField.TryGetCell(wx, wy, wz, out UnifiedCellState weirUCell));
        Assert.True(weirUCell.ThermalEnthalpyJ < 0.0f);
        Assert.True(unifiedField.TryGetCell(lipX, lipY, lipZ, out UnifiedCellState lipUCell));
        Assert.True(lipUCell.WaterMassKg > 0.0f);
    }

    [Fact]
    public void ChaosFuzzing1000Ticks_SnapshotParityAndZeroHeapAllocation()
    {
        var engine = new GlacialBrineSluiceEngine();

        Assert.Equal(0u, engine.RegisterSluice(new Vector3(float.NaN, 10.0f, 8.0f)));
        uint s1 = engine.RegisterSluice(new Vector3(8.5f, 10.0f, 8.5f), channelLengthMeters: 5.0f, salinityMassFrac01: 0.18f, gateDiscipline: GlacialBrineSluiceGateDiscipline.FullFlume);
        uint s2 = engine.RegisterSluice(new Vector3(14.5f, 10.0f, 8.5f), channelLengthMeters: 6.0f, salinityMassFrac01: 0.05f, oreGrade: GlacialBrineOreGrade.SilverGalena, gateDiscipline: GlacialBrineSluiceGateDiscipline.ThrottledWeir, initialWeirRime01: 0.45f);
        Assert.True(s1 != 0u && s2 != 0u);

        Assert.False(engine.SetGateOpening(s1, float.NaN));
        Assert.False(engine.SetSlurryFeedRate(s1, float.PositiveInfinity));

        Assert.True(engine.TryGetSluice(s1, out GlacialBrineSluiceNode n1));
        var world = BuildGlacialVaultForSluice(in n1, includeSaltVein: true, includeSubZeroIce: true);
        var hydrology = new DfPressurizedHydrologyEngine(24, 24, 24);
        hydrology.AddWater(8, 10, 8, 7);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachHydrology(hydrology);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        var snapshotScratch = new GlacialBrineSluiceSnapshot();
        Span<GlacialBrineShearEvent> shearScratch = stackalloc GlacialBrineShearEvent[GlacialBrineSluiceEngine.MaxShearEvents];

        // Warmup ticks
        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t, world, hydrology, unifiedField, fluxBus);
            hydrology.Step(t);
            _ = engine.DrainShearEvents(shearScratch);
            engine.CaptureSnapshot(snapshotScratch);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        long allocStep = 0L;
        long allocHydro = 0L;
        long allocAssert = 0L;

        uint rng = 0xCAFEBABEu;
        for (ulong t = 121; t <= 1120; t++)
        {
            rng = (rng * 1664525u) + 1013904223u;
            if ((t % 40UL) == 0UL)
            {
                engine.SetGateOpening(s1, (rng & 255u) / 255.0f);
                engine.SetSalinity(s2, ((rng >> 8) & 255u) / 1000.0f);
                engine.SetSlurryFeedRate(s2, 1.0f + ((rng >> 16) & 15u));
            }
            if ((t % 95UL) == 0UL)
            {
                engine.TriggerRimeShearBreakaway(s2);
                engine.ApplyBrineFlush(s1);
            }
            if ((t % 150UL) == 0UL)
            {
                _ = engine.HarvestRecoveredOre(s1);
                engine.SetOreGrade(s1, (GlacialBrineOreGrade)((rng >> 20) % 5u));
            }

            long b0 = GC.GetAllocatedBytesForCurrentThread();
            engine.Step(t, world, hydrology, unifiedField, fluxBus);
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            hydrology.Step(t);
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            _ = engine.DrainShearEvents(shearScratch);

            GlacialBrineSluiceSnapshot published = engine.SnapshotBuffer.Current;
            ref readonly GlacialBrineSluiceSnapshotFrame latest = ref engine.LatestFrame;

            Assert.True(published.Initialized);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(latest.MicroTickIndex == published.Frame.MicroTickIndex);
            Assert.True(latest.ActiveSluiceCount == published.Frame.ActiveSluiceCount);
            Assert.True(latest.TotalSluiceFlowLps == published.Frame.TotalSluiceFlowLps);
            Assert.True(latest.TotalHeavyOreRecoveredKg == published.Frame.TotalHeavyOreRecoveredKg);
            Assert.True(latest.TotalFrostChillSinkWatts == published.Frame.TotalFrostChillSinkWatts);
            Assert.True(latest.TotalHeatExtractedKj == published.Frame.TotalHeatExtractedKj);
            Assert.True(latest.TotalRimeShearedKg == published.Frame.TotalRimeShearedKg);
            Assert.True(latest.CoupledVoxelsStepped == published.Frame.CoupledVoxelsStepped);
            Assert.True(latest.CoupledDfCellsStepped == published.Frame.CoupledDfCellsStepped);
            Assert.True(published.SluiceCount == 2);

            for (int i = 0; i < published.SluiceCount; i++)
            {
                ref readonly GlacialBrineSluiceNode sn = ref published.Sluices[i];
                Assert.True(float.IsFinite(sn.BrineTempK));
                Assert.True(float.IsFinite(sn.BrineFreezePointK));
                Assert.True(float.IsFinite(sn.BrineDensityKgM3));
                Assert.True(float.IsFinite(sn.SluiceFlowLps));
                Assert.True(float.IsFinite(sn.WeirRimeThickness01));
                Assert.True(float.IsFinite(sn.SpillwayIceSheet01));
                Assert.True(float.IsFinite(sn.HeavyOreRecoveredKg));
                Assert.True(sn.GateOpening01 >= 0.0f && sn.GateOpening01 <= 1.0f);
                Assert.True(sn.WeirRimeThickness01 >= 0.0f && sn.WeirRimeThickness01 <= 1.0f);
                Assert.True(sn.SpillwayIceSheet01 >= 0.0f && sn.SpillwayIceSheet01 <= 1.0f);
            }

            engine.CaptureSnapshot(snapshotScratch);
            Assert.True(published.Frame.TotalRimeShearedKg == snapshotScratch.Frame.TotalRimeShearedKg);
            long b3 = GC.GetAllocatedBytesForCurrentThread();

            allocStep += (b1 - b0);
            allocHydro += (b2 - b1);
            allocAssert += (b3 - b2);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = allocAfter - allocBefore;
        Assert.True(delta == 0L, $"GlacialBrineSluice 1,000-tick GC delta={delta} (engine.Step={allocStep}, hydrology.Step={allocHydro}, assert={allocAssert}).");
    }
}
