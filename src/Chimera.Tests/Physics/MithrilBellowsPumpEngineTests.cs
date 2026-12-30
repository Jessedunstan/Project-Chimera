using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class MithrilBellowsPumpEngineTests
{
    private static void SeedVoxelSumpAndClearSpout(VoxelWorld world, Vector3 pumpPos, float facingYawRad, float shaftDepthMeters)
    {
        float fwdX = MathF.Sin(facingYawRad);
        float fwdZ = MathF.Cos(facingYawRad);
        Vector3 sumpPos = pumpPos + new Vector3(-fwdX * 1.15f, -shaftDepthMeters, -fwdZ * 1.15f);
        int sx = (int)MathF.Floor(sumpPos.X);
        int sy = (int)MathF.Floor(sumpPos.Y);
        int sz = (int)MathF.Floor(sumpPos.Z);

        // Basalt basin floor + deep water pool at sump intake
        for (int ox = -1; ox <= 1; ox++)
        {
            for (int oz = -1; oz <= 1; oz++)
            {
                world.SetVoxel(sx + ox, sy - 1, sz + oz, Voxel.CreateSolid(MaterialId.RockBasalt, 290));
                world.SetVoxel(sx + ox, sy, sz + oz, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 7));
                world.SetVoxel(sx + ox, sy + 1, sz + oz, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 7));
            }
        }
    }

    [Fact]
    public void RegistrationBounds_QuiescentDormantState_AndMutatorGuards_AreDeterministicAndClamped()
    {
        var engine = new MithrilBellowsPumpEngine();

        // Non-finite positions rejected
        Assert.Equal(0u, engine.RegisterPump(new Vector3(float.NaN, 12.0f, 8.0f)));
        Assert.Equal(0u, engine.RegisterPump(new Vector3(8.0f, float.PositiveInfinity, 8.0f)));
        Assert.Equal(0u, engine.RegisterPump(new Vector3(8.0f, 12.0f, float.NegativeInfinity)));
        Assert.Equal(0, engine.PumpCount);

        // Out-of-range and non-finite parameters clamped / defaulted
        uint dormantId = engine.RegisterPump(
            new Vector3(10.5f, 18.0f, 10.5f),
            facingYawRad: float.NaN,
            shaftDepthMeters: 999.0f,
            drivePower01: 3.5f,
            counterweightMassKg: 9999.0f,
            airPrechargeKPa: 9999.0f,
            sealGrade: MithrilBellowsSealGrade.RuneBoundVellum,
            driveMode: MithrilBellowsDriveMode.Dormant);

        Assert.NotEqual(0u, dormantId);
        Assert.True(engine.TryGetPump(dormantId, out MithrilBellowsPumpNode dormant));
        Assert.Equal(0.0f, dormant.FacingYawRad);
        Assert.Equal(1.0f, dormant.DrivePower01);
        Assert.Equal(MithrilBellowsPumpEngine.MaxCounterweightKg, dormant.CounterweightMassKg);
        Assert.Equal(720.0f, dormant.AirVesselPrechargeKPa);
        Assert.Equal(0.0f, dormant.WalkingBeamAngularVelRadPerSec);
        Assert.Equal(0.0f, dormant.SmoothedDischargeFlowLps);
        Assert.Equal(0.0f, dormant.TotalWaterDewateredM3);
        Assert.Equal(MithrilBellowsOperationalState.Idle, dormant.OperationalState);
        Assert.False(dormant.IsActivelyDewatering);
        Assert.False(dormant.IsExperiencingWaterHammer);
        Assert.Equal(1.0f, dormant.SealIntegrity01);
        Assert.Equal(1.0f, dormant.UpperChamberVolume01 + dormant.LowerChamberVolume01, 3);
        Assert.Equal(96.0f + 1.55f, dormant.StaticHeadMeters, 3);

        // Stepping a dormant pump preserves quiescent invariants
        for (ulong t = 1; t <= 30; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetPump(dormantId, out dormant));
        Assert.Equal(MithrilBellowsOperationalState.Idle, dormant.OperationalState);
        Assert.Equal(0.0f, dormant.WalkingBeamAngularVelRadPerSec);
        Assert.Equal(0.0f, dormant.InstantPulseFlowLps);
        Assert.Equal(0.0f, dormant.SmoothedDischargeFlowLps);
        Assert.Equal(0.0f, dormant.TotalWaterDewateredM3);
        Assert.False(dormant.IsActivelyDewatering);
        Assert.Equal(1, engine.LatestFrame.ActivePumpCount);
        Assert.Equal(0, engine.LatestFrame.PumpingCount);

        // Missing ID & non-finite mutator guards
        Assert.False(engine.TryGetPump(0u, out _));
        Assert.False(engine.TryGetPump(999u, out _));
        Assert.False(engine.SetDriveMode(999u, MithrilBellowsDriveMode.WaterwheelBeam));
        Assert.False(engine.SetDrivePower(999u, 0.5f));
        Assert.False(engine.SetDrivePower(dormantId, float.NaN));
        Assert.False(engine.SetCounterweightMass(999u, 500.0f));
        Assert.False(engine.SetCounterweightMass(dormantId, float.PositiveInfinity));
        Assert.False(engine.SetDischargeElevation(999u, 10.0f));
        Assert.False(engine.SetDischargeElevation(dormantId, float.NegativeInfinity));
        Assert.False(engine.ReinflateAirVessel(999u, 300.0f));
        Assert.False(engine.ReinflateAirVessel(dormantId, float.NaN));
        Assert.False(engine.ScourFlushPump(999u));
        Assert.False(engine.SetSealGrade(999u, MithrilBellowsSealGrade.OiledOxHide));

        // Capacity limit (MaxPumps) and Reset()
        for (int i = 1; i < MithrilBellowsPumpEngine.MaxPumps; i++)
        {
            uint extraId = engine.RegisterPump(new Vector3(12.0f + i, 18.0f, 10.5f));
            Assert.NotEqual(0u, extraId);
        }

        Assert.Equal(MithrilBellowsPumpEngine.MaxPumps, engine.PumpCount);
        Assert.Equal(0u, engine.RegisterPump(new Vector3(99.0f, 18.0f, 10.5f)));

        engine.Reset();
        Assert.Equal(0, engine.PumpCount);
        Assert.Equal(0, engine.PlumeCount);
        Assert.Equal(0, engine.SurgeEventCount);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.PumpCount);
        Assert.Equal(1u, engine.RegisterPump(new Vector3(8.5f, 14.0f, 8.5f)));
    }

    [Fact]
    public void DoubleActingBellowsPhaseOpposition_AndClackValveCycling_OperateAcrossDriveModes()
    {
        var engine = new MithrilBellowsPumpEngine();
        uint id = engine.RegisterPump(
            new Vector3(8.5f, 16.0f, 8.5f),
            facingYawRad: 0.0f,
            shaftDepthMeters: 10.0f,
            drivePower01: 0.85f,
            counterweightMassKg: 720.0f,
            airPrechargeKPa: 260.0f,
            sealGrade: MithrilBellowsSealGrade.MithrilGasketed,
            driveMode: MithrilBellowsDriveMode.WaterwheelBeam);

        bool sawPositiveStrokeClacks = false;
        bool sawNegativeStrokeClacks = false;
        bool sawPhaseDivergence = false;
        float maxSlamObserved = 0.0f;

        for (ulong t = 1; t <= 240; t++)
        {
            engine.Step(t);
            Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode node));

            // Double-acting bellows chambers remain in strict phase opposition
            Assert.Equal(1.0f, node.UpperChamberVolume01 + node.LowerChamberVolume01, 3);
            Assert.InRange(node.UpperChamberVolume01, 0.04f, 0.96f);
            Assert.InRange(node.LowerChamberVolume01, 0.04f, 0.96f);

            if (MathF.Abs(node.UpperChamberVolume01 - node.LowerChamberVolume01) > 0.25f)
            {
                sawPhaseDivergence = true;
            }

            if (node.ClackSlamImpulse > maxSlamObserved)
            {
                maxSlamObserved = node.ClackSlamImpulse;
            }

            // Positive angular velocity compresses lower chamber (discharge lower + suction upper open)
            if (node.WalkingBeamAngularVelRadPerSec > 0.35f && t > 15)
            {
                if (node.DischargeLowerClack01 > 0.20f && node.SuctionUpperClack01 > 0.20f)
                {
                    sawPositiveStrokeClacks = true;
                }
            }

            // Negative angular velocity compresses upper chamber (discharge upper + suction lower open)
            if (node.WalkingBeamAngularVelRadPerSec < -0.35f)
            {
                if (node.DischargeUpperClack01 > 0.20f && node.SuctionLowerClack01 > 0.20f)
                {
                    sawNegativeStrokeClacks = true;
                }
            }
        }

        Assert.True(sawPhaseDivergence);
        Assert.True(sawPositiveStrokeClacks);
        Assert.True(sawNegativeStrokeClacks);
        Assert.True(maxSlamObserved > 0.10f);

        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode waterwheelNode));
        Assert.True(waterwheelNode.BellowsFlexCycles >= 1.5f);
        Assert.True(waterwheelNode.TotalWaterDewateredM3 > 0.05f);
        float waterwheelTorque = waterwheelNode.DriveTorqueNm;

        // Switching to RunicCounterweight boosts drive torque and delivery rate
        Assert.True(engine.SetDriveMode(id, MithrilBellowsDriveMode.RunicCounterweight));
        for (ulong t = 241; t <= 330; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode runicNode));
        Assert.True(runicNode.DriveTorqueNm > waterwheelTorque * 1.05f ||
                    runicNode.SmoothedDischargeFlowLps > waterwheelNode.SmoothedDischargeFlowLps * 1.05f);

        // Switching to RunawaySurge pushes stroke velocity and pulse flow higher still
        Assert.True(engine.SetDriveMode(id, MithrilBellowsDriveMode.RunawaySurge));
        for (ulong t = 331; t <= 420; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode surgeNode));
        Assert.True(surgeNode.DriveTorqueNm > runicNode.DriveTorqueNm * 1.05f ||
                    surgeNode.SmoothedDischargeFlowLps > runicNode.SmoothedDischargeFlowLps);
        Assert.True(surgeNode.IsActivelyDewatering);
    }

    [Fact]
    public void DeepShaftHydrostaticHead_StallsWeakPump_WhileCounterweightAndSealGradeRestoreLift()
    {
        var engine = new MithrilBellowsPumpEngine();

        // 56m deep shaft -> ~564.5 kPa static head; weak OiledOxHide (140 kPa) + min counterweight (120 kg) stalls
        uint id = engine.RegisterPump(
            new Vector3(12.5f, 64.0f, 12.5f),
            facingYawRad: 0.0f,
            shaftDepthMeters: 56.0f,
            drivePower01: 0.35f,
            counterweightMassKg: MithrilBellowsPumpEngine.MinCounterweightKg,
            airPrechargeKPa: 220.0f,
            sealGrade: MithrilBellowsSealGrade.OiledOxHide,
            driveMode: MithrilBellowsDriveMode.WaterwheelBeam);

        for (ulong t = 1; t <= 60; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode stalled));
        Assert.Equal(MithrilBellowsOperationalState.OverHeadStalled, stalled.OperationalState);
        Assert.False(stalled.IsActivelyDewatering);
        Assert.Equal(0.0f, stalled.InstantPulseFlowLps);
        Assert.True(stalled.StaticHeadKPa > stalled.MaxHeadCapacityKPa);
        Assert.Equal(1, engine.LatestFrame.StalledCount);

        // Upgrade seal grade, counterweight walking-beam mass, and runic drive torque to overcome deep-shaft head
        Assert.True(engine.SetSealGrade(id, MithrilBellowsSealGrade.RuneBoundVellum));
        Assert.True(engine.SetCounterweightMass(id, MithrilBellowsPumpEngine.MaxCounterweightKg));
        Assert.True(engine.SetDrivePower(id, 1.0f));
        Assert.True(engine.SetDriveMode(id, MithrilBellowsDriveMode.RunicCounterweight));

        for (ulong t = 61; t <= 160; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode lifted));
        Assert.NotEqual(MithrilBellowsOperationalState.OverHeadStalled, lifted.OperationalState);
        Assert.True(lifted.MaxHeadCapacityKPa > lifted.StaticHeadKPa);
        Assert.True(lifted.DriveTorqueNm > lifted.RequiredLiftTorqueNm * 0.72f);
        Assert.True(lifted.IsActivelyDewatering);
        Assert.True(lifted.SmoothedDischargeFlowLps > 2.0f);
        Assert.True(lifted.TotalWaterDewateredM3 > 0.0f);
        Assert.Equal(0, engine.LatestFrame.StalledCount);

        // Lowering shaft depth reduces static head and increases dewatering throughput
        float deepFlow = lifted.SmoothedDischargeFlowLps;
        float deepHead = lifted.StaticHeadKPa;
        Assert.True(engine.SetDischargeElevation(id, 10.0f));

        for (ulong t = 161; t <= 250; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode shallow));
        Assert.True(shallow.StaticHeadKPa < deepHead * 0.3f);
        Assert.True(shallow.SmoothedDischargeFlowLps > deepFlow);
    }

    [Fact]
    public void SumpSiltFoulingDegradesFlow_ScourFlushRecovers_AndReinflateAirVesselCushionsSurge()
    {
        var engine = new MithrilBellowsPumpEngine();
        var world = new VoxelWorld();
        var hydro = new DfPressurizedHydrologyEngine(24, 24, 24);
        engine.AttachHydrology(hydro);

        Vector3 pumpPos = new(10.5f, 14.0f, 10.5f);
        uint id = engine.RegisterPump(
            pumpPos,
            facingYawRad: 0.0f,
            shaftDepthMeters: 8.0f,
            drivePower01: 1.0f,
            counterweightMassKg: 900.0f,
            airPrechargeKPa: MithrilBellowsPumpEngine.StandardAtmKPa, // Undercharged to provoke water-hammer surge
            sealGrade: MithrilBellowsSealGrade.OiledOxHide,
            driveMode: MithrilBellowsDriveMode.RunawaySurge);

        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode initNode));
        int sx = (int)MathF.Floor(initNode.SumpIntakePos.X);
        int sy = (int)MathF.Floor(initNode.SumpIntakePos.Y);
        int sz = (int)MathF.Floor(initNode.SumpIntakePos.Z);

        for (int z = 4; z <= 18; z++)
        {
            for (int y = 2; y <= 18; y++)
            {
                for (int x = 4; x <= 18; x++)
                {
                    hydro.SetAir(x, y, z);
                }
            }
        }

        // Seed heavy silt + water in sump & undercharged air vessel to trigger surge events + fouling
        SeedVoxelSumpAndClearSpout(world, pumpPos, 0.0f, 8.0f);
        world.SetVoxel(sx + 1, sy, sz, Voxel.CreateSolid(MaterialId.SoilSilt, 290));
        world.SetVoxel(sx - 1, sy, sz, Voxel.CreateSolid(MaterialId.SoilClay, 290));
        hydro.AddWater(sx, sy, sz, 7);
        ref DfPressurizedFluidCell sumpCell = ref hydro.GetCell(sx, sy, sz);
        sumpCell.MudSilt = 3;
        sumpCell.SuspendedSilt = 7;

        int totalSurgeEventsSeen = 0;
        bool sawUnderchargedSurgeEvent = false;
        Span<MithrilBellowsSurgeEvent> eventScratch = stackalloc MithrilBellowsSurgeEvent[MithrilBellowsPumpEngine.MaxSurgeEvents];

        for (ulong t = 1; t <= 420; t++)
        {
            // Keep sump replenished with silty water so fouling builds continuously
            hydro.AddWater(sx, sy, sz, 7);
            ref DfPressurizedFluidCell cell = ref hydro.GetCell(sx, sy, sz);
            cell.MudSilt = 3;
            cell.SuspendedSilt = 7;

            engine.Step(t, world, hydro);
            int drained = engine.DrainSurgeEvents(eventScratch);
            totalSurgeEventsSeen += drained;
            for (int e = 0; e < drained; e++)
            {
                if (eventScratch[e].IsAirVesselUndercharged != 0)
                {
                    sawUnderchargedSurgeEvent = true;
                }
            }
        }

        // Draining clears surge queue
        Assert.Equal(0, engine.SurgeEventCount);
        Assert.True(totalSurgeEventsSeen > 0);
        Assert.True(sawUnderchargedSurgeEvent);

        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode fouled));
        Assert.True(fouled.SumpSiltFouling01 > 0.12f);
        Assert.True(fouled.SuctionConductance01 < 0.90f);
        Assert.True(fouled.ClackLeakage01 > 0.10f);
        float preScourFouling = fouled.SumpSiltFouling01;
        float preScourLeakage = fouled.ClackLeakage01;
        float preReinflateHammer = fouled.WaterHammerIndex01;

        // Reinflate air vessel -> raises precharge, gas fraction, and immediately drops water-hammer index
        Assert.True(engine.ReinflateAirVessel(id, 460.0f));
        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode reinflated));
        Assert.Equal(460.0f, reinflated.AirVesselPrechargeKPa);
        Assert.True(reinflated.AirVesselGasFraction01 >= 0.58f);
        Assert.True(reinflated.AirVesselPressureKPa >= 460.0f);
        Assert.True(reinflated.WaterHammerIndex01 <= (preReinflateHammer * 0.36f) + 1e-4f);

        // Scour-flush pump -> clears silt fouling & clack leakage, enters SiltScourFlush mode
        Assert.True(engine.ScourFlushPump(id));
        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode flushing));
        Assert.Equal(MithrilBellowsDriveMode.SiltScourFlush, flushing.DriveMode);
        Assert.Equal((byte)1, flushing.IsScourFlushing);
        Assert.True(flushing.ScourFlushCooldownSec > 2.0f);
        Assert.True(flushing.SumpSiltFouling01 < preScourFouling);
        Assert.True(flushing.ClackLeakage01 < preScourLeakage);
        Assert.True(flushing.TotalSiltScouredKg > 0.0f);

        // Clear sump silt and run past 2.4s scour-flush cooldown
        world.SetVoxel(sx + 1, sy, sz, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 7));
        world.SetVoxel(sx - 1, sy, sz, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 7));
        for (ulong t = 421; t <= 620; t++)
        {
            hydro.AddWater(sx, sy, sz, 7);
            ref DfPressurizedFluidCell cleanCell = ref hydro.GetCell(sx, sy, sz);
            cleanCell.MudSilt = 0;
            cleanCell.SuspendedSilt = 0;

            engine.Step(t, world, hydro);
        }

        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode recovered));
        Assert.Equal((byte)0, recovered.IsScourFlushing);
        Assert.Equal(MithrilBellowsDriveMode.WaterwheelBeam, recovered.DriveMode);
        Assert.True(recovered.SumpSiltFouling01 < preScourFouling * 0.5f);
        Assert.True(recovered.SuctionConductance01 > 0.90f);
        Assert.True(recovered.SurgeDampingRatio01 > 0.65f);
        Assert.True(recovered.IsActivelyDewatering);
        Assert.True(recovered.SmoothedDischargeFlowLps > 1.0f);
    }

    [Fact]
    public void HydrologyVoxelWorldUnifiedFieldAndCausalFluxBus_CoupleDewateringAndPressurePulses()
    {
        var engine = new MithrilBellowsPumpEngine();
        var world = new VoxelWorld();
        var hydro = new DfPressurizedHydrologyEngine(24, 24, 24);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachHydrology(hydro);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 pumpPos = new(10.5f, 16.0f, 10.5f);
        uint id = engine.RegisterPump(
            pumpPos,
            facingYawRad: 0.0f,
            shaftDepthMeters: 8.0f,
            drivePower01: 0.95f,
            counterweightMassKg: 820.0f,
            airPrechargeKPa: 280.0f,
            sealGrade: MithrilBellowsSealGrade.MithrilGasketed,
            driveMode: MithrilBellowsDriveMode.WaterwheelBeam);

        Assert.True(engine.TryGetPump(id, out MithrilBellowsPumpNode node));
        int sx = (int)MathF.Floor(node.SumpIntakePos.X);
        int sy = (int)MathF.Floor(node.SumpIntakePos.Y);
        int sz = (int)MathF.Floor(node.SumpIntakePos.Z);
        int dx = (int)MathF.Floor(node.DischargeSpoutPos.X);
        int dy = (int)MathF.Floor(node.DischargeSpoutPos.Y);
        int dz = (int)MathF.Floor(node.DischargeSpoutPos.Z);

        for (int z = 4; z <= 18; z++)
        {
            for (int y = 4; y <= 20; y++)
            {
                for (int x = 4; x <= 18; x++)
                {
                    hydro.SetAir(x, y, z);
                }
            }
        }

        SeedVoxelSumpAndClearSpout(world, pumpPos, 0.0f, 8.0f);
        hydro.AddWater(sx, sy, sz, 7);

        for (ulong t = 1; t <= 120; t++)
        {
            hydro.AddWater(sx, sy, sz, 7);
            engine.Step(t, world, hydro, unifiedField, fluxBus);
        }

        Assert.True(engine.TryGetPump(id, out node));
        Assert.Equal((byte)1, node.HasHydrologySumpLink);
        Assert.Equal((byte)1, node.HasVoxelSumpWater);
        Assert.True(node.CoupledVoxelsCount > 0);
        Assert.True(engine.LatestFrame.CoupledVoxelsStepped > 0);
        Assert.True(engine.LatestFrame.ActivePlumeCount > 0);

        // Discharge spout deposited water into VoxelWorld (dy - 1), DfPressurizedHydrologyEngine, and UnifiedPotentialField
        Voxel spoutWater = world.GetVoxel(dx, dy - 1, dz);
        Assert.True(spoutWater.IsFluid && spoutWater.Material == MaterialId.LiquidWater);
        Assert.True(hydro.TryGetCellSample(dx, dy, dz, out DfPressurizedFluidCell spoutHydroCell));
        Assert.True(spoutHydroCell.WaterDepth > 0);

        Assert.True(unifiedField.TryGetCell(dx, dy, dz, out UnifiedCellState spoutUnified));
        Assert.True(spoutUnified.WaterMassKg > 0.0f);

        // CausalFluxBus received HydrologyPressure quanta from the discharge spout
        Assert.True(fluxBus.TotalEmittedCount > 0);
        float sampledHydroFlux = fluxBus.Sample(node.DischargeSpoutPos, CausalFluxKind.HydrologyPressure, 120UL);
        Assert.True(sampledHydroFlux > 0.0f);
    }

    [Fact]
    public void DoubleBufferedSnapshot_ReadWriteParity_AndConcurrentReaderSwap_StayLockFreeAndConsistent()
    {
        var engine = new MithrilBellowsPumpEngine();
        var manualSnapshot = new MithrilBellowsPumpSnapshot();

        uint p1 = engine.RegisterPump(new Vector3(6.5f, 16.0f, 6.5f), 0.25f, 10.0f, 0.90f, 760.0f, 260.0f, MithrilBellowsSealGrade.MithrilGasketed, MithrilBellowsDriveMode.WaterwheelBeam);
        uint p2 = engine.RegisterPump(new Vector3(14.5f, 20.0f, 14.5f), 1.57f, 16.0f, 0.85f, 1100.0f, 340.0f, MithrilBellowsSealGrade.RuneBoundVellum, MithrilBellowsDriveMode.RunicCounterweight);
        Assert.NotEqual(0u, p1);
        Assert.NotEqual(0u, p2);

        // Before first step, published buffer points to initial uninitialized back-buffer
        MithrilBellowsPumpSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.False(initial.Initialized);

        for (ulong t = 1; t <= 90; t++)
        {
            engine.Step(t);
        }

        engine.CaptureSnapshot(manualSnapshot);
        MithrilBellowsPumpSnapshot published = engine.SnapshotBuffer.Current;

        Assert.True(published.Initialized);
        Assert.True(manualSnapshot.Initialized);
        Assert.NotSame(manualSnapshot, published);
        Assert.Equal(2, published.PumpCount);
        Assert.Equal(published.PumpCount, manualSnapshot.PumpCount);
        Assert.Equal(published.PlumeCount, manualSnapshot.PlumeCount);
        Assert.Equal(engine.LatestFrame.MicroTickIndex, published.Frame.MicroTickIndex);
        Assert.Equal(engine.LatestFrame.TotalDischargeFlowLps, published.Frame.TotalDischargeFlowLps);
        Assert.Equal(engine.LatestFrame.TotalWaterDewateredM3, published.Frame.TotalWaterDewateredM3);
        Assert.Equal(published.Frame.TotalDischargeFlowLps, manualSnapshot.Frame.TotalDischargeFlowLps);

        for (int i = 0; i < published.PumpCount; i++)
        {
            Assert.Equal(engine.Pumps[i].PumpId, published.Pumps[i].PumpId);
            Assert.Equal(engine.Pumps[i].OperationalState, published.Pumps[i].OperationalState);
            Assert.Equal(engine.Pumps[i].UpperChamberVolume01, published.Pumps[i].UpperChamberVolume01);
            Assert.Equal(engine.Pumps[i].LowerChamberVolume01, published.Pumps[i].LowerChamberVolume01);
            Assert.Equal(engine.Pumps[i].AirVesselPressureKPa, published.Pumps[i].AirVesselPressureKPa);
            Assert.Equal(engine.Pumps[i].SmoothedDischargeFlowLps, published.Pumps[i].SmoothedDischargeFlowLps);
            Assert.Equal(manualSnapshot.Pumps[i].TotalWaterDewateredM3, published.Pumps[i].TotalWaterDewateredM3);
        }

        for (int i = 0; i < published.PlumeCount; i++)
        {
            Assert.Equal(engine.Plumes[i].PumpId, published.Plumes[i].PumpId);
            Assert.Equal(engine.Plumes[i].DischargeFlowLps, published.Plumes[i].DischargeFlowLps);
            Assert.Equal(manualSnapshot.Plumes[i].JetVelocityMps, published.Plumes[i].JetVelocityMps);
        }

        // Verify double-buffer swap alternates cleanly between the two preallocated back-buffers
        MithrilBellowsPumpSnapshot beforeSwap = engine.SnapshotBuffer.Current;
        engine.Step(91UL);
        MithrilBellowsPumpSnapshot afterOneStep = engine.SnapshotBuffer.Current;
        Assert.NotSame(beforeSwap, afterOneStep);
        Assert.Equal(91UL, afterOneStep.Frame.MicroTickIndex);

        engine.Step(92UL);
        MithrilBellowsPumpSnapshot afterTwoSteps = engine.SnapshotBuffer.Current;
        Assert.Same(beforeSwap, afterTwoSteps);
        Assert.Equal(92UL, afterTwoSteps.Frame.MicroTickIndex);

        // Concurrent reader/writer test on DoubleBufferedSnapshot<MithrilBellowsPumpSnapshot> using immutable per-tick captures
        var standaloneBuffer = new DoubleBufferedSnapshot<MithrilBellowsPumpSnapshot>(new MithrilBellowsPumpSnapshot());
        using var stopCts = new CancellationTokenSource();
        using var readerStarted = new ManualResetEventSlim(false);
        long readerSamples = 0;
        Task readerTask = Task.Run(() =>
        {
            readerStarted.Set();
            ulong lastSeenTick = 0;
            while (!stopCts.IsCancellationRequested)
            {
                MithrilBellowsPumpSnapshot snap = standaloneBuffer.Current;
                Assert.NotNull(snap);
                if (snap.Initialized)
                {
                    Assert.Equal(2, snap.PumpCount);
                    Assert.True(snap.Frame.MicroTickIndex >= lastSeenTick);
                    lastSeenTick = snap.Frame.MicroTickIndex;

                    for (int i = 0; i < snap.PumpCount; i++)
                    {
                        float sumVol = snap.Pumps[i].UpperChamberVolume01 + snap.Pumps[i].LowerChamberVolume01;
                        Assert.True(float.IsFinite(sumVol) && MathF.Abs(sumVol - 1.0f) < 0.01f);
                    }
                }

                Interlocked.Increment(ref readerSamples);
            }
        });

        readerStarted.Wait();

        for (ulong t = 93; t <= 240; t++)
        {
            engine.Step(t);
            var copy = new MithrilBellowsPumpSnapshot();
            engine.CaptureSnapshot(copy);
            standaloneBuffer.Publish(copy);
        }

        SpinWait.SpinUntil(() => Volatile.Read(ref readerSamples) > 0, millisecondsTimeout: 2000);
        stopCts.Cancel();
        readerTask.Wait();
        Assert.True(Volatile.Read(ref readerSamples) > 0);
        Assert.Equal(240UL, standaloneBuffer.Current.Frame.MicroTickIndex);
    }

    [Fact]
    public void ChaosFuzzing_1000Ticks_AcrossExtremeInputs_HasZeroSteadyStateGcAndBoundedInvariants()
    {
        var engine = new MithrilBellowsPumpEngine();
        var world = new VoxelWorld();
        var hydro = new DfPressurizedHydrologyEngine(32, 32, 32);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var manualSnapshot = new MithrilBellowsPumpSnapshot();

        // Pre-materialize VoxelWorld chunks across all possible sump/spout elevations (y in [-96..31], x,z in [0..31])
        for (int cy = -6; cy <= 1; cy++)
        {
            for (int cz = 0; cz <= 1; cz++)
            {
                for (int cx = 0; cx <= 1; cx++)
                {
                    world.SetVoxel(cx * 16, cy * 16, cz * 16, Voxel.CreateSolid(MaterialId.RockBasalt, 290));
                }
            }
        }

        // Pre-materialize UnifiedPotentialField chunks covering all pump, sump, and spout coordinates
        for (int cy = -6; cy <= 2; cy++)
        {
            for (int cz = -1; cz <= 2; cz++)
            {
                for (int cx = -1; cx <= 2; cx++)
                {
                    unifiedField.EnsureChunkSlot(cx, cy, cz);
                }
            }
        }

        for (int z = 2; z <= 28; z++)
        {
            for (int y = 2; y <= 28; y++)
            {
                for (int x = 2; x <= 28; x++)
                {
                    hydro.SetAir(x, y, z);
                }
            }
        }

        Vector3 p1 = new(6.5f, 22.0f, 6.5f);
        Vector3 p2 = new(20.5f, 22.0f, 6.5f);
        Vector3 p3 = new(6.5f, 22.0f, 20.5f);
        Vector3 p4 = new(20.5f, 22.0f, 20.5f);

        SeedVoxelSumpAndClearSpout(world, p1, 0.0f, 8.0f);
        SeedVoxelSumpAndClearSpout(world, p2, 1.0f, 12.0f);
        SeedVoxelSumpAndClearSpout(world, p3, 2.0f, 16.0f);
        SeedVoxelSumpAndClearSpout(world, p4, 3.0f, 6.0f);

        engine.AttachHydrology(hydro);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        uint id1 = engine.RegisterPump(p1, 0.0f, 8.0f, 0.85f, 680.0f, 240.0f, MithrilBellowsSealGrade.OiledOxHide, MithrilBellowsDriveMode.WaterwheelBeam);
        uint id2 = engine.RegisterPump(p2, 1.0f, 12.0f, 0.95f, 1200.0f, 380.0f, MithrilBellowsSealGrade.TallowWyrmHide, MithrilBellowsDriveMode.RunicCounterweight);
        uint id3 = engine.RegisterPump(p3, 2.0f, 16.0f, 1.0f, 2000.0f, 110.0f, MithrilBellowsSealGrade.MithrilGasketed, MithrilBellowsDriveMode.RunawaySurge);
        uint id4 = engine.RegisterPump(p4, 3.0f, 6.0f, 0.60f, 400.0f, 540.0f, MithrilBellowsSealGrade.RuneBoundVellum, MithrilBellowsDriveMode.WaterwheelBeam);

        Span<MithrilBellowsSurgeEvent> surgeScratch = stackalloc MithrilBellowsSurgeEvent[MithrilBellowsPumpEngine.MaxSurgeEvents];

        // Warmup 25 ticks prior to zero-allocation measurement
        for (ulong t = 1; t <= 25; t++)
        {
            engine.UpdateSimulation(t, MithrilBellowsPumpEngine.FixedDeltaTime, world, hydro, unifiedField, fluxBus);
            engine.DrainSurgeEvents(surgeScratch);
            engine.CaptureSnapshot(manualSnapshot);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long before = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x517CC1B7U;
        for (ulong t = 26; t <= 1025; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 9UL) == 0UL)
            {
                uint targetId = (rng & 3U) switch
                {
                    0U => id1,
                    1U => id2,
                    2U => id3,
                    _ => id4
                };

                float extremePower = -0.5f + (((rng >> 4) & 31U) * 0.08f);
                engine.SetDrivePower(targetId, extremePower);

                float extremeCounterweight = 40.0f + (((rng >> 9) & 63U) * 48.0f);
                engine.SetCounterweightMass(targetId, extremeCounterweight);

                float extremeDepth = 0.5f + (((rng >> 15) & 63U) * 1.8f);
                engine.SetDischargeElevation(targetId, extremeDepth);

                MithrilBellowsDriveMode mode = (MithrilBellowsDriveMode)((rng >> 21) % 5U);
                engine.SetDriveMode(targetId, mode);
            }

            if ((t % 29UL) == 0UL)
            {
                uint targetId = ((rng >> 2) & 1U) == 0U ? id2 : id4;
                MithrilBellowsSealGrade grade = (MithrilBellowsSealGrade)((rng >> 7) % 4U);
                engine.SetSealGrade(targetId, grade);
            }

            if ((t % 37UL) == 0UL)
            {
                engine.ReinflateAirVessel(id3, 80.0f + (((rng >> 10) & 31U) * 28.0f));
            }

            if ((t % 67UL) == 0UL)
            {
                engine.ScourFlushPump(id1);
            }

            // Inject NaN / Inf invalid mutators that must safely no-op without allocating or corrupting state
            if ((t % 53UL) == 0UL)
            {
                engine.SetDrivePower(id1, float.NaN);
                engine.SetCounterweightMass(id2, float.PositiveInfinity);
                engine.SetDischargeElevation(id3, float.NegativeInfinity);
                engine.ReinflateAirVessel(id4, float.NaN);
            }

            // Fuzz jittered / extreme deltaTime passed to UpdateSimulation (Law I ignores jitter)
            float jitterDt = (t % 7UL) == 0UL ? float.NaN : ((rng & 15U) * 0.025f);
            engine.UpdateSimulation(t, jitterDt, world, hydro, unifiedField, fluxBus);
            engine.DrainSurgeEvents(surgeScratch);
            engine.CaptureSnapshot(manualSnapshot);
            MithrilBellowsPumpSnapshot published = engine.SnapshotBuffer.Current;

            ref readonly MithrilBellowsPumpSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActivePumpCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.PumpCount == 4);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(float.IsFinite(frame.MeanHeadPressureKPa) && frame.MeanHeadPressureKPa >= 0.0f);
            Assert.True(float.IsFinite(frame.MeanAirVesselPressureKPa) && frame.MeanAirVesselPressureKPa >= MithrilBellowsPumpEngine.StandardAtmKPa);
            Assert.True(float.IsFinite(frame.MeanSiltFouling01) && frame.MeanSiltFouling01 >= 0.0f && frame.MeanSiltFouling01 <= 1.0f);
            Assert.True(float.IsFinite(frame.TotalDischargeFlowLps) && frame.TotalDischargeFlowLps >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalWaterDewateredM3) && frame.TotalWaterDewateredM3 >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalSiltScouredKg) && frame.TotalSiltScouredKg >= 0.0f);

            for (int i = 0; i < published.PumpCount; i++)
            {
                ref readonly MithrilBellowsPumpNode node = ref published.Pumps[i];
                Assert.True(float.IsFinite(node.WalkingBeamAngleRad) && MathF.Abs(node.WalkingBeamAngleRad) <= MithrilBellowsPumpEngine.MaxBeamStrokeRad + 1e-4f);
                Assert.True(float.IsFinite(node.WalkingBeamAngularVelRadPerSec));
                Assert.True(float.IsFinite(node.UpperChamberVolume01) && node.UpperChamberVolume01 >= 0.04f && node.UpperChamberVolume01 <= 0.96f);
                Assert.True(float.IsFinite(node.LowerChamberVolume01) && node.LowerChamberVolume01 >= 0.04f && node.LowerChamberVolume01 <= 0.96f);
                Assert.True(MathF.Abs((node.UpperChamberVolume01 + node.LowerChamberVolume01) - 1.0f) < 1e-3f);
                Assert.True(float.IsFinite(node.SealIntegrity01) && node.SealIntegrity01 >= 0.20f && node.SealIntegrity01 <= 1.0f);
                Assert.True(float.IsFinite(node.SuctionUpperClack01) && node.SuctionUpperClack01 >= 0.0f && node.SuctionUpperClack01 <= 1.01f);
                Assert.True(float.IsFinite(node.SuctionLowerClack01) && node.SuctionLowerClack01 >= 0.0f && node.SuctionLowerClack01 <= 1.01f);
                Assert.True(float.IsFinite(node.DischargeUpperClack01) && node.DischargeUpperClack01 >= 0.0f && node.DischargeUpperClack01 <= 1.01f);
                Assert.True(float.IsFinite(node.DischargeLowerClack01) && node.DischargeLowerClack01 >= 0.0f && node.DischargeLowerClack01 <= 1.01f);
                Assert.True(float.IsFinite(node.SumpSiltFouling01) && node.SumpSiltFouling01 >= 0.0f && node.SumpSiltFouling01 <= 0.96f);
                Assert.True(float.IsFinite(node.SuctionConductance01) && node.SuctionConductance01 >= 0.08f && node.SuctionConductance01 <= 1.0f);
                Assert.True(float.IsFinite(node.AirVesselGasFraction01) && node.AirVesselGasFraction01 >= 0.14f && node.AirVesselGasFraction01 <= 0.92f);
                Assert.True(float.IsFinite(node.AirVesselPressureKPa) && node.AirVesselPressureKPa >= MithrilBellowsPumpEngine.StandardAtmKPa && node.AirVesselPressureKPa <= MithrilBellowsPumpEngine.MaxAirVesselPressureKPa);
                Assert.True(float.IsFinite(node.SurgeDampingRatio01) && node.SurgeDampingRatio01 >= 0.08f && node.SurgeDampingRatio01 <= 1.0f);
                Assert.True(float.IsFinite(node.WaterHammerIndex01) && node.WaterHammerIndex01 >= 0.0f && node.WaterHammerIndex01 <= 1.0f);
                Assert.True(float.IsFinite(node.SmoothedDischargeFlowLps) && node.SmoothedDischargeFlowLps >= 0.0f);
                Assert.True(float.IsFinite(node.TotalWaterDewateredM3) && node.TotalWaterDewateredM3 >= 0.0f);
            }

            for (int p = 0; p < published.PlumeCount; p++)
            {
                ref readonly MithrilBellowsDischargePlume plume = ref published.Plumes[p];
                Assert.True(float.IsFinite(plume.SpoutOrigin.X) && float.IsFinite(plume.SpoutOrigin.Y) && float.IsFinite(plume.SpoutOrigin.Z));
                Assert.True(float.IsFinite(plume.PlumeApex.X) && float.IsFinite(plume.PlumeApex.Y) && float.IsFinite(plume.PlumeApex.Z));
                Assert.True(float.IsFinite(plume.DischargeFlowLps) && plume.DischargeFlowLps >= 0.0f);
                Assert.True(float.IsFinite(plume.JetVelocityMps) && plume.JetVelocityMps > 0.0f);
                Assert.True(float.IsFinite(plume.RadiusMeters) && plume.RadiusMeters > 0.0f);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(before, after);
        Assert.True(engine.TryGetPump(id1, out _));
        Assert.True(engine.TryGetPump(id4, out _));
    }
}
