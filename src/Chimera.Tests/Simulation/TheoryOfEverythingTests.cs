using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Psychology;
using Chimera.Core.Simulation;
using Xunit;

namespace Chimera.Tests.Simulation;

/// <summary>
/// Falsifiable MimicNow "Claude Conjecture" xUnit gate (<c>C1</c>, <c>C2</c>, <c>C3</c>)
/// per <c>docs/CHIMERA_THEORY_OF_EVERYTHING_BLUEPRINT.md</c> (§6):
/// <list type="bullet">
/// <item><description><c>C1</c>: Mass-energy, elastic stress, and trophic biomass conservation across 1,000+ ticks and multi-rate <see cref="AllostaticPriority"/> accumulators.</description></item>
/// <item><description><c>C2</c>: Monotone Lyapunov relaxation (<c>Delta V &lt;= 0</c>) unforced and CFL-bounded finite stability under forced perturbations.</description></item>
/// <item><description><c>C3</c>: Zero baseline mood drift (<c>0.32f</c>), Kelvin &lt;-&gt; Urist bijection parity, and <c>0 B</c> steady-state GC across 1,000+ ticks.</description></item>
/// </list>
/// </summary>
public sealed class TheoryOfEverythingTests
{
    private const float Dt60Hz = SimulationConstants.FixedMicroDeltaTime;

    [Fact]
    public void C1_Conservation_ThermalFluidStressAndTrophicBiomass_Across1000TicksAndMultiRateAccumulators()
    {
        var field = new UnifiedPotentialField(
            maxChunks: 8,
            crustalWidthX: 16,
            crustalDepthZ: 16,
            maxCrops: 64,
            maxRooms: 16,
            maxRoomEdges: 32);
        var bus = new CausalFluxBus();

        // Activate two adjacent 16x16x16 chunks across x = 15 | 16 boundary.
        int slotA = field.EnsureChunkSlot(0, 0, 0);
        int slotB = field.EnsureChunkSlot(1, 0, 0);
        Assert.True(slotA >= 0 && slotB >= 0);

        // Assign distinct AllostaticPriority cadences: chunk (0,0,0) at 60Hz, chunk (1,0,0) throttled at 1Hz (divisor 60).
        Assert.True(field.SetChunkPriority(0, 0, 0, new AllostaticPriorityState
        {
            Priority01 = 0.90f,
            RateDivisor = AllostaticPriority.Divisor60Hz,
            TicksSinceLastPromotion = 0,
            LastEvaluatedTick = 0UL
        }));
        Assert.True(field.SetChunkPriority(1, 0, 0, new AllostaticPriorityState
        {
            Priority01 = 0.05f,
            RateDivisor = AllostaticPriority.Divisor1Hz,
            TicksSinceLastPromotion = 0,
            LastEvaluatedTick = 0UL
        }));

        // Seed localized 3D multi-physics & trophic gradients near the (15,2,4) <-> (16,2,4) chunk boundary.
        // Isolate the 1D x=13..18 channel with impermeable orthogonal walls (y=1,3; z=3,5) so it does not drain laterally into dry 3D air/void.
        // Moderate permeability ensures throttled 1Hz accumulator never drains below 0 mass before flush.
        for (int x = 13; x <= 18; x++)
        {
            var wall = UnifiedCellState.CreateDefault();
            wall.PermeabilityM2 = 0.0f;
            wall.ThermalConductivityWmk = 0.0f;
            wall.AcousticImpedance = 0.0f;
            Assert.True(field.SetCell(x, 1, 4, in wall));
            Assert.True(field.SetCell(x, 3, 4, in wall));
            Assert.True(field.SetCell(x, 2, 3, in wall));
            Assert.True(field.SetCell(x, 2, 5, in wall));

            var cell = UnifiedCellState.CreateDefault();
            cell.PermeabilityM2 = 1.0e-5f;
            cell.ThermalConductivityWmk = 4.5f;
            cell.WaterMassKg = x <= 15 ? 400.0f : 120.0f;
            cell.HydrostaticHeadMeters = cell.WaterMassKg / 1000.0f;
            cell.SiltMassKg = x <= 15 ? 60.0f : 15.0f;
            cell.SteamMassKg = x == 15 ? 10.0f : 2.0f;
            cell.SlurryPackingFraction = Math.Clamp(cell.SiltMassKg / (cell.WaterMassKg + cell.SiltMassKg), 0.0f, UnifiedCellState.MaxSlurryPackingFraction);
            cell.ElasticStressPa = x <= 15 ? 45_000.0f : 5_000.0f;
            cell.NutrientCarbonMassKg = x <= 15 ? 40.0f : 8.0f;
            cell.SubstrateMoisture01 = x <= 15 ? 0.85f : 0.25f;
            cell.MycelialCharge01 = x <= 15 ? 0.70f : 0.10f;
            Assert.True(field.SetCell(x, 2, 4, in cell));
        }
        Assert.True(field.AddThermalEnthalpy(15, 2, 4, 240_000.0f));
        Assert.True(field.AddThermalEnthalpy(14, 2, 4, 120_000.0f));

        // Seed 2D crustal projection with mixed 60Hz and 1Hz (throttled) neighbors.
        var crustalFast = CrustalProjectionCell.CreateDefault();
        crustalFast.ShearStressPa = 30_000.0f;
        crustalFast.RunoffMassKg = 500.0f;
        crustalFast.SurfaceWaterDepthMeters = 0.5f;
        crustalFast.SiltLoadKg = 45.0f;
        Assert.True(field.SetCrustalCell(6, 6, in crustalFast));

        var crustalSlow = CrustalProjectionCell.CreateDefault();
        crustalSlow.ShearStressPa = 4_000.0f;
        crustalSlow.RunoffMassKg = 100.0f;
        crustalSlow.SurfaceWaterDepthMeters = 0.1f;
        crustalSlow.SiltLoadKg = 10.0f;
        crustalSlow.Priority = new AllostaticPriorityState
        {
            Priority01 = 0.05f,
            RateDivisor = AllostaticPriority.Divisor1Hz,
            TicksSinceLastPromotion = 0,
            LastEvaluatedTick = 0UL
        };
        Assert.True(field.SetCrustalCell(7, 6, in crustalSlow));

        // Seed sparse crops coupled to soil cells (60Hz and 4Hz).
        Assert.True(field.SetCropSlot(15, 2, 4, new SparseCropSlot
        {
            BiomassKg = 2.5f,
            GrowthProgress01 = 0.2f,
            Moisture01 = 0.4f,
            MycelialCharge01 = 0.2f,
            Priority = new AllostaticPriorityState { Priority01 = 0.9f, RateDivisor = AllostaticPriority.Divisor60Hz },
            CropKindRaw = 1
        }));
        Assert.True(field.SetCropSlot(16, 2, 4, new SparseCropSlot
        {
            BiomassKg = 1.5f,
            GrowthProgress01 = 0.1f,
            Moisture01 = 0.2f,
            MycelialCharge01 = 0.1f,
            Priority = new AllostaticPriorityState { Priority01 = 0.25f, RateDivisor = AllostaticPriority.Divisor4Hz },
            CropKindRaw = 1
        }));

        // Seed 3-room trophic graph via TrophicBiomassRegister with mixed cadences (60Hz, 15Hz, 1Hz).
        var producerR1 = new TrophicBiomassRegister(1, TrophicLevel.PrimaryProducer, 20.0f, 120.0f);
        var consumerR1 = new TrophicBiomassRegister(2, TrophicLevel.PrimaryConsumer, 8.0f, 60.0f);
        var detritusR1 = new TrophicBiomassRegister(3, TrophicLevel.Scavenger, 60.0f, 200.0f);
        Assert.True(producerR1.SyncToUnifiedField(field, roomId: 1, new Vector3(15f, 2f, 4f)));
        Assert.True(consumerR1.SyncToUnifiedField(field, roomId: 1, new Vector3(15f, 2f, 4f)));
        Assert.True(detritusR1.SyncToUnifiedField(field, roomId: 1, new Vector3(15f, 2f, 4f)));

        Assert.True(field.TryGetRoomNode(1, out var r1));
        r1.MeanTemperatureKelvin = 315.15f;
        r1.MeanMoisture01 = 0.8f;
        Assert.True(field.SetRoomNode(1, in r1));

        var producerR2 = new TrophicBiomassRegister(1, TrophicLevel.PrimaryProducer, 10.0f, 120.0f);
        var predatorR2 = new TrophicBiomassRegister(4, TrophicLevel.SecondaryConsumer, 4.0f, 40.0f);
        var detritusR2 = new TrophicBiomassRegister(3, TrophicLevel.Scavenger, 15.0f, 200.0f);
        Assert.True(producerR2.SyncToUnifiedField(field, roomId: 2, new Vector3(24f, 2f, 4f)));
        Assert.True(predatorR2.SyncToUnifiedField(field, roomId: 2, new Vector3(24f, 2f, 4f)));
        Assert.True(detritusR2.SyncToUnifiedField(field, roomId: 2, new Vector3(24f, 2f, 4f)));

        Assert.True(field.TryGetRoomNode(2, out var r2));
        r2.MeanTemperatureKelvin = 285.15f;
        r2.Priority = new AllostaticPriorityState { Priority01 = 0.05f, RateDivisor = AllostaticPriority.Divisor1Hz };
        Assert.True(field.SetRoomNode(2, in r2));

        var detritusR3 = new TrophicBiomassRegister(3, TrophicLevel.Scavenger, 5.0f, 200.0f);
        Assert.True(detritusR3.SyncToUnifiedField(field, roomId: 3, new Vector3(32f, 2f, 4f)));
        Assert.True(field.TryGetRoomNode(3, out var r3));
        r3.Priority = new AllostaticPriorityState { Priority01 = 0.50f, RateDivisor = AllostaticPriority.Divisor15Hz };
        Assert.True(field.SetRoomNode(3, in r3));

        Assert.True(field.EnsureRoomEdge(1, 2, conductance: 0.25f) >= 0);
        Assert.True(field.EnsureRoomEdge(2, 3, conductance: 0.20f) >= 0);

        // Snapshot baseline stocks at t = 0
        ConservationStocks q0 = CaptureConservationStocks(field);

        // Phase A (ticks 1..60): Inject known CausalFluxBus boundary impulses (H_RUA boundary flux).
        double injectedThermalJ = 0.0;
        double injectedFluidKg = 0.0;
        double injectedStressNs = 0.0;
        double injectedTrophicKg = 0.0;

        for (ulong tick = 1UL; tick <= 60UL; tick++)
        {
            if (tick % 15UL == 0UL)
            {
                const float qTherm = 12_000.0f;
                const float qFluid = 25.0f;
                const float qStress = 1_500.0f;
                const float qBio = 50.0f; // IngestCausalFluxBus scales BioElectricSomatic by 0.01f -> 0.5 kg

                bus.Emit(CausalFluxQuantum.Create(new Vector3(15.2f, 2.2f, 4.2f), qTherm, 8.0f, tick, CausalFluxKind.Thermal));
                injectedThermalJ += qTherm;

                bus.Emit(CausalFluxQuantum.Create(new Vector3(15.2f, 2.2f, 4.2f), qFluid, 8.0f, tick, CausalFluxKind.HydrologyPressure));
                injectedFluidKg += qFluid;

                bus.Emit(CausalFluxQuantum.Create(new Vector3(6.2f, 2.2f, 6.2f), qStress, 8.0f, tick, CausalFluxKind.SeismicStrain));
                injectedStressNs += qStress;

                bus.Emit(CausalFluxQuantum.Create(new Vector3(16.2f, 2.2f, 4.2f), qBio, 8.0f, tick, CausalFluxKind.BioElectricSomatic));
                injectedTrophicKg += qBio * 0.01f;
            }

            field.StepTick(tick, fluxBus: bus);
        }

        ConservationStocks qAfterBoundary = CaptureConservationStocks(field);
        Assert.InRange(Math.Abs(qAfterBoundary.CellThermalEnthalpyJ - (q0.CellThermalEnthalpyJ + injectedThermalJ)), 0.0, Math.Max(1.0, Math.Abs(q0.CellThermalEnthalpyJ + injectedThermalJ) * 1e-4));
        Assert.InRange(Math.Abs(qAfterBoundary.RoomThermalEnthalpyJ - q0.RoomThermalEnthalpyJ), 0.0, Math.Max(1.0, Math.Abs(q0.RoomThermalEnthalpyJ) * 1e-4));
        Assert.InRange(Math.Abs(qAfterBoundary.TotalFluidAndSiltKg - (q0.TotalFluidAndSiltKg + injectedFluidKg)), 0.0, Math.Max(0.1, (q0.TotalFluidAndSiltKg + injectedFluidKg) * 1e-4));
        Assert.InRange(Math.Abs(qAfterBoundary.TotalCellElasticStressPa - (q0.TotalCellElasticStressPa + injectedStressNs)), 0.0, Math.Max(1.0, Math.Abs(q0.TotalCellElasticStressPa + injectedStressNs) * 1e-4));
        Assert.InRange(Math.Abs(qAfterBoundary.TotalCrustalShearStressPa - (q0.TotalCrustalShearStressPa + injectedStressNs)), 0.0, Math.Max(1.0, Math.Abs(q0.TotalCrustalShearStressPa + injectedStressNs) * 1e-4));
        Assert.InRange(Math.Abs(qAfterBoundary.TotalTrophicBiomassKg - (q0.TotalTrophicBiomassKg + injectedTrophicKg)), 0.0, Math.Max(0.05, (q0.TotalTrophicBiomassKg + injectedTrophicKg) * 1e-4));

        // Phase B (ticks 61..1260 = 1,200 closed ticks): zero boundary flux, switch chunk (1,0,0) across cadences.
        ConservationStocks qClosedStart = qAfterBoundary;
        for (ulong tick = 61UL; tick <= 1260UL; tick++)
        {
            if (tick == 360UL)
            {
                Assert.True(field.SetChunkPriority(1, 0, 0, new AllostaticPriorityState
                {
                    Priority01 = 0.50f,
                    RateDivisor = AllostaticPriority.Divisor15Hz,
                    TicksSinceLastPromotion = 0,
                    LastEvaluatedTick = tick
                }));
            }
            else if (tick == 720UL)
            {
                Assert.True(field.SetChunkPriority(1, 0, 0, new AllostaticPriorityState
                {
                    Priority01 = 0.25f,
                    RateDivisor = AllostaticPriority.Divisor4Hz,
                    TicksSinceLastPromotion = 0,
                    LastEvaluatedTick = tick
                }));
            }
            else if (tick == 1140UL)
            {
                // Restore 60Hz on all throttled regions for final 120 ticks so every accumulator flushes.
                Assert.True(field.SetChunkPriority(1, 0, 0, new AllostaticPriorityState
                {
                    Priority01 = 0.90f,
                    RateDivisor = AllostaticPriority.Divisor60Hz,
                    TicksSinceLastPromotion = 0,
                    LastEvaluatedTick = tick
                }));
                Assert.True(field.TryGetCrustalCell(7, 6, out var cSlow));
                cSlow.Priority.RateDivisor = AllostaticPriority.Divisor60Hz;
                Assert.True(field.SetCrustalCell(7, 6, in cSlow));
                Assert.True(field.TryGetRoomNode(2, out var r2Fast));
                r2Fast.Priority.RateDivisor = AllostaticPriority.Divisor60Hz;
                Assert.True(field.SetRoomNode(2, in r2Fast));
            }

            field.StepTick(tick, fluxBus: bus);

            // Check exact conservation every 60 ticks across all multi-rate accumulator phases (float32 <= 0.01% relative tolerance).
            if (tick % 60UL == 0UL)
            {
                ConservationStocks qNow = CaptureConservationStocks(field);
                Assert.InRange(Math.Abs(qNow.CellThermalEnthalpyJ - qClosedStart.CellThermalEnthalpyJ), 0.0, Math.Max(2.0, Math.Abs(qClosedStart.CellThermalEnthalpyJ) * 1e-4));
                Assert.InRange(Math.Abs(qNow.RoomThermalEnthalpyJ - qClosedStart.RoomThermalEnthalpyJ), 0.0, Math.Max(2.0, Math.Abs(qClosedStart.RoomThermalEnthalpyJ) * 1e-4));
                Assert.InRange(Math.Abs(qNow.TotalFluidAndSiltKg - qClosedStart.TotalFluidAndSiltKg), 0.0, Math.Max(0.2, qClosedStart.TotalFluidAndSiltKg * 1e-4));
                Assert.InRange(Math.Abs(qNow.TotalCellElasticStressPa - qClosedStart.TotalCellElasticStressPa), 0.0, Math.Max(2.0, Math.Abs(qClosedStart.TotalCellElasticStressPa) * 1e-4));
                Assert.InRange(Math.Abs(qNow.TotalCrustalShearStressPa - qClosedStart.TotalCrustalShearStressPa), 0.0, Math.Max(2.0, Math.Abs(qClosedStart.TotalCrustalShearStressPa) * 1e-4));
                Assert.InRange(Math.Abs(qNow.TotalTrophicBiomassKg - qClosedStart.TotalTrophicBiomassKg), 0.0, Math.Max(0.05, qClosedStart.TotalTrophicBiomassKg * 1e-4));
            }
        }

        // Verify non-trivial cross-boundary transport actually occurred and multi-rate accumulators flushed cleanly.
        Assert.True(field.TryGetCell(16, 2, 4, out var neighborCell));
        Assert.True(neighborCell.ThermalEnthalpyJ > 100.0f, "Thermal enthalpy must diffuse across the throttled chunk boundary.");
        Assert.True(neighborCell.WaterMassKg > 120.0f, "Fluid mass must advect across the throttled chunk boundary.");
        Assert.True(neighborCell.ElasticStressPa > 5_000.0f, "Elastic stress must diffuse across the throttled chunk boundary.");
        Assert.Equal(0.0f, neighborCell.AccumulatedThermalFluxJ, 4);
        Assert.Equal(0.0f, neighborCell.AccumulatedFluidFluxKg, 4);
        Assert.Equal(0.0f, neighborCell.AccumulatedStressImpulseNs, 4);
        Assert.Equal(0.0f, neighborCell.AccumulatedTrophicFluxKg, 4);

        Assert.True(field.TryGetCropSlot(15, 2, 4, out var harvestedCrop));
        Assert.True(harvestedCrop.BiomassKg > 2.5f, "Crop biomass must assimilate carbon conservatively from soil.");

        Assert.True(field.TryGetRoomNode(3, out var room3));
        Assert.True(room3.DetritusAndCarbonMassKg > 5.0f, "Inter-room edge flux must transport carbon conservatively into room 3.");
    }

    [Fact]
    public void C2_LyapunovStability_UnforcedRelaxationIsMonotoneAndForcedCflRemainsBounded()
    {
        // Part A: Unforced relaxation (H_RUA = 0) across 1,050 ticks -> monotone Delta V <= 0.
        var field = new UnifiedPotentialField(
            maxChunks: 4,
            crustalWidthX: 12,
            crustalDepthZ: 12,
            maxCrops: 32,
            maxRooms: 8,
            maxRoomEdges: 16);

        Assert.True(field.EnsureChunkSlot(0, 0, 0) >= 0);
        Assert.True(field.EnsureChunkSlot(1, 0, 0) >= 0);

        for (int x = 12; x <= 19; x++)
        {
            var c = UnifiedCellState.CreateDefault();
            c.PermeabilityM2 = 5.0e-5f;
            c.ThermalConductivityWmk = 4.0f;
            c.WaterMassKg = x < 16 ? 800.0f : 100.0f;
            c.HydrostaticHeadMeters = c.WaterMassKg / 1000.0f;
            c.ElasticStressPa = x < 16 ? 60_000.0f : -15_000.0f;
            c.SeismicWaveAmplitude = x == 15 ? 0.85f : (x == 16 ? -0.45f : 0.0f);
            c.SeismicWaveVelocity = x == 15 ? 2.20f : 0.0f;
            c.SubstrateMoisture01 = x < 16 ? 0.90f : 0.15f;
            c.MycelialCharge01 = x < 16 ? 0.95f : 0.05f;
            c.NutrientCarbonMassKg = x < 16 ? 20.0f : 2.0f;
            Assert.True(field.SetCell(x, 3, 3, in c));
        }
        Assert.True(field.AddThermalEnthalpy(14, 3, 3, 180_000.0f));
        Assert.True(field.AddThermalEnthalpy(15, 3, 3, 250_000.0f));
        Assert.True(field.AddThermalEnthalpy(17, 3, 3, -60_000.0f));

        Assert.True(field.AddCrustalImpulse(5, 5, deltaShearStressPa: 40_000.0f, deltaWaveVelocity: 3.0f, deltaRunoffKg: 600.0f, deltaSiltKg: 25.0f));
        Assert.True(field.AddCrustalImpulse(6, 5, deltaShearStressPa: -10_000.0f, deltaWaveVelocity: -1.5f, deltaRunoffKg: 50.0f, deltaSiltKg: 5.0f));

        // Coupled rooms with zero consumers so detritus relaxes monotonically via producer sink + inter-room diffusion.
        Assert.True(field.EnsureRoomNode(1, new Vector3(14f, 3f, 3f), 100.0f) >= 0);
        Assert.True(field.EnsureRoomNode(2, new Vector3(18f, 3f, 3f), 100.0f) >= 0);
        Assert.True(field.TryGetRoomNode(1, out var room1));
        room1.MeanTemperatureKelvin = 330.15f;
        room1.DetritusAndCarbonMassKg = 35.0f;
        room1.MeanMoisture01 = 0.8f;
        Assert.True(field.SetRoomNode(1, in room1));
        Assert.True(field.TryGetRoomNode(2, out var room2));
        room2.MeanTemperatureKelvin = 275.15f;
        room2.DetritusAndCarbonMassKg = 5.0f;
        room2.MeanMoisture01 = 0.5f;
        Assert.True(field.SetRoomNode(2, in room2));
        Assert.True(field.EnsureRoomEdge(1, 2, conductance: 0.30f) >= 0);

        var soma = UnifiedSomaticState.CreateDefault();
        soma.Hunger01 = 0.80f;
        soma.Fatigue01 = 0.75f;
        soma.Fear01 = 0.85f;
        soma.EmpathyDistress01 = 0.60f;
        soma.Pain01 = 0.70f;
        soma.Discomfort01 = 0.85f;
        soma.DopamineLevel01 = 0.90f;
        soma.ChronicTraumaPenalty = 40.0f;
        soma.PharmacokineticLoad = 0.65f;
        soma.PoissonBreakHazardRate = 0.40f;
        soma.Sliders = new BotSomaticSliders { Flow = -0.6f, Safety = -0.8f, Novelty = -0.3f, Energy = -0.7f, Openness = -0.4f };

        float vField0 = field.ComputeLyapunovEnergy();
        float vSoma0 = soma.ComputeLyapunovDiscomfort();
        Assert.True(float.IsFinite(vField0) && vField0 > 1.0f);
        Assert.True(float.IsFinite(vSoma0) && vSoma0 > 1.0f);

        float vFieldPrev = vField0;
        float vSomaPrev = vSoma0;

        for (ulong tick = 1UL; tick <= 1050UL; tick++)
        {
            field.StepTick(tick);
            soma.StepSomaticManifold(Dt60Hz);

            float vFieldCurr = field.ComputeLyapunovEnergy();
            float vSomaCurr = soma.ComputeLyapunovDiscomfort();

            Assert.True(float.IsFinite(vFieldCurr) && vFieldCurr >= 0.0f, $"Non-finite field Lyapunov energy at tick {tick}: {vFieldCurr}");
            Assert.True(float.IsFinite(vSomaCurr) && vSomaCurr >= 0.0f, $"Non-finite somatic Lyapunov discomfort at tick {tick}: {vSomaCurr}");
            Assert.True(vFieldCurr <= vFieldPrev + 1e-4f, $"Unforced field Lyapunov energy increased at tick {tick}: {vFieldPrev} -> {vFieldCurr}");
            Assert.True(vSomaCurr <= vSomaPrev + 1e-6f, $"Unforced somatic Lyapunov discomfort increased at tick {tick}: {vSomaPrev} -> {vSomaCurr}");

            vFieldPrev = vFieldCurr;
            vSomaPrev = vSomaCurr;
        }

        Assert.True(vFieldPrev < vField0 * 0.5f, $"Expected substantial field relaxation, got {vField0} -> {vFieldPrev}");
        Assert.True(vSomaPrev < vSoma0 * 0.05f, $"Expected >95% somatic Lyapunov relaxation, got {vSoma0} -> {vSomaPrev}");

        // Part B: Forced CFL-bounded perturbations across 1,050 ticks with high mobility & dynamic AllostaticPriority switching.
        var forcedField = new UnifiedPotentialField(
            maxChunks: 4,
            crustalWidthX: 12,
            crustalDepthZ: 12,
            maxCrops: 32,
            maxRooms: 8,
            maxRoomEdges: 16);
        var bus = new CausalFluxBus();

        Assert.True(forcedField.EnsureChunkSlot(0, 0, 0) >= 0);
        Assert.True(forcedField.EnsureChunkSlot(1, 0, 0) >= 0);

        // High thermal conductivity & permeability (mFluid = 50 > 10) forces CFL substepping (CflSubstepsThisTick = 5, <= MaxCflSubsteps).
        for (int x = 14; x <= 17; x++)
        {
            var highCflCell = UnifiedCellState.CreateDefault();
            highCflCell.ThermalConductivityWmk = 45.0f;
            highCflCell.PermeabilityM2 = 5.0e-3f;
            highCflCell.WaterMassKg = 500.0f;
            highCflCell.HydrostaticHeadMeters = 0.5f;
            Assert.True(forcedField.SetCell(x, 4, 4, in highCflCell));
        }

        var forcedSoma = UnifiedSomaticState.CreateDefault();
        var priority = AllostaticPriorityState.CreateDefault();
        var queryPos = new Vector3(15.5f, 4.5f, 4.5f);

        bool observedMultiSubstepCfl = false;
        float maxFieldEnergy = 0.0f;
        float maxSomaDiscomfort = 0.0f;

        for (ulong tick = 1UL; tick <= 1050UL; tick++)
        {
            if (tick % 10UL == 0UL)
            {
                bus.Emit(CausalFluxQuantum.Create(new Vector3(15.2f, 4.2f, 4.2f), 5_000.0f, 12.0f, tick, CausalFluxKind.Thermal));
                bus.Emit(CausalFluxQuantum.Create(new Vector3(15.2f, 4.2f, 4.2f), 10.0f, 12.0f, tick, CausalFluxKind.HydrologyPressure));
                bus.Emit(CausalFluxQuantum.Create(new Vector3(5.2f, 4.2f, 5.2f), 250.0f, 12.0f, tick, CausalFluxKind.SeismicStrain));
                bus.Emit(CausalFluxQuantum.Create(new Vector3(15.2f, 4.2f, 4.2f), 15.0f, 12.0f, tick, CausalFluxKind.BioElectricSomatic));

                Assert.True(forcedField.AddCrustalImpulse(5, 5, deltaShearStressPa: 120.0f, deltaWaveVelocity: 0.35f, deltaRunoffKg: 4.0f));
            }

            _ = AllostaticPriority.EvaluateAndStep(
                ref priority,
                bus,
                queryPos,
                tick,
                nearestAgentDistanceMeters: 2.0f + (tick % 40UL),
                predictionError01: 0.25f + 0.50f * MathF.Sin(tick * 0.07f));
            Assert.True(forcedField.SetChunkPriority(1, 0, 0, in priority));

            forcedField.StepTick(tick, fluxBus: bus);
            forcedSoma.StepSomaticManifold(
                Dt60Hz,
                externalMoodPoints: 4.0f * MathF.Sin(tick * 0.05f),
                sensoryThreat01: 0.25f * (0.5f + 0.5f * MathF.Sin(tick * 0.11f)),
                sensoryPain01: 0.15f * (0.5f + 0.5f * MathF.Cos(tick * 0.09f)),
                sensoryDiscomfort01: 0.20f,
                phasicDopamineGain: (tick % 30UL == 0UL) ? 0.05f : 0.0f);

            var telemetry = forcedField.GetTelemetrySnapshot();
            Assert.InRange(telemetry.CflSubstepsThisTick, 1, UnifiedPotentialField.MaxCflSubsteps);
            Assert.InRange(telemetry.AppliedCflSubstepDt, 1e-6f, Dt60Hz);
            if (telemetry.CflSubstepsThisTick > 1)
            {
                observedMultiSubstepCfl = true;
            }

            float vField = telemetry.TotalLyapunovEnergy;
            float vSoma = forcedSoma.ComputeLyapunovDiscomfort();

            Assert.True(float.IsFinite(vField) && vField >= 0.0f && vField < 1.0e8f, $"Forced field energy diverged at tick {tick}: {vField}");
            Assert.True(float.IsFinite(vSoma) && vSoma >= 0.0f && vSoma < 25.0f, $"Forced somatic discomfort diverged at tick {tick}: {vSoma}");
            Assert.True(float.IsFinite(forcedSoma.Mood01));

            if (vField > maxFieldEnergy) maxFieldEnergy = vField;
            if (vSoma > maxSomaDiscomfort) maxSomaDiscomfort = vSoma;
        }

        Assert.True(observedMultiSubstepCfl, "High mobility cells must trigger CFL substepping > 1 within MaxCflSubsteps.");
        Assert.True(maxFieldEnergy > 0.0f && float.IsFinite(maxFieldEnergy));
        Assert.True(maxSomaDiscomfort > 0.0f && float.IsFinite(maxSomaDiscomfort));
    }

    [Fact]
    public void C3_ZeroDriftAdapterEquivalence_AndZeroByteSteadyStateGc()
    {
        // 1. Verify 0.0f mood baseline drift across all Cluster 5 contracts (MoodConstants.BaselineMood == 0.32f).
        Assert.Equal(0.32f, MoodConstants.BaselineMood);

        var genome = DwarfGenome.CreateDefault(0x3249654f4f44954UL);
        var profile = TraitPsychologyProfile.CreateDefault();
        var traits = BrainBubbleGenomeTraits.FromGenomeAndTraits(in genome, in profile);

        var defaultSomatic = UnifiedSomaticState.CreateDefault(in traits);
        var defaultBrain = BrainBubbleState.CreateDefault(in traits);
        var defaultBridge = UnifiedMindBridgeState.CreateDefault();

        Assert.Equal(0.32f, defaultSomatic.Mood01);
        Assert.Equal(0.32f, defaultSomatic.TargetMood01);
        Assert.Equal(0.32f, defaultBrain.Mood01);
        Assert.Equal(0.32f, defaultBridge.LastExternalMood01);
        Assert.Equal(0.32f, defaultBridge.LastSyncedMood01);
        Assert.Equal(0.32f, ContinuousMoodModel.CalculateTargetMood(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f));

        // At neutral physiological setpoint (saturation=0.70 -> Hunger01=0.30, rest=0.60 -> Fatigue01=0.40,
        // comfort=0.20 -> Discomfort01=0.80, Fear=0, Pain=0, Dopamine=0.30), ContinuousMoodModel must return exact 0.32f.
        var neutralSomatic = UnifiedSomaticState.CreateDefault(in traits);
        neutralSomatic.Hunger01 = 0.30f;
        neutralSomatic.Fatigue01 = 0.40f;
        neutralSomatic.Discomfort01 = 0.80f;
        neutralSomatic.Fear01 = 0.0f;
        neutralSomatic.Pain01 = 0.0f;
        neutralSomatic.DopamineLevel01 = UnifiedSomaticState.TonicDopamineSetpoint;
        Assert.Equal(0.32f, ContinuousMoodModel.CalculateTargetMood(in neutralSomatic), 5);

        // Coupled BrainBubbleClosedLoopEngine + UnifiedMindBreakBridge zero-drift convergence check.
        var brain = BrainBubbleState.CreateDefault(in traits);
        brain.Hunger01 = 0.30f;
        brain.Fatigue01 = 0.40f;
        brain.Discomfort01 = 0.80f;
        var somatic = UnifiedSomaticState.CreateDefault(in traits);
        var sensory = new SensoryMembraneInput
        {
            Exertion01 = 0.0f,
            TouchComfort01 = 0.20f / 0.60f, // 0.6*TouchComfort + 0.4*0 = 0.20 -> comfortTarget=0.80
            SightBeauty01 = 0.0f
        };
        var senate = TriadicInnerSenateState.CreateDefault(traits.Curiosity, traits.Neuroticism, traits.ConformityWeight);
        var breakMachine = new MentalBreakStateMachine();
        var strangeMood = default(DfStrangeMoodState);
        var bridgeState = UnifiedMindBridgeState.CreateDefault();
        var memoryPool = new ThoughtMemoryPool();
        float externalMood01 = MoodConstants.BaselineMood;
        var mindConfig = UnifiedMindConfig.CreateDefault();

        BrainBubbleClosedLoopEngine.StepTick(ref somatic, ref brain, in traits, in sensory, Dt60Hz);
        Assert.Equal(brain.Mood01, somatic.Mood01, 5);

        var directive = UnifiedMindBreakBridge.StepUnifiedMind(
            ref somatic,
            ref brain,
            ref senate,
            breakMachine,
            ref strangeMood,
            ref bridgeState,
            in profile,
            memoryPool,
            actorEntityId: 1U,
            microTickIndex: 1UL,
            ref externalMood01,
            in mindConfig,
            dtSeconds: Dt60Hz,
            creativeObsessionSlider01: 0.5f,
            evaluateMentalBreakTick: true);

        Assert.Equal(brain.Mood01, somatic.Mood01, 5);
        Assert.Equal(brain.Mood01, externalMood01, 5);
        Assert.Equal(directive.SyncedMood01, somatic.Mood01, 5);

        // 2. Verify UnifiedCellState Kelvin <-> Urist bijection & DfThermodynamicsEngine adapter parity.
        Assert.Equal(10080.0f, UnifiedCellState.KelvinToUrist(UnifiedCellState.DefaultTemperatureKelvin), 4);
        Assert.Equal(293.15f, UnifiedCellState.UristToKelvin(UnifiedCellState.DefaultUristTemperature), 4);

        float[] sampleKelvins = { 77.15f, 250.0f, 273.15f, 293.15f, 373.15f, 750.0f, 1450.0f, 1800.0f };
        foreach (float k in sampleKelvins)
        {
            float u = UnifiedCellState.KelvinToUrist(k);
            float roundTripK = UnifiedCellState.UristToKelvin(u);
            Assert.Equal(k, roundTripK, 3);
        }
        Assert.Equal(UnifiedCellState.DefaultUristTemperature, UnifiedCellState.KelvinToUrist(float.NaN));
        Assert.Equal(UnifiedCellState.DefaultTemperatureKelvin, UnifiedCellState.UristToKelvin(float.PositiveInfinity));

        var adapterField = new UnifiedPotentialField(maxChunks: 2, crustalWidthX: 8, crustalDepthZ: 8, maxCrops: 16, maxRooms: 4, maxRoomEdges: 8);
        var dfThermal = new DfThermodynamicsEngine(4, 4, 4);
        dfThermal.SetCell(1, 1, 1, materialCode: 1, tempUrist: UnifiedCellState.KelvinToUrist(420.0f));
        dfThermal.AttachUnifiedField(adapterField);

        Assert.True(adapterField.TryGetCell(1, 1, 1, out var syncedCell));
        Assert.Equal(420.0f, syncedCell.TemperatureKelvin, 2);
        Assert.Equal(dfThermal.GetCell(1, 1, 1).TemperatureUrist, UnifiedCellState.KelvinToUrist(syncedCell.TemperatureKelvin), 1);

        // Mutate via UnifiedPotentialField enthalpy -> step DfThermodynamicsEngine -> verify Urist adapter receives delta.
        Assert.True(adapterField.AddThermalEnthalpy(2, 2, 2, 50_000.0f));
        Assert.True(adapterField.TryGetCell(2, 2, 2, out var hotFieldCell));
        dfThermal.Step(1UL);
        float expectedUrist = UnifiedCellState.KelvinToUrist(hotFieldCell.TemperatureKelvin);
        Assert.InRange(MathF.Abs(dfThermal.GetCell(2, 2, 2).TemperatureUrist - expectedUrist), 0.0f, 15.0f);

        // 3. Verify strictly 0-byte steady-state GC across 1,050 ticks of UnifiedPotentialField + UnifiedSomaticState + CausalFluxBus + AllostaticPriority.
        var hotField = new UnifiedPotentialField(
            maxChunks: 4,
            crustalWidthX: 16,
            crustalDepthZ: 16,
            maxCrops: 64,
            maxRooms: 8,
            maxRoomEdges: 16);
        var hotBus = new CausalFluxBus();
        var hotSoma = UnifiedSomaticState.CreateDefault(in traits);
        var hotPriority = AllostaticPriorityState.CreateDefault();
        var agentPos = new Vector3(15.5f, 3.5f, 3.5f);

        Assert.True(hotField.EnsureChunkSlot(0, 0, 0) >= 0);
        Assert.True(hotField.EnsureChunkSlot(1, 0, 0) >= 0);
        Assert.True(hotField.AddThermalEnthalpy(15, 3, 3, 90_000.0f));
        Assert.True(hotField.AddFluidMass(15, 3, 3, 450.0f, 30.0f, 5.0f));
        Assert.True(hotField.AddElasticStress(15, 3, 3, 25_000.0f, 0.1f, 0.4f));
        Assert.True(hotField.AddTrophicBiomass(15, 3, 3, 18.0f, 0.7f, 0.5f));
        Assert.True(hotField.SetCropSlot(15, 3, 3, new SparseCropSlot { BiomassKg = 1.5f, Moisture01 = 0.5f }));
        Assert.True(hotField.EnsureRoomNode(1, agentPos, 100.0f) >= 0);
        Assert.True(hotField.EnsureRoomNode(2, new Vector3(20f, 3f, 3f), 100.0f) >= 0);
        Assert.True(hotField.EnsureRoomEdge(1, 2, 0.15f) >= 0);

        // Warm-up 64 ticks so all JIT paths, buffers, and ring slots are hot before measuring GC.
        for (ulong t = 1UL; t <= 64UL; t++)
        {
            StepUnifiedSteadyStateTick(t, hotField, hotBus, ref hotSoma, ref hotPriority, agentPos);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 65UL; t <= 1114UL; t++)
        {
            StepUnifiedSteadyStateTick(t, hotField, hotBus, ref hotSoma, ref hotPriority, agentPos);
        }
        long gcDelta = GC.GetAllocatedBytesForCurrentThread() - gcBefore;

        Assert.Equal(0L, gcDelta);
        var finalSnap = hotField.GetTelemetrySnapshot();
        Assert.Equal(1114UL, finalSnap.MicroTickIndex);
        Assert.True(float.IsFinite(finalSnap.TotalLyapunovEnergy));
        Assert.True(float.IsFinite(hotSoma.Mood01));
    }

    private static void StepUnifiedSteadyStateTick(
        ulong tick,
        UnifiedPotentialField field,
        CausalFluxBus bus,
        ref UnifiedSomaticState soma,
        ref AllostaticPriorityState priority,
        Vector3 agentPos)
    {
        if ((tick & 7UL) == 0UL)
        {
            bus.Emit(CausalFluxQuantum.Create(agentPos, 250.0f, 10.0f, tick, CausalFluxKind.Thermal, sourcePillarId: 1));
            bus.Emit(CausalFluxQuantum.Create(agentPos, 1.5f, 10.0f, tick, CausalFluxKind.SeismicStrain, sourcePillarId: 2));
            bus.Emit(CausalFluxQuantum.Create(agentPos, 0.5f, 10.0f, tick, CausalFluxKind.BioElectricSomatic, sourcePillarId: 3));
        }

        _ = AllostaticPriority.EvaluateAndStep(
            ref priority,
            bus,
            agentPos,
            tick,
            nearestAgentDistanceMeters: 2.0f,
            predictionError01: 0.30f);

        _ = field.SetChunkPriority(1, 0, 0, in priority);
        field.StepTick(tick, fluxBus: bus);

        float localFlux = bus.SampleAny(agentPos, tick);
        soma.StepSomaticManifold(
            Dt60Hz,
            externalMoodPoints: 0.0f,
            sensoryThreat01: Math.Clamp(localFlux * 0.001f, 0.0f, 0.5f));

        _ = field.GetTelemetrySnapshot();
    }

    private static ConservationStocks CaptureConservationStocks(UnifiedPotentialField field)
    {
        double cellThermalJ = 0.0;
        double cellFluidSiltKg = 0.0;
        double cellStressPa = 0.0;
        double cellCarbonKg = 0.0;

        for (int y = 0; y < UnifiedPotentialField.ChunkSize; y++)
        {
            for (int z = 0; z < UnifiedPotentialField.ChunkSize; z++)
            {
                for (int x = 0; x < UnifiedPotentialField.ChunkSize * 2; x++)
                {
                    if (field.TryGetCell(x, y, z, out var c))
                    {
                        cellThermalJ += c.ThermalEnthalpyJ + c.AccumulatedThermalFluxJ;
                        cellFluidSiltKg += c.WaterMassKg + c.SiltMassKg + c.SteamMassKg + c.AccumulatedFluidFluxKg;
                        cellStressPa += c.ElasticStressPa + c.AccumulatedStressImpulseNs;
                        cellCarbonKg += c.NutrientCarbonMassKg + c.AccumulatedTrophicFluxKg;
                    }
                }
            }
        }

        double crustalFluidSiltKg = 0.0;
        double crustalShearPa = 0.0;
        for (int z = 0; z < field.CrustalDepthZ; z++)
        {
            for (int x = 0; x < field.CrustalWidthX; x++)
            {
                if (field.TryGetCrustalCell(x, z, out var cc))
                {
                    crustalFluidSiltKg += cc.RunoffMassKg + cc.SiltLoadKg + cc.AccumulatedRunoffFluxKg;
                    crustalShearPa += cc.ShearStressPa + cc.AccumulatedStressImpulseNs;
                }
            }
        }

        double cropBiomassKg = 0.0;
        if (field.TryGetCropSlot(15, 2, 4, out var cropA))
        {
            cropBiomassKg += cropA.BiomassKg + cropA.AccumulatedTrophicFluxKg;
        }
        if (field.TryGetCropSlot(16, 2, 4, out var cropB))
        {
            cropBiomassKg += cropB.BiomassKg + cropB.AccumulatedTrophicFluxKg;
        }

        double roomBiomassKg = 0.0;
        double roomThermalJ = 0.0;
        for (int roomId = 1; roomId <= 3; roomId++)
        {
            if (field.TryGetRoomNode(roomId, out var r))
            {
                roomBiomassKg += r.TotalBiomassAndCarbonKg;
                roomThermalJ += (r.MeanTemperatureKelvin - UnifiedCellState.DefaultTemperatureKelvin) * UnifiedCellState.DefaultThermalCapacityJPerK
                    + r.AccumulatedThermalFluxJ;
            }
        }

        return new ConservationStocks(
            CellThermalEnthalpyJ: cellThermalJ,
            RoomThermalEnthalpyJ: roomThermalJ,
            TotalFluidAndSiltKg: cellFluidSiltKg + crustalFluidSiltKg,
            TotalCellElasticStressPa: cellStressPa,
            TotalCrustalShearStressPa: crustalShearPa,
            TotalTrophicBiomassKg: cellCarbonKg + cropBiomassKg + roomBiomassKg);
    }

    private readonly record struct ConservationStocks(
        double CellThermalEnthalpyJ,
        double RoomThermalEnthalpyJ,
        double TotalFluidAndSiltKg,
        double TotalCellElasticStressPa,
        double TotalCrustalShearStressPa,
        double TotalTrophicBiomassKg);
}
