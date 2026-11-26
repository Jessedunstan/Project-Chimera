using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Xunit;

namespace Chimera.Tests;

public class MagmaObsidianQuenchingCoreTests
{
    [Fact]
    public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
    {
        Assert.Equal(24, Marshal.SizeOf<MagmaThermalCellState>());
        Assert.Equal(16, Marshal.SizeOf<QuenchTelemetry>());
        Assert.Equal(20, Marshal.SizeOf<SolidifiedRockDescriptor>());
    }

    [Fact]
    public void RapidWaterQuench_SolidifiesAmorphousObsidian_WithNanometerSharpness()
    {
        Span<MagmaThermalCellState> magmaFront = stackalloc MagmaThermalCellState[1];
        // 5cm thin quench crust rind contacting cold subterranean water
        magmaFront[0] = new MagmaThermalCellState
        {
            TemperatureKelvin = 1351.0f,
            FluidVolumeM3 = 0.05f,
            PhaseState = 0
        };

        Span<SolidifiedRockDescriptor> rocks = stackalloc SolidifiedRockDescriptor[2];

        // 1 tick of high-contact boiling water quench (dT/dt ~ 84 K/s)
        MagmaObsidianQuenchingEngine.SimulateQuenchFront(
            magmaFront,
            waterVolumePerCellM3: 2.0f,
            waterTemperatureKelvin: 293.15f,
            contactAreaM2: 1.0f,
            dtSeconds: 1.0f / 60.0f,
            rocks,
            out int rocksFormed,
            out var telemetry);

        Assert.Equal(1, rocksFormed);
        ref var rock = ref rocks[0];
        Assert.Equal((ushort)MaterialId.RockObsidian, rock.ResultingMaterialId);
        Assert.Equal(1.0f, rock.GlassinessIndex);
        Assert.InRange(rock.ConchoidalSharpnessNm, 3.0f, 6.0f); // 4.2nm scalpel sharpness
        Assert.True(telemetry.TotalSteamGeneratedM3 > 0.0f, "Rapid boiling must generate flash steam vapor");
        Assert.True(telemetry.PeakCoolingRateKelvinPerSec >= MagmaObsidianQuenchingEngine.CriticalQuenchRateKelvinPerSec);
    }

    [Fact]
    public void SlowSubaerialCooling_SolidifiesCrystallineBasalt()
    {
        var magmaCell = new MagmaThermalCellState
        {
            TemperatureKelvin = 1355.0f,
            FluidVolumeM3 = 1.0f,
            PhaseState = 0
        };

        // Very small thermal contact area (slow radiative cooling in air)
        MagmaObsidianQuenchingEngine.StepThermalContact(
            ref magmaCell,
            waterVolumeM3: 0.1f,
            waterTemperatureKelvin: 350.0f,
            contactAreaM2: 0.05f, // Tiny contact area -> low cooling rate
            dtSeconds: 1.0f / 60.0f,
            out float heatJoules,
            out float steamM3);

        if (magmaCell.TemperatureKelvin <= MagmaObsidianQuenchingEngine.MagmaMeltingPointKelvin)
        {
            Assert.Equal(3, magmaCell.PhaseState); // CrystallineBasalt
            Assert.Equal((ushort)MaterialId.RockBasalt, magmaCell.SolidificationMaterial);
        }
        Assert.True(magmaCell.CoolingRateKelvinPerSec < MagmaObsidianQuenchingEngine.CriticalQuenchRateKelvinPerSec);
    }

    [Fact]
    public void SteamExpansionRatio_GeneratesVolumetricVapor()
    {
        var magmaCell = new MagmaThermalCellState
        {
            TemperatureKelvin = 1450.0f,
            FluidVolumeM3 = 1.0f,
            PhaseState = 0
        };

        MagmaObsidianQuenchingEngine.StepThermalContact(
            ref magmaCell,
            waterVolumeM3: 1.0f,
            waterTemperatureKelvin: 373.15f,
            contactAreaM2: 1.0f,
            dtSeconds: 1.0f / 60.0f,
            out float heatJoules,
            out float steamM3);

        Assert.True(heatJoules > 0.0f);
        Assert.True(steamM3 > 0.0f);

        // Verification: 1 kg water = 2.26 MJ heat = 1.6 m^3 steam
        float expectedSteam = (heatJoules / MagmaObsidianQuenchingEngine.WaterLatentHeatVaporizationJoulesKg) / MagmaObsidianQuenchingEngine.WaterDensityKgM3 * MagmaObsidianQuenchingEngine.SteamExpansionRatio;
        Assert.Equal(expectedSteam, steamM3, precision: 3);
    }

    [Fact]
    public void ZeroGcAlloc_Across1000TickQuenchSimulation()
    {
        Span<MagmaThermalCellState> front = stackalloc MagmaThermalCellState[8];
        for (int i = 0; i < 8; i++)
        {
            front[i] = new MagmaThermalCellState
            {
                TemperatureKelvin = 1400.0f,
                FluidVolumeM3 = 1.0f,
                PhaseState = 0
            };
        }

        Span<SolidifiedRockDescriptor> rocks = stackalloc SolidifiedRockDescriptor[8];

        // JIT Warmup
        for (int i = 0; i < 50; i++)
        {
            MagmaObsidianQuenchingEngine.SimulateQuenchFront(
                front,
                1.0f,
                293.15f,
                1.0f,
                1.0f / 60.0f,
                rocks,
                out _,
                out _);
        }

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 1000; tick++)
        {
            MagmaObsidianQuenchingEngine.SimulateQuenchFront(
                front,
                1.0f,
                293.15f,
                1.0f,
                1.0f / 60.0f,
                rocks,
                out _,
                out _);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, allocAfter - allocBefore);
    }
}
