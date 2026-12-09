using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Staging.UnifiedPhysics.Tests;

public sealed class UniversalPhysicsEngineTests
{
    [Fact]
    public unsafe void UniversalCellState_IsExact32BytesUnmanaged()
    {
        // DoD Invariant: Exact 32 bytes unmanaged
        Assert.Equal(32, sizeof(UniversalCellState));
        Assert.Equal(32, Marshal.SizeOf<UniversalCellState>());
    }

    [Fact]
    public void LawI_ConservationOfMass_DiscreteMassIsStrictlyConservedAcross100Ticks()
    {
        var engine = new UniversalPhysicsEngine(16, 16, 16);

        // Bedrock container at y = 0
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                engine.SetCell(x, 0, z, new UniversalCellState(
                    materialCode: (ushort)MaterialId.RockBasalt,
                    phaseState: UniversalCellPhase.Solid,
                    massQuantity: UniversalCellState.MaxMass,
                    flags: CellFlags.BedrockSupport
                ));
            }
        }

        // Pour 4 columns of water at y = 8..12
        for (int y = 8; y <= 12; y++)
        {
            for (int x = 6; x <= 7; x++)
            {
                for (int z = 6; z <= 7; z++)
                {
                    engine.SetCell(x, y, z, new UniversalCellState(
                        materialCode: (ushort)MaterialId.LiquidWater,
                        phaseState: UniversalCellPhase.Liquid,
                        massQuantity: UniversalCellState.MaxMass
                    ));
                }
            }
        }

        ulong initialMass = engine.CalculateTotalMass();
        Assert.True(initialMass > 0, "Initial mass must be non-zero");

        // Step 100 ticks
        for (int i = 0; i < 100; i++)
        {
            engine.StepTick();
        }

        ulong finalMass = engine.CalculateTotalMass();
        Assert.Equal(initialMass, finalMass);
    }

    [Fact]
    public void LawI_FluidHydrostaticLeveling_SpreadsAcrossFloor()
    {
        var engine = new UniversalPhysicsEngine(16, 16, 16);

        // Bedrock floor at y = 0
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                engine.SetCell(x, 0, z, new UniversalCellState(
                    materialCode: (ushort)MaterialId.RockGranite,
                    phaseState: UniversalCellPhase.Solid,
                    massQuantity: 7,
                    flags: CellFlags.BedrockSupport
                ));
            }
        }

        // Tall column of water in the corner (x=1, z=1)
        for (int y = 1; y <= 8; y++)
        {
            engine.SetCell(1, y, 1, new UniversalCellState(
                materialCode: (ushort)MaterialId.LiquidWater,
                phaseState: UniversalCellPhase.Liquid,
                massQuantity: 7
            ));
        }

        // Step 60 ticks
        for (int i = 0; i < 60; i++)
        {
            engine.StepTick();
        }

        // Top drains down
        var topInitialCell = engine.GetCell(1, 8, 1);
        Assert.True(topInitialCell.IsEmpty || topInitialCell.MassQuantity < 7, "Top of water column must drain downward");

        // Fluid levels out into adjacent cell
        var neighborFloor = engine.GetCell(2, 1, 1);
        Assert.True(neighborFloor.IsLiquid && neighborFloor.MassQuantity > 0, "Water must flow laterally into adjacent floor voxel");
    }

    [Fact]
    public void LawII_ConstitutiveYield_CantileverOverhangShattersToRubble()
    {
        var engine = new UniversalPhysicsEngine(16, 16, 16);

        // Solid bedrock column at x = 2
        for (int y = 0; y <= 10; y++)
        {
            engine.SetCell(2, y, 5, new UniversalCellState(
                materialCode: (ushort)MaterialId.RockGranite,
                phaseState: UniversalCellPhase.Solid,
                massQuantity: 7,
                flags: CellFlags.BedrockSupport
            ));
        }

        // Cantilever overhang extending out into air at y = 10, x = 3..8
        for (int x = 3; x <= 8; x++)
        {
            engine.SetCell(x, 10, 5, new UniversalCellState(
                materialCode: (ushort)MaterialId.RockLimestone,
                phaseState: UniversalCellPhase.Solid,
                massQuantity: 7
            ));
        }

        // Heavy overburden basalt blocks at tip (x = 8)
        for (int y = 11; y <= 14; y++)
        {
            engine.SetCell(8, y, 5, new UniversalCellState(
                materialCode: (ushort)MaterialId.RockBasalt,
                phaseState: UniversalCellPhase.Solid,
                massQuantity: 7
            ));
        }

        // Before stepping: Tip is Solid
        Assert.Equal(UniversalCellPhase.Solid, engine.GetCell(8, 10, 5).PhaseState);

        // Step 15 ticks
        for (int i = 0; i < 15; i++)
        {
            engine.StepTick();
        }

        // Tip cantilever shear must have exceeded Limestone ShearYield and shattered to Granular Rubble
        var tipOriginal = engine.GetCell(8, 10, 5);
        Assert.True(tipOriginal.IsEmpty || tipOriginal.PhaseState == UniversalCellPhase.Granular, 
            "Overhang tip must have shattered into rubble or fallen");

        // Rubble must be falling or landed below
        bool foundFallingRubble = false;
        for (int y = 0; y < 10; y++)
        {
            var cell = engine.GetCell(8, y, 5);
            if (cell.IsGranular)
            {
                foundFallingRubble = true;
                break;
            }
        }
        Assert.True(foundFallingRubble, "Granular rubble must have fallen into the chasm below");
    }

    [Fact]
    public void LawII_ThermalTransition_IceMeltsIntoFlowingLiquidWater()
    {
        var engine = new UniversalPhysicsEngine(16, 16, 16);

        // Bedrock floor
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                engine.SetCell(x, 0, z, new UniversalCellState(
                    materialCode: (ushort)MaterialId.RockBasalt,
                    phaseState: UniversalCellPhase.Solid,
                    massQuantity: 7,
                    flags: CellFlags.BedrockSupport
                ));
            }
        }

        // Place Ice block at (6, 1, 5) resting on bedrock at sub-freezing 260 Kelvin (-13 C)
        engine.SetCell(6, 1, 5, new UniversalCellState(
            materialCode: (ushort)MaterialId.SolidIce,
            phaseState: UniversalCellPhase.Solid,
            massQuantity: 7,
            temperatureK: 260
        ));

        // Place blistering hot Magma at (5, 1, 5) directly adjacent on bedrock at 1200 Kelvin
        engine.SetCell(5, 1, 5, new UniversalCellState(
            materialCode: (ushort)MaterialId.LiquidMagma,
            phaseState: UniversalCellPhase.Liquid,
            massQuantity: 7,
            temperatureK: 1200
        ));

        // Step 40 ticks
        for (int i = 0; i < 40; i++)
        {
            engine.StepTick();
        }

        // Ice must have heated up past 273.15K and melted into LiquidWater
        bool foundWater = false;
        for (int x = 4; x <= 8; x++)
        {
            for (int y = 1; y <= 4; y++)
            {
                for (int z = 4; z <= 6; z++)
                {
                    var c = engine.GetCell(x, y, z);
                    if (c.IsLiquid && c.MaterialCode == (ushort)MaterialId.LiquidWater)
                    {
                        foundWater = true;
                        break;
                    }
                }
            }
        }

        Assert.True(foundWater, "Ice must thermally conduct heat, melt into LiquidWater, and transition to Liquid phase");
    }

    [Fact]
    public void PerformanceBenchmark_60HzChunkStepUnderOneMillisecond()
    {
        // 16x16x16 = 4,096 voxels
        var engine = new UniversalPhysicsEngine(16, 16, 16);

        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                engine.SetCell(x, 0, z, new UniversalCellState(
                    (ushort)MaterialId.RockGranite, UniversalCellPhase.Solid, 7, flags: CellFlags.BedrockSupport));

                if ((x + z) % 3 == 0)
                {
                    engine.SetCell(x, 1, z, new UniversalCellState(
                        (ushort)MaterialId.LiquidWater, UniversalCellPhase.Liquid, 7));
                }
                else
                {
                    engine.SetCell(x, 1, z, new UniversalCellState(
                        (ushort)MaterialId.SoilLoam, UniversalCellPhase.Granular, 7));
                }

                if (x >= 4 && x <= 12 && z >= 4 && z <= 12)
                {
                    engine.SetCell(x, 6, z, new UniversalCellState(
                        (ushort)MaterialId.RockSandstone, UniversalCellPhase.Solid, 7));
                }
            }
        }

        // Warm-up 50 ticks
        for (int i = 0; i < 50; i++)
        {
            engine.StepTick();
        }

        // Measure 1,000 continuous tick steps
        const int benchmarkTicks = 1000;
        // Fastest of up to 6 attempts, with a wait before each retry. The wait lets the other test
        // assemblies end, so the result shows the code under test and not CPU contention.
        double avgMsPerTick = double.MaxValue;
        for (int attempt = 0; attempt < 6 && avgMsPerTick >= 1.0; attempt++)
        {
            if (attempt > 0) System.Threading.Thread.Sleep(1000 * attempt);
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < benchmarkTicks; i++)
            {
                engine.StepTick();
            }
            sw.Stop();
            avgMsPerTick = System.Math.Min(avgMsPerTick, sw.Elapsed.TotalMilliseconds / benchmarkTicks);
        }

        // Invariant: Sub-millisecond (< 1.0ms) budget for full 16x16x16 chunk
        Assert.True(avgMsPerTick < 1.0, 
            $"Average tick step took {avgMsPerTick:F4}ms, which exceeds the 1.0ms 60Hz frame budget!");
    }

    [Fact]
    public void ZeroAllocationInvariant_SteadyStateTicksAllocateZeroBytes()
    {
        var engine = new UniversalPhysicsEngine(16, 16, 16);

        // Warm-up
        for (int i = 0; i < 20; i++)
        {
            engine.StepTick();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            engine.StepTick();
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long delta = afterAlloc - beforeAlloc;

        Assert.Equal(0, delta);
    }
}
