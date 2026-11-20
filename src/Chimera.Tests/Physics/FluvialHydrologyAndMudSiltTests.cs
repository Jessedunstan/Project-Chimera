using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class FluvialHydrologyAndMudSiltTests
{
    private sealed class MockVoxelVolume : IVoxelVolume
    {
        private readonly Voxel[,,] _voxels;
        private readonly int _dim;

        public MockVoxelVolume(int dim = 16)
        {
            _dim = dim;
            _voxels = new Voxel[dim, dim, dim];
        }

        public void SetVoxel(int x, int y, int z, Voxel v)
        {
            if (x >= 0 && x < _dim && y >= 0 && y < _dim && z >= 0 && z < _dim)
                _voxels[x, y, z] = v;
        }

        public Voxel GetVoxel(int x, int y, int z)
        {
            if (x >= 0 && x < _dim && y >= 0 && y < _dim && z >= 0 && z < _dim)
                return _voxels[x, y, z];
            return Voxel.Air;
        }
    }

    [Fact]
    public void FluvialHydrology_ZeroSteadyStateHeapAllocationsAcross1000Ticks()
    {
        var engine = new FluvialHydrologyEngine(16, 8, 16);

        // Pre-populate riverbed channel and flowing water
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                engine.SetVoxel(x, 0, z, new FluvialVoxelState((ushort)MaterialId.SoilLoam, 0, suspendedSilt: 0, bedGravel: 20, bedSilt: 50, isSolid: true, isRiverbed: true));
                if (x >= 4 && x <= 11)
                {
                    engine.SetVoxel(x, 1, z, new FluvialVoxelState((ushort)MaterialId.LiquidWater, 180, suspendedSilt: 40, bedGravel: 0, bedSilt: 0, isWater: true, vz: 1.5f));
                }
            }
        }

        engine.AddWaterwheel(new MechanicalWaterwheel(new Vector3(7.5f, 1.8f, 8.0f), radius: 1.5f, width: 0.8f));

        // Warm up JIT
        for (int i = 0; i < 64; i++)
        {
            engine.StepSimulationTick((ulong)i);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            engine.StepSimulationTick((ulong)(100 + i));
        }

        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, bytesAfter - bytesBefore);
    }

    [Fact]
    public void FluvialHydrology_ScourAndDeposition_ConservesSedimentMass()
    {
        var engine = new FluvialHydrologyEngine(8, 4, 8);

        // Bed with silt
        engine.SetVoxel(4, 0, 4, new FluvialVoxelState((ushort)MaterialId.SoilLoam, 0, suspendedSilt: 0, bedGravel: 10, bedSilt: 100, isSolid: true, isRiverbed: true));
        // Water above with high velocity (v > 1.0 m/s => scour)
        engine.SetVoxel(4, 1, 4, new FluvialVoxelState((ushort)MaterialId.LiquidWater, 200, suspendedSilt: 10, bedGravel: 0, bedSilt: 0, isWater: true, vz: 1.8f));

        int totalInitialSediment = engine.GetVoxel(4, 0, 4).BedSiltDepositByte + engine.GetVoxel(4, 1, 4).SuspendedSiltByte;

        engine.StepSimulationTick(1);

        int totalFinalSediment = engine.GetVoxel(4, 0, 4).BedSiltDepositByte + engine.GetVoxel(4, 1, 4).SuspendedSiltByte;
        Assert.Equal(totalInitialSediment, totalFinalSediment);
    }

    [Fact]
    public void FluvialHydrology_HighVelocityScoursBedGravel_LowVelocityDepositsSilt()
    {
        var engine = new FluvialHydrologyEngine(8, 4, 8);

        // Scour test: High velocity (vz = 2.0 m/s)
        engine.SetVoxel(2, 0, 2, new FluvialVoxelState((ushort)MaterialId.SoilLoam, 0, suspendedSilt: 0, bedGravel: 10, bedSilt: 80, isSolid: true, isRiverbed: true));
        engine.SetVoxel(2, 1, 2, new FluvialVoxelState((ushort)MaterialId.LiquidWater, 200, suspendedSilt: 0, bedGravel: 0, bedSilt: 0, isWater: true, vz: 2.0f));

        // Deposition test: Low velocity (vz = 0.1 m/s)
        engine.SetVoxel(5, 0, 5, new FluvialVoxelState((ushort)MaterialId.SoilLoam, 0, suspendedSilt: 0, bedGravel: 10, bedSilt: 20, isSolid: true, isRiverbed: true));
        engine.SetVoxel(5, 1, 5, new FluvialVoxelState((ushort)MaterialId.LiquidWater, 200, suspendedSilt: 60, bedGravel: 0, bedSilt: 0, isWater: true, vz: 0.1f));

        engine.StepSimulationTick(1);

        // High velocity cell scoured bed silt
        Assert.True(engine.GetVoxel(2, 0, 2).BedSiltDepositByte < 80);
        Assert.True(engine.GetVoxel(2, 1, 2).SuspendedSiltByte > 0);

        // Low velocity cell deposited silt on bed
        Assert.True(engine.GetVoxel(5, 0, 5).BedSiltDepositByte > 20);
        Assert.True(engine.GetVoxel(5, 1, 5).SuspendedSiltByte < 60);
    }

    [Fact]
    public void FluvialHydrology_MechanicalWaterwheel_GeneratesTorqueAndPower()
    {
        var engine = new FluvialHydrologyEngine(8, 4, 8);
        engine.SetVoxel(4, 0, 4, new FluvialVoxelState((ushort)MaterialId.RockGranite, 0, isSolid: true));
        engine.SetVoxel(4, 1, 4, new FluvialVoxelState((ushort)MaterialId.LiquidWater, 200, 0, 0, 0, isWater: true, vz: 1.8f));

        int wheelId = engine.AddWaterwheel(new MechanicalWaterwheel(new Vector3(4f, 1.8f, 4f), radius: 1.2f, width: 0.6f));

        float maxTorque = 0f;
        float maxPower = 0f;

        for (int i = 0; i < 60; i++)
        {
            engine.StepSimulationTick((ulong)i);
            ref var w = ref engine.GetWaterwheel(wheelId);
            if (w.OutputTorqueNm > maxTorque) maxTorque = w.OutputTorqueNm;
            if (w.MechanicalPowerWatts > maxPower) maxPower = w.MechanicalPowerWatts;
        }

        ref var wheel = ref engine.GetWaterwheel(wheelId);
        Assert.True(wheel.SubmergedDepth > 0.1f, "Waterwheel blades must be submerged in stream.");
        Assert.True(wheel.AngularVelocity > 0f, "Waterwheel must accelerate in current.");
        Assert.True(maxTorque > 0f, "Waterwheel must generate shaft torque during flow.");
        Assert.True(maxPower > 0f, "Waterwheel must produce mechanical power during flow.");
    }

    [Fact]
    public void ContinuousKinematicsModifier_MudSiltDragAndSinkage_ScalesMonotonically()
    {
        Vector3 baseVel = new Vector3(5.0f, 0f, 0f);

        // Clean dry stone
        Voxel dryStone = Voxel.CreateSolid(MaterialId.RockGranite);
        Vector3 velDry = ContinuousKinematicsModifier.ApplyMudMovementDrag(baseVel, in dryStone);
        Assert.Equal(baseVel.X, velDry.X);
        Assert.Equal(0f, ContinuousKinematicsModifier.EvaluateFootstepSinkageMeters(in dryStone));

        // Moist soil without silt
        Voxel moistSoil = Voxel.CreateSolid(MaterialId.SoilLoam).WithMoisture(0.5f);
        Vector3 velMoist = ContinuousKinematicsModifier.ApplyMudMovementDrag(baseVel, in moistSoil);
        Assert.True(velMoist.X < baseVel.X, "Moisture must introduce drag.");

        // Deep saturated mud with high MudSiltLevel (MudSiltDepth.ArableSporeSoil = 3)
        Voxel deepMud = Voxel.CreateSolid(MaterialId.SoilSilt)
            .WithMoisture(1.0f)
            .WithMudSilt(MudSiltDepth.ArableSporeSoil);
        Vector3 velMud = ContinuousKinematicsModifier.ApplyMudMovementDrag(baseVel, in deepMud);
        Assert.True(velMud.X < velMoist.X, "Deep saturated silt must introduce heavier drag than plain moisture.");

        // Footstep sinkage in deep saturated mud
        float sinkage = ContinuousKinematicsModifier.EvaluateFootstepSinkageMeters(in deepMud);
        Assert.True(sinkage > 0.02f, "Saturated mud must produce measurable footstep sinkage.");
        Assert.True(sinkage <= ContinuousKinematicsModifier.MaxFootstepSinkageMeters);
    }
}
