using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class MagnetocaloricCryoRegeneratorEngineTests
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
    public void WeissCurieEntropyAndCascadeAdiabaticDelta_PeakNearCurieTemp_AndGuardInvalidInputs()
    {
        const float curieK = 293.5f;
        const float field5T = 5.0f;
        const float field10T = 10.0f;

        float dsBelow = MagnetocaloricCryoRegeneratorEngine.ComputeWeissCurieEntropyDeltaJPerKgK(180.0f, field5T, curieK);
        float dsNearBelow = MagnetocaloricCryoRegeneratorEngine.ComputeWeissCurieEntropyDeltaJPerKgK(curieK - 10.0f, field5T, curieK);
        float dsAtTc = MagnetocaloricCryoRegeneratorEngine.ComputeWeissCurieEntropyDeltaJPerKgK(curieK, field5T, curieK);
        float dsFarAbove = MagnetocaloricCryoRegeneratorEngine.ComputeWeissCurieEntropyDeltaJPerKgK(420.0f, field5T, curieK);

        // Peak entropy delta occurs near Curie temperature T_C and decays in ferromagnetic & paramagnetic wings
        Assert.InRange(dsAtTc, 9.5f, 11.5f);
        Assert.True(dsAtTc > dsBelow && dsNearBelow > dsBelow);
        Assert.True(dsAtTc > dsFarAbove);

        // Oesterreicher-Parker H^(2/3) scaling: doubling H from 5 T to 10 T boosts peak delta S by ~2^(2/3) (~1.587x)
        float dsAt10T = MagnetocaloricCryoRegeneratorEngine.ComputeWeissCurieEntropyDeltaJPerKgK(curieK, field10T, curieK);
        Assert.True(dsAt10T > dsAtTc * 1.45f);

        // Zero field and invalid/non-finite inputs return safe finite values
        Assert.Equal(0.0f, MagnetocaloricCryoRegeneratorEngine.ComputeWeissCurieEntropyDeltaJPerKgK(curieK, 0.0f, curieK));
        Assert.Equal(0.0f, MagnetocaloricCryoRegeneratorEngine.ComputeWeissCurieEntropyDeltaJPerKgK(curieK, float.NaN, curieK));
        Assert.True(float.IsFinite(MagnetocaloricCryoRegeneratorEngine.ComputeWeissCurieEntropyDeltaJPerKgK(float.PositiveInfinity, field5T, float.NaN)));

        // 4-stage cascade sustains broad cryogenic entropy delta across 290 K -> 38 K where single-stage Gd drops off
        float singleGdAt40K = MagnetocaloricCryoRegeneratorEngine.ComputeWeissCurieEntropyDeltaJPerKgK(40.0f, 9.0f, curieK);
        float cascadeAt40K = MagnetocaloricCryoRegeneratorEngine.ComputeCascadeEntropyDeltaJPerKgK(
            hotTempK: 290.0f,
            midTempK: 145.0f,
            coldTempK: 40.0f,
            magneticFieldT: 9.0f,
            baseCurieTempK: curieK);
        Assert.True(cascadeAt40K > singleGdAt40K * 2.0f,
            $"Expected 4-stage cascade deltaS ({cascadeAt40K}) to greatly exceed single-stage Gd at 40 K ({singleGdAt40K}).");

        // Debye-modulated adiabatic temperature change Delta T_ad scales monotonically with |Delta S_M|
        float dtSmall = MagnetocaloricCryoRegeneratorEngine.ComputeAdiabaticTempDeltaK(293.0f, 4.0f);
        float dtLarge = MagnetocaloricCryoRegeneratorEngine.ComputeAdiabaticTempDeltaK(293.0f, 12.0f);
        Assert.True(dtSmall > 0.0f && dtLarge > dtSmall);
        Assert.Equal(0.0f, MagnetocaloricCryoRegeneratorEngine.ComputeAdiabaticTempDeltaK(293.0f, float.NaN));
    }

    [Fact]
    public void BraytonAndEricssonAmrCycles_CoolTowardSub40K_AndTraverseAllFourPhases()
    {
        var engine = new MagnetocaloricCryoRegeneratorEngine();

        uint braytonId = engine.RegisterRegenerator(
            new Vector3(12.5f, 32.5f, 12.5f),
            axisDirection: Vector3.UnitX,
            targetMagneticFieldT: 11.0f,
            curieTempK: MagnetocaloricCryoRegeneratorEngine.DefaultCurieTempK,
            cycleFrequencyHz: 2.2f,
            cycleMode: MagnetocaloricCycleMode.Brayton,
            initialTempK: 293.15f,
            alloyMassKg: 16.0f);

        uint ericssonId = engine.RegisterRegenerator(
            new Vector3(24.5f, 32.5f, 12.5f),
            axisDirection: Vector3.UnitZ,
            targetMagneticFieldT: 11.0f,
            curieTempK: MagnetocaloricCryoRegeneratorEngine.DefaultCurieTempK,
            cycleFrequencyHz: 2.2f,
            cycleMode: MagnetocaloricCycleMode.Ericsson,
            initialTempK: 293.15f,
            alloyMassKg: 16.0f);

        Assert.NotEqual(0u, braytonId);
        Assert.NotEqual(0u, ericssonId);

        // NaN / invalid setter guards
        Assert.False(engine.SetNodeMagneticFieldT(braytonId, float.NaN));
        Assert.False(engine.SetCycleFrequencyHz(braytonId, float.PositiveInfinity));
        Assert.False(engine.SetNodeMagneticFieldT(99999u, 8.0f));
        engine.SetGlobalFieldScale(float.NaN);
        Assert.Equal(1.0f, engine.GlobalFieldScale);

        bool sawMag = false;
        bool sawHotBlow = false;
        bool sawDemag = false;
        bool sawColdBlow = false;

        for (ulong t = 1; t <= 1200; t++)
        {
            engine.Step(t);
            if (engine.TryGetNode(braytonId, out MagnetocaloricRegeneratorNode bn))
            {
                switch (bn.CyclePhase)
                {
                    case MagnetocaloricCyclePhase.Magnetization: sawMag = true; break;
                    case MagnetocaloricCyclePhase.HotBlow: sawHotBlow = true; break;
                    case MagnetocaloricCyclePhase.Demagnetization: sawDemag = true; break;
                    case MagnetocaloricCyclePhase.ColdBlow: sawColdBlow = true; break;
                }
            }
        }

        Assert.True(sawMag && sawHotBlow && sawDemag && sawColdBlow,
            "Expected Brayton AMR cycle to traverse all 4 phases (Magnetization, HotBlow, Demagnetization, ColdBlow).");

        Assert.True(engine.TryGetNode(braytonId, out MagnetocaloricRegeneratorNode braytonFinal));
        Assert.True(engine.TryGetNode(ericssonId, out MagnetocaloricRegeneratorNode ericssonFinal));

        Assert.True(braytonFinal.IsSub40K, $"Expected Brayton cold end < 40 K, got {braytonFinal.ColdEndTempK} K.");
        Assert.True(ericssonFinal.IsSub40K, $"Expected Ericsson cold end < 40 K, got {ericssonFinal.ColdEndTempK} K.");
        Assert.True(braytonFinal.ColdEndTempK >= MagnetocaloricCryoRegeneratorEngine.MinCryoTempK);
        Assert.True(ericssonFinal.ColdEndTempK >= MagnetocaloricCryoRegeneratorEngine.MinCryoTempK);
        Assert.True(braytonFinal.CoolingPowerKw > 0.5f && ericssonFinal.CoolingPowerKw > 0.5f);
        Assert.True(ericssonFinal.CoolingPowerKw >= braytonFinal.CoolingPowerKw,
            $"Expected Ericsson regeneration ({ericssonFinal.CoolingPowerKw} kW) >= Brayton ({braytonFinal.CoolingPowerKw} kW).");
        Assert.True(braytonFinal.CascadeCarnotCop > 0.0f);
        Assert.Equal(2, engine.LatestSnapshot.Sub40KNodeCount);

        // Offline toggle shuts down wheel velocity and cooling power cleanly
        Assert.True(engine.SetNodeOnline(braytonId, false));
        engine.Step(1201);
        Assert.True(engine.TryGetNode(braytonId, out MagnetocaloricRegeneratorNode braytonOffline));
        Assert.Equal(MagnetocaloricRegeneratorStatus.Offline, braytonOffline.Status);
        Assert.Equal(0.0f, braytonOffline.CoolingPowerKw);
    }

    [Fact]
    public void QuenchProtection_TriggersAboveCoilQuenchTemp_AndRecoverQuenchedNodeRestoresCooling()
    {
        var engine = new MagnetocaloricCryoRegeneratorEngine();
        var fluxBus = new CausalFluxBus();
        var unifiedField = new UnifiedPotentialField();
        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        Vector3 pos = new(16.5f, 32.5f, 16.5f);
        uint id = engine.RegisterRegenerator(
            pos,
            targetMagneticFieldT: 16.0f,
            cycleFrequencyHz: 6.0f,
            cycleMode: MagnetocaloricCycleMode.Brayton,
            initialTempK: 293.15f,
            alloyMassKg: 40.0f);

        bool quenchedObserved = false;
        ulong quenchTick = 0;

        for (ulong t = 1; t <= 1200; t++)
        {
            // Induce severe superconducting coil heat load via SeismicStrain + Thermal flux on CausalFluxBus
            fluxBus.Emit(CausalFluxQuantum.Create(pos, 25.0f, 8.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 91));
            fluxBus.Emit(CausalFluxQuantum.Create(pos, 35.0f, 8.0f, t, CausalFluxKind.Thermal, sourcePillarId: 92));

            engine.Step(t, null, fluxBus, unifiedField);
            if (engine.TryGetNode(id, out MagnetocaloricRegeneratorNode n) && n.IsQuenched)
            {
                quenchedObserved = true;
                quenchTick = t;
                break;
            }
        }

        Assert.True(quenchedObserved, "Expected coil temperature to reach CoilQuenchTempK and trip quench protection.");
        Assert.True(engine.TryGetNode(id, out MagnetocaloricRegeneratorNode quenchedNode));
        Assert.Equal(MagnetocaloricRegeneratorStatus.Quenched, quenchedNode.Status);
        Assert.True(quenchedNode.CoilTempK >= MagnetocaloricCryoRegeneratorEngine.CoilQuenchTempK);
        Assert.Equal(1, engine.LatestSnapshot.QuenchedCount);

        // Step a few ticks in quenched state: field collapses, cooling power drops to 0, thermal enthalpy dumps into field
        float preCollapseField = quenchedNode.AppliedMagneticFieldT;
        for (ulong t = quenchTick + 1; t <= quenchTick + 20; t++)
        {
            engine.Step(t, null, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetNode(id, out MagnetocaloricRegeneratorNode collapsedNode));
        Assert.True(collapsedNode.AppliedMagneticFieldT < preCollapseField);
        Assert.Equal(0.0f, collapsedNode.CoolingPowerKw);
        Assert.True(fluxBus.Sample(pos, CausalFluxKind.Thermal, quenchTick + 20) > 0.0f);

        // RecoverQuenchedNode restores nominal superconducting coil state and resumes cooling
        fluxBus.Clear();
        Assert.True(engine.SetNodeMagneticFieldT(id, 10.0f));
        Assert.True(engine.SetCycleFrequencyHz(id, 2.0f));
        Assert.True(engine.RecoverQuenchedNode(id));

        Assert.True(engine.TryGetNode(id, out MagnetocaloricRegeneratorNode recovered));
        Assert.False(recovered.IsQuenched);
        Assert.Equal(MagnetocaloricCryoRegeneratorEngine.NominalCoilTempK, recovered.CoilTempK);
        Assert.Equal(MagnetocaloricRegeneratorStatus.Magnetizing, recovered.Status);

        for (ulong t = quenchTick + 21; t <= quenchTick + 320; t++)
        {
            engine.Step(t, null, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetNode(id, out MagnetocaloricRegeneratorNode postRecovery));
        Assert.False(postRecovery.IsQuenched);
        Assert.True(postRecovery.CoolingPowerKw > 0.2f);
        Assert.True(postRecovery.ColdEndTempK < collapsedNode.ColdEndTempK);
    }

    [Fact]
    public void MultiPillarCoupling_VoxelWorldBrinePipeUnifiedFieldAndCausalFluxBus_EmitAndSample()
    {
        var cryoEngine = new MagnetocaloricCryoRegeneratorEngine();
        var brineEngine = new CryogenicBrinePipeEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        cryoEngine.AttachUnifiedField(unifiedField);
        cryoEngine.AttachFluxBus(fluxBus);
        cryoEngine.AttachBrinePipeEngine(brineEngine);

        Vector3 posA = new(16.5f, 40.5f, 16.5f);
        Vector3 posB = new(40.5f, 40.5f, 16.5f);
        Vector3 posC = new(64.5f, 40.5f, 16.5f);

        // Surround regenerator A with warm LiquidWater; surround B (fluxed) and C (unfluxed control) with identical RockGranite
        PopulateNeighborhood(world, posA, MaterialId.LiquidWater, fillTempK: 286, moisture01: 1.0f);
        PopulateNeighborhood(world, posB, MaterialId.RockGranite, fillTempK: 295, moisture01: 0.2f);
        PopulateNeighborhood(world, posC, MaterialId.RockGranite, fillTempK: 295, moisture01: 0.2f);

        // Coupled cryogenic brine chiller loop within 12 m of regenerator A (none near B or C)
        uint brineChillerId = brineEngine.RegisterPipeNode(
            new Vector3(18.5f, 40.5f, 16.5f),
            isChillerNode: true,
            initialTempK: 260.0f);
        uint brineLoopId = brineEngine.RegisterPipeNode(
            new Vector3(20.5f, 40.5f, 16.5f),
            nextNodeId: brineChillerId,
            isChillerNode: false,
            initialTempK: 262.0f);
        Assert.NotEqual(0u, brineChillerId);
        Assert.NotEqual(0u, brineLoopId);

        uint cryoA = cryoEngine.RegisterRegenerator(
            posA,
            targetMagneticFieldT: 11.0f,
            cycleFrequencyHz: 2.5f,
            cycleMode: MagnetocaloricCycleMode.Ericsson,
            initialTempK: 285.0f);

        uint cryoB = cryoEngine.RegisterRegenerator(
            posB,
            targetMagneticFieldT: 11.0f,
            cycleFrequencyHz: 2.5f,
            cycleMode: MagnetocaloricCycleMode.Brayton,
            initialTempK: 295.0f);

        uint cryoC = cryoEngine.RegisterRegenerator(
            posC,
            targetMagneticFieldT: 11.0f,
            cycleFrequencyHz: 2.5f,
            cycleMode: MagnetocaloricCycleMode.Brayton,
            initialTempK: 295.0f);

        int totalFrozen = 0;

        for (ulong t = 1; t <= 480; t++)
        {
            // Inject external SeismicStrain + Thermal flux near regenerator B to verify CausalFluxBus.Sample
            if (t % 4 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(posB, 9.5f, 7.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 88));
                fluxBus.Emit(CausalFluxQuantum.Create(posB, 7.5f, 7.0f, t, CausalFluxKind.Thermal, sourcePillarId: 88));
            }

            brineEngine.Step(t, world, fluxBus, unifiedField);
            MagnetocaloricRegeneratorSnapshotFrame snap = cryoEngine.Step(t, world, fluxBus, unifiedField, brineEngine);
            unifiedField.StepTick(t, null, fluxBus);
            totalFrozen += snap.VoxelsFrozenCount;
        }

        Assert.True(cryoEngine.TryGetNode(cryoA, out MagnetocaloricRegeneratorNode nodeA));
        Assert.True(cryoEngine.TryGetNode(cryoB, out MagnetocaloricRegeneratorNode nodeB));
        Assert.True(cryoEngine.TryGetNode(cryoC, out MagnetocaloricRegeneratorNode nodeC));

        // CryogenicBrinePipeEngine coupling verified on A (and uncoupled on B/C)
        Assert.True(nodeA.CoupledBrineNodeId == brineChillerId || nodeA.CoupledBrineNodeId == brineLoopId);
        Assert.Equal(0u, nodeB.CoupledBrineNodeId);
        Assert.Equal(0u, nodeC.CoupledBrineNodeId);
        Assert.Equal(1, cryoEngine.LatestSnapshot.BrineCoupledCount);

        // UnifiedPotentialField + VoxelWorld coupling froze water cells around A into SolidIce
        Assert.True(totalFrozen > 0, "Expected cryogenic extraction through UnifiedPotentialField to freeze LiquidWater into SolidIce.");
        int frozenUnifiedCells = 0;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (unifiedField.TryGetCell(16 + dx, 40 + dy, 16 + dz, out UnifiedCellState uCell) &&
                        (MaterialId)uCell.MaterialIdRaw == MaterialId.SolidIce)
                    {
                        frozenUnifiedCells++;
                    }
                }
            }
        }
        Assert.True(frozenUnifiedCells > 0, "Expected UnifiedPotentialField cells around node A to transition to MaterialId.SolidIce.");

        // CausalFluxBus Emit from cryo regenerator verified at posA
        float emittedAtA = fluxBus.Sample(posA, CausalFluxKind.Thermal, 480UL);
        Assert.True(emittedAtA > 0.0f, "Expected magnetocaloric regenerator to emit CausalFluxKind.Thermal onto CausalFluxBus.");

        // CausalFluxBus Sample into node B heated its coil and cold end relative to identical unfluxed control node C
        Assert.True(nodeB.CoilTempK > nodeC.CoilTempK,
            $"Expected SeismicStrain + Thermal flux at B to warm coil ({nodeB.CoilTempK} K) above control C ({nodeC.CoilTempK} K).");
        Assert.True(nodeB.ColdEndTempK > nodeC.ColdEndTempK,
            $"Expected Thermal flux at B to raise cold end ({nodeB.ColdEndTempK} K) above control C ({nodeC.ColdEndTempK} K).");
        Assert.True(cryoEngine.LatestSnapshot.CoupledVoxelsStepped >= 81);
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldBrineUnifiedFieldFluxBusAndDoubleBufferedSnapshot_ZeroHeapAllocation()
    {
        var cryoEngine = new MagnetocaloricCryoRegeneratorEngine();
        var brineEngine = new CryogenicBrinePipeEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        cryoEngine.AttachUnifiedField(unifiedField);
        cryoEngine.AttachFluxBus(fluxBus);
        cryoEngine.AttachBrinePipeEngine(brineEngine);

        Vector3 p1 = new(8.5f, 24.5f, 8.5f);
        Vector3 p2 = new(24.5f, 24.5f, 8.5f);
        Vector3 p3 = new(40.5f, 24.5f, 24.5f);

        PopulateNeighborhood(world, p1, MaterialId.LiquidWater, fillTempK: 288, moisture01: 1.0f);
        PopulateNeighborhood(world, p2, MaterialId.RockGranite, fillTempK: 292, moisture01: 0.25f);
        PopulateNeighborhood(world, p3, MaterialId.None, fillTempK: 290, moisture01: 0.40f);

        uint b1 = brineEngine.RegisterPipeNode(new Vector3(10.5f, 24.5f, 8.5f), isChillerNode: true, initialTempK: 248.0f);
        _ = brineEngine.RegisterPipeNode(new Vector3(12.5f, 24.5f, 8.5f), nextNodeId: b1, isChillerNode: false, initialTempK: 252.0f);

        uint c1 = cryoEngine.RegisterRegenerator(p1, targetMagneticFieldT: 10.0f, cycleFrequencyHz: 2.0f, cycleMode: MagnetocaloricCycleMode.Ericsson);
        uint c2 = cryoEngine.RegisterRegenerator(p2, targetMagneticFieldT: 9.0f, cycleFrequencyHz: 1.8f, cycleMode: MagnetocaloricCycleMode.Brayton);
        uint c3 = cryoEngine.RegisterRegenerator(p3, targetMagneticFieldT: 8.5f, cycleFrequencyHz: 1.5f, cycleMode: MagnetocaloricCycleMode.Brayton);

        Span<MagnetocaloricRegeneratorNode> nodeScratch = stackalloc MagnetocaloricRegeneratorNode[MagnetocaloricCryoRegeneratorEngine.MaxNodes];

        // Warmup ticks to populate VoxelWorld chunks, UnifiedPotentialField chunks, JIT paths, and snapshot buffers
        for (ulong t = 1; t <= 120; t++)
        {
            if (t % 10 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 1.2f, 5.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 14));
            }

            _ = brineEngine.Step(t, world, fluxBus, unifiedField);
            _ = cryoEngine.Step(t, world, fluxBus, unifiedField, brineEngine);
            unifiedField.StepTick(t, world, fluxBus);
            _ = fluxBus.Sample(p1, CausalFluxKind.Thermal, t);
            _ = cryoEngine.ReadSnapshot();
            _ = cryoEngine.TryGetSnapshot(out _);
            _ = cryoEngine.TryGetNode(c1, out _);
            _ = cryoEngine.SnapshotBuffer.Current;
            _ = cryoEngine.CopyNodesTo(nodeScratch);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121; t <= 1120; t++)
        {
            if (t % 10 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 1.2f, 5.0f, t, CausalFluxKind.SeismicStrain, sourcePillarId: 14));
            }

            _ = brineEngine.Step(t, world, fluxBus, unifiedField);
            MagnetocaloricRegeneratorSnapshotFrame snap = cryoEngine.Step(t, world, fluxBus, unifiedField, brineEngine);
            unifiedField.StepTick(t, world, fluxBus);
            float sampledFlux = fluxBus.Sample(p1, CausalFluxKind.Thermal, t);

            MagnetocaloricRegeneratorSnapshotFrame readback = cryoEngine.ReadSnapshot();
            Assert.True(cryoEngine.TryGetSnapshot(out MagnetocaloricRegeneratorSnapshotFrame tryFrame));
            MagnetocaloricRegeneratorSnapshotBuffer doubleBuf = cryoEngine.SnapshotBuffer.Current;

            Assert.True(doubleBuf.Initialized);
            Assert.True(doubleBuf.NodeCount == 3);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(readback.MicroTickIndex == t);
            Assert.True(tryFrame.MicroTickIndex == t);
            Assert.True(snap.ActiveNodeCount == 3);
            Assert.True(float.IsFinite(sampledFlux));
            Assert.True(float.IsFinite(snap.MeanColdEndTempK));
            Assert.True(float.IsFinite(snap.MinColdEndTempK));
            Assert.True(float.IsFinite(snap.MeanHotSinkTempK));
            Assert.True(float.IsFinite(snap.MeanCoilTempK));
            Assert.True(float.IsFinite(snap.PeakEntropyDeltaJPerKgK));
            Assert.True(float.IsFinite(snap.TotalCoolingPowerKw));
            Assert.True(float.IsFinite(snap.TotalLossesKw));

            int copied = cryoEngine.CopyNodesTo(nodeScratch);
            Assert.True(copied == 3);

            for (int i = 0; i < copied; i++)
            {
                ref readonly MagnetocaloricRegeneratorNode n = ref nodeScratch[i];
                Assert.True(float.IsFinite(n.ColdEndTempK));
                Assert.True(float.IsFinite(n.MidCascadeTempK));
                Assert.True(float.IsFinite(n.HotSinkTempK));
                Assert.True(float.IsFinite(n.CoilTempK));
                Assert.True(float.IsFinite(n.CoolingPowerKw));
                Assert.True(float.IsFinite(n.EntropyDeltaJPerKgK));
            }

            Assert.True(cryoEngine.TryGetNode(c2, out MagnetocaloricRegeneratorNode n2));
            Assert.True(cryoEngine.TryGetNode(c3, out MagnetocaloricRegeneratorNode n3));
            Assert.True(float.IsFinite(n2.AdiabaticTempDeltaK));
            Assert.True(float.IsFinite(n3.CascadeCarnotCop));
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
