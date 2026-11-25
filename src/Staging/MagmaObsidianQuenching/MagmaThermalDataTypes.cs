using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.MagmaObsidianQuenching;

/// <summary>
/// Unmanaged thermodynamic cellular state for magma-water phase transition and quenching.
/// Pack = 4, exactly 24 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagmaThermalCellState
{
    public float TemperatureKelvin;      // Current cell temperature (K), Magma: ~1473K, Water: ~293K
    public float FluidVolumeM3;          // Volume of molten liquid (m^3)
    public float SteamVaporVolumeM3;     // Volume of flash-vaporized steam (m^3)
    public float CoolingRateKelvinPerSec;// Instantaneous dT/dt (K/s)
    public float DissipatedEnergyJoules; // Cumulative heat energy transferred (J)
    public ushort SolidificationMaterial;// MaterialId resulting from quench (Obsidian vs Basalt)
    public byte PhaseState;              // 0: Molten, 1: BoilingVapor, 2: GlassyObsidian, 3: CrystallineBasalt
    public byte Reserved;                // Alignment padding
}

/// <summary>
/// Telemetry emitted during 60Hz magma-water quench evaluations.
/// Pack = 4, exactly 16 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct QuenchTelemetry
{
    public float TotalHeatEnergyExchangedJoules; // Total thermodynamic transfer (J)
    public float TotalSteamGeneratedM3;          // Total vapor volume produced
    public float PeakCoolingRateKelvinPerSec;    // Max quench gradient observed
    public ushort ObsidianVoxelsFormed;          // Quenched glassy voxels
    public ushort BasaltVoxelsFormed;            // Slowly crystallized basalt voxels
}

/// <summary>
/// Physical descriptor of freshly solidified volcanic rock.
/// Pack = 4, exactly 20 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SolidifiedRockDescriptor
{
    public float ConchoidalSharpnessNm;  // Tip radius for obsidian (3-10nm for obsidian, 500nm for basalt)
    public float FractureToughnessMpaM;  // Fracture toughness K_IC (MPa*m^0.5)
    public float GlassinessIndex;        // 1.0 (amorphous volcanic glass) -> 0.0 (crystalline basalt)
    public ushort VoxelX;                // Coordinates
    public ushort VoxelY;
    public ushort VoxelZ;
    public ushort ResultingMaterialId;
}
