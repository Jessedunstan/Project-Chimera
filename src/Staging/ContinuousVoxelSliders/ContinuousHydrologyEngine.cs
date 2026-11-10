using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.ContinuousVoxelSliders;

/// <summary>
/// Unmanaged 32-byte fluid cell for continuous 0..255 hydrology.
/// Blittable, 0 GC allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ContinuousFluidCell : IEquatable<ContinuousFluidCell>
{
    public byte FluidVolume;          // 0..255 (0 = empty, 255 = full 1m³ voxel)
    public byte SuspendedSilt;        // Silt carried in suspension by turbulent flow
    public byte Flags;                // Bit 0 = IsSolid, Bit 1 = IsBreached
    public byte Reserved;             // Alignment padding
    public ushort MaterialId;         // If solid, material code
    public ushort Padding;

    public float PressureHeadKPa;     // Hydrostatic pressure head in kPa (P = rho * g * deltaH)
    public float FlowVelocityX;       // Fluid velocity X (m/s)
    public float FlowVelocityY;       // Fluid velocity Y (m/s)
    public float FlowVelocityZ;       // Fluid velocity Z (m/s)
    public float StructuralStressKPa; // Lateral shear stress on solid boundary walls

    public bool IsSolid
    {
        readonly get => (Flags & 0x01) != 0;
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool IsBreached
    {
        readonly get => (Flags & 0x02) != 0;
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public readonly bool HasFluid => FluidVolume > 0;
    public readonly bool IsFull => FluidVolume >= 255;
    public readonly float FluidSlider => FluidVolume / 255.0f;

    public readonly Vector3 Velocity => new(FlowVelocityX, FlowVelocityY, FlowVelocityZ);
    public readonly float VelocityMagnitude => MathF.Sqrt(FlowVelocityX * FlowVelocityX + FlowVelocityY * FlowVelocityY + FlowVelocityZ * FlowVelocityZ);

    public readonly bool Equals(ContinuousFluidCell other) =>
        FluidVolume == other.FluidVolume &&
        SuspendedSilt == other.SuspendedSilt &&
        Flags == other.Flags &&
        MaterialId == other.MaterialId &&
        MathF.Abs(PressureHeadKPa - other.PressureHeadKPa) < 0.001f;

    public override readonly bool Equals(object? obj) => obj is ContinuousFluidCell other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(FluidVolume, Flags, MaterialId, PressureHeadKPa);
}

/// <summary>
/// Continuous 60Hz 3D Hydrology & Soil Erosion Engine for Project Chimera.
/// Replaces rigid 1..7 discrete steps with continuous 0..255 fluid volume transfers (3.9mm precision).
/// Simulates smooth rain puddles, downward gravity drainage, hydrostatic U-tube pressure,
/// dynamic silt scour (increasing AggregateGravelSlider), and zero steady-state heap allocations.
/// </summary>
public sealed class ContinuousHydrologyEngine
{
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime; // 1/60 s
    public const float WaterDensityKgM3 = 1000.0f;
    public const float GravityMs2 = 9.81f;

    public int DimX { get; }
    public int DimY { get; }
    public int DimZ { get; }
    public int TotalCells { get; }

    private readonly ContinuousFluidCell[] _cells;
    private readonly ContinuousFluidCell[] _scratch;

    // Soil erosion thresholds
    public float ScourVelocityThreshold { get; set; } = 1.5f;   // m/s required to wash silt away
    public float SettleVelocityThreshold { get; set; } = 0.5f;  // m/s below which silt deposits

    public ulong TotalTicksExecuted { get; private set; }
    public int TotalScourEvents { get; private set; }
    public int TotalDepositionEvents { get; private set; }

    public ContinuousHydrologyEngine(int dimX, int dimY, int dimZ)
    {
        if (dimX <= 0 || dimY <= 0 || dimZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;
        TotalCells = dimX * dimY * dimZ;

        _cells = new ContinuousFluidCell[TotalCells];
        _scratch = new ContinuousFluidCell[TotalCells];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => (y * DimZ + z) * DimX + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)DimX && (uint)y < (uint)DimY && (uint)z < (uint)DimZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref ContinuousFluidCell GetCell(int x, int y, int z) => ref _cells[GetIndex(x, y, z)];

    public void SetSolid(int x, int y, int z, ushort materialId)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell.IsSolid = true;
        cell.IsBreached = false;
        cell.MaterialId = materialId;
        cell.FluidVolume = 0;
        cell.PressureHeadKPa = 0f;
        cell.FlowVelocityX = 0f;
        cell.FlowVelocityY = 0f;
        cell.FlowVelocityZ = 0f;
    }

    public void SetAir(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell.IsSolid = false;
        cell.IsBreached = false;
        cell.MaterialId = 0;
        cell.FluidVolume = 0;
        cell.PressureHeadKPa = 0f;
        cell.FlowVelocityX = 0f;
        cell.FlowVelocityY = 0f;
        cell.FlowVelocityZ = 0f;
    }

    public void SetFluid(int x, int y, int z, byte volume = 255)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell.IsSolid = false;
        cell.MaterialId = 0;
        cell.FluidVolume = volume;
    }

    /// <summary>
    /// Executes one 60Hz discrete hydrological simulation micro-tick.
    /// Strictly 0 heap allocations.
    /// </summary>
    public void StepSimulationTick(ContinuousVoxelVolume? voxelVolume = null)
    {
        Array.Copy(_cells, _scratch, TotalCells);

        // 1. Vertical Gravity Transfer (Downward drainage into cell below)
        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int srcIdx = GetIndex(x, y, z);
                    ref readonly var src = ref _cells[srcIdx];
                    if (src.IsSolid || src.FluidVolume == 0) continue;

                    // Check cell directly below
                    if (y > 0)
                    {
                        int belowIdx = GetIndex(x, y - 1, z);
                        ref readonly var below = ref _cells[belowIdx];
                        if (!below.IsSolid && below.FluidVolume < 255)
                        {
                            int roomBelow = 255 - _scratch[belowIdx].FluidVolume;
                            int transfer = Math.Min((int)src.FluidVolume, roomBelow);

                            if (transfer > 0)
                            {
                                _scratch[belowIdx].FluidVolume = (byte)(_scratch[belowIdx].FluidVolume + transfer);
                                _scratch[srcIdx].FluidVolume = (byte)(_scratch[srcIdx].FluidVolume - transfer);
                                _scratch[srcIdx].FlowVelocityY = -MathF.Sqrt(2f * GravityMs2 * (transfer / 255.0f));
                            }
                        }
                    }
                }
            }
        }

        // 2. Horizontal Pressure & Volume Equalization
        Span<(int nx, int nz, int axis)> neighbors = stackalloc (int, int, int)[4];

        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int curIdx = GetIndex(x, y, z);
                    ref var cur = ref _scratch[curIdx];
                    if (cur.IsSolid || cur.FluidVolume == 0) continue;

                    // Cannot flow horizontally if cell below is open air and has room (gravity takes priority)
                    if (y > 0 && !_scratch[GetIndex(x, y - 1, z)].IsSolid && _scratch[GetIndex(x, y - 1, z)].FluidVolume < 255)
                    {
                        continue;
                    }

                    // Scan 4 horizontal neighbors (+X, -X, +Z, -Z)
                    neighbors[0] = (x + 1, z, 0);
                    neighbors[1] = (x - 1, z, 0);
                    neighbors[2] = (x, z + 1, 2);
                    neighbors[3] = (x, z - 1, 2);

                    for (int n = 0; n < 4; n++)
                    {
                        int nx = neighbors[n].nx;
                        int nz = neighbors[n].nz;
                        if (!InBounds(nx, y, nz)) continue;

                        int nIdx = GetIndex(nx, y, nz);
                        ref var nb = ref _scratch[nIdx];
                        if (nb.IsSolid) continue;

                        int diff = cur.FluidVolume - nb.FluidVolume;
                        if (diff > 1) // Minimum gradient to overcome fluid surface tension
                        {
                            int transfer = Math.Max(1, diff / 4);
                            cur.FluidVolume = (byte)(cur.FluidVolume - transfer);
                            nb.FluidVolume = (byte)(nb.FluidVolume + transfer);

                            float flowVel = MathF.Sqrt(GravityMs2 * (diff / 255.0f));
                            if (neighbors[n].axis == 0)
                            {
                                float sgn = (nx > x) ? 1f : -1f;
                                cur.FlowVelocityX = sgn * flowVel;
                                nb.FlowVelocityX = sgn * flowVel;
                            }
                            else
                            {
                                float sgn = (nz > z) ? 1f : -1f;
                                cur.FlowVelocityZ = sgn * flowVel;
                                nb.FlowVelocityZ = sgn * flowVel;
                            }
                        }
                    }
                }
            }
        }

        // 3. Hydrostatic Pressure Head Calculation & Soil Scour Coupling
        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _scratch[idx];

                    if (!cell.IsSolid && cell.FluidVolume > 0)
                    {
                        // Calculate fluid column head above
                        int headBlocks = 0;
                        for (int checkY = y + 1; checkY < DimY; checkY++)
                        {
                            ref readonly var above = ref _scratch[GetIndex(x, checkY, z)];
                            if (above.IsSolid || above.FluidVolume == 0) break;
                            headBlocks++;
                        }

                        float headMeters = headBlocks + (cell.FluidVolume / 255.0f);
                        cell.PressureHeadKPa = (WaterDensityKgM3 * GravityMs2 * headMeters) / 1000.0f;

                        // Soil scour on bed beneath flowing water:
                        if (voxelVolume != null && y > 0)
                        {
                            ContinuousVoxel floorVoxel = voxelVolume.GetContinuousVoxel(x, y - 1, z);
                            if (floorVoxel.IsSolid)
                            {
                                float speed = cell.VelocityMagnitude;

                                // Fast water scours silt out, increasing coarse aggregate gravel
                                if (speed >= ScourVelocityThreshold)
                                {
                                    float newGravel = Math.Min(1.0f, floorVoxel.Sliders.AggregateGravelSlider + 0.05f);
                                    byte newSilt = (byte)Math.Max(0, floorVoxel.Sliders.MudSiltLevel - 1);
                                    voxelVolume.SetContinuousVoxel(x, y - 1, z, floorVoxel
                                        .WithAggregateGravel(newGravel)
                                        .WithMoisture(1.0f)
                                        .WithSliders(floorVoxel.Sliders.WithSilt(newSilt).WithAggregateGravel(newGravel).WithMoisture(1.0f)));
                                    TotalScourEvents++;
                                }
                                // Calm water deposits suspended silt
                                else if (speed <= SettleVelocityThreshold && cell.SuspendedSilt > 0)
                                {
                                    byte newSilt = (byte)Math.Min(3, floorVoxel.Sliders.MudSiltLevel + 1);
                                    cell.SuspendedSilt = (byte)Math.Max(0, cell.SuspendedSilt - 1);
                                    voxelVolume.SetContinuousVoxel(x, y - 1, z, floorVoxel
                                        .WithSliders(floorVoxel.Sliders.WithSilt(newSilt).WithMoisture(1.0f)));
                                    TotalDepositionEvents++;
                                }
                                else
                                {
                                    // Submerged solid is always moist
                                    if (floorVoxel.Sliders.MoistureSlider < 1.0f)
                                    {
                                        voxelVolume.SetContinuousVoxel(x, y - 1, z, floorVoxel.WithMoisture(1.0f));
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        cell.PressureHeadKPa = 0f;
                        cell.FlowVelocityX *= 0.8f;
                        cell.FlowVelocityY *= 0.8f;
                        cell.FlowVelocityZ *= 0.8f;
                    }
                }
            }
        }

        Array.Copy(_scratch, _cells, TotalCells);
        TotalTicksExecuted++;
    }

    /// <summary>
    /// Simulates rainfall on surface voxels, depositing puddles and increasing moisture.
    /// </summary>
    public void ApplyRainfall(ContinuousVoxelVolume volume, float rainIntensity01 = 0.5f)
    {
        byte puddleVol = (byte)Math.Clamp((int)MathF.Round(rainIntensity01 * 20.0f), 1, 30);

        for (int z = 0; z < DimZ; z++)
        {
            for (int x = 0; x < DimX; x++)
            {
                // Find highest solid block
                for (int y = DimY - 2; y >= 0; y--)
                {
                    ContinuousVoxel v = volume.GetContinuousVoxel(x, y, z);
                    if (v.IsSolid)
                    {
                        // Increase surface moisture
                        float newMoist = Math.Min(1.0f, v.Sliders.MoistureSlider + 0.1f * rainIntensity01);
                        volume.SetContinuousVoxel(x, y, z, v.WithMoisture(newMoist));

                        // Add small puddle on top if air
                        ref var airCell = ref GetCell(x, y + 1, z);
                        if (!airCell.IsSolid && airCell.FluidVolume < 50)
                        {
                            airCell.FluidVolume = (byte)Math.Min(255, airCell.FluidVolume + puddleVol);
                        }
                        break;
                    }
                }
            }
        }
    }
}
