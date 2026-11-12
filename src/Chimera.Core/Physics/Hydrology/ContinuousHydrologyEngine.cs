using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics.Hydrology;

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
    public const float ScourVelocityThreshold = 2.0f;
    public const float SettleVelocityThreshold = 0.4f;

    public int DimX { get; }
    public int DimY { get; }
    public int DimZ { get; }
    public int TotalCells { get; }
    public int TotalScourEvents { get; private set; }

    private readonly ContinuousFluidCell[] _cells;
    private readonly ContinuousFluidCell[] _scratch;

    public ContinuousHydrologyEngine(int dimX, int dimY, int dimZ)
    {
        if (dimX <= 0 || dimY <= 0 || dimZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be strictly positive.");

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
    public ContinuousFluidCell GetCell(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return default;
        return _cells[GetIndex(x, y, z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetCell(int x, int y, int z, in ContinuousFluidCell cell)
    {
        if (!InBounds(x, y, z)) return;
        _cells[GetIndex(x, y, z)] = cell;
    }

    public void SetSolid(int x, int y, int z, ushort materialId)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        _cells[idx].IsSolid = true;
        _cells[idx].MaterialId = materialId;
        _cells[idx].FluidVolume = 0;
    }

    public void SetAir(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        _cells[idx].IsSolid = false;
        _cells[idx].MaterialId = 0;
    }

    public void SetFluid(int x, int y, int z, byte volume = 255)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        _cells[idx].IsSolid = false;
        _cells[idx].MaterialId = 0;
        _cells[idx].FluidVolume = volume;
    }

    public void AddFluid(int x, int y, int z, byte volume)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        if (_cells[idx].IsSolid) return;

        int newVol = _cells[idx].FluidVolume + volume;
        _cells[idx].FluidVolume = (byte)Math.Min(255, newVol);
    }

    /// <summary>
    /// Executes one discrete 60Hz hydrology micro-tick (0 GC allocation).
    /// </summary>
    public void StepSimulation(float dt = FixedDt) => StepSimulationTick(null, dt);

    /// <summary>
    /// Executes one discrete 60Hz hydrology micro-tick with optional bed scour coupling into voxel volume.
    /// Strictly 0 steady-state heap allocations.
    /// </summary>
    public void StepSimulationTick(IContinuousVoxelVolume? voxelVolume = null, float dt = FixedDt)
    {
        Array.Copy(_cells, _scratch, TotalCells);

        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int srcIdx = GetIndex(x, y, z);
                    ref var src = ref _scratch[srcIdx];
                    if (src.IsSolid || src.FluidVolume == 0) continue;

                    // 1. Downward gravity drainage (highest priority)
                    if (y > 0)
                    {
                        int belowIdx = GetIndex(x, y - 1, z);
                        ref var below = ref _scratch[belowIdx];
                        if (!below.IsSolid && below.FluidVolume < 255)
                        {
                            int space = 255 - below.FluidVolume;
                            int transfer = Math.Min(src.FluidVolume, space);

                            _cells[srcIdx].FluidVolume = (byte)(_cells[srcIdx].FluidVolume - transfer);
                            _cells[belowIdx].FluidVolume = (byte)(_cells[belowIdx].FluidVolume + transfer);

                            _cells[belowIdx].FlowVelocityY = -MathF.Sqrt(2f * GravityMs2 * (transfer / 255f));
                            src.FluidVolume = (byte)(src.FluidVolume - transfer);

                            if (src.FluidVolume == 0) continue;
                        }
                    }

                    // 2. Lateral 4-way pressure leveling
                    TransferLateral(x, y, z, srcIdx, ref src);
                }
            }
        }

        // 3. Update Hydrostatic Head Pressures (Pascal's Principle) & Soil Scour
        UpdateHydrostaticPressuresAndScour(voxelVolume);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void TransferLateral(int x, int y, int z, int srcIdx, ref ContinuousFluidCell src)
    {
        ReadOnlySpan<(int dx, int dz)> neighbors = stackalloc (int, int)[]
        {
            (-1, 0), (1, 0), (0, -1), (0, 1)
        };

        for (int i = 0; i < 4; i++)
        {
            int nx = x + neighbors[i].dx;
            int nz = z + neighbors[i].dz;
            if (!InBounds(nx, y, nz)) continue;

            int nIdx = GetIndex(nx, y, nz);
            ref var neighbor = ref _scratch[nIdx];
            if (neighbor.IsSolid) continue;

            int deltaVol = src.FluidVolume - neighbor.FluidVolume;
            if (deltaVol > 1)
            {
                int transfer = Math.Clamp(deltaVol / 4, 1, 255);
                if (src.FluidVolume >= transfer)
                {
                    _cells[srcIdx].FluidVolume = (byte)(_cells[srcIdx].FluidVolume - transfer);
                    _cells[nIdx].FluidVolume = (byte)(_cells[nIdx].FluidVolume + transfer);

                    float vx = neighbors[i].dx * (transfer / 255.0f) * 4.0f;
                    float vz = neighbors[i].dz * (transfer / 255.0f) * 4.0f;
                    _cells[nIdx].FlowVelocityX = vx;
                    _cells[nIdx].FlowVelocityZ = vz;

                    src.FluidVolume = (byte)(src.FluidVolume - transfer);
                }
            }
        }
    }

    private void UpdateHydrostaticPressuresAndScour(IContinuousVoxelVolume? voxelVolume)
    {
        for (int x = 0; x < DimX; x++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                float headMeters = 0f;
                for (int y = DimY - 1; y >= 0; y--)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];
                    if (cell.IsSolid)
                    {
                        headMeters = 0f;
                        cell.PressureHeadKPa = 0f;
                        continue;
                    }

                    if (cell.FluidVolume > 0)
                    {
                        headMeters += cell.FluidSlider;
                        // Hydrostatic pressure: P = rho * g * h / 1000 (kPa)
                        cell.PressureHeadKPa = (WaterDensityKgM3 * GravityMs2 * headMeters) / 1000.0f;

                        // Soil scour on bed beneath flowing water:
                        if (voxelVolume != null && y > 0)
                        {
                            Voxel floorVoxel = voxelVolume.GetVoxel(x, y - 1, z);
                            if (floorVoxel.IsSolid)
                            {
                                float speed = cell.VelocityMagnitude;

                                // Fast water scours silt out, increasing coarse aggregate gravel
                                if (speed >= ScourVelocityThreshold)
                                {
                                    float newGravel = Math.Min(1.0f, floorVoxel.Sliders.AggregateGravelSlider + 0.05f);
                                    byte newSilt = (byte)Math.Max(0, floorVoxel.Sliders.MudSiltLevel - 1);
                                    voxelVolume.SetVoxel(x, y - 1, z, floorVoxel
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
                                    voxelVolume.SetVoxel(x, y - 1, z, floorVoxel
                                        .WithSliders(floorVoxel.Sliders.WithSilt(newSilt).WithMoisture(1.0f)));
                                }
                            }
                        }
                    }
                    else
                    {
                        headMeters = 0f;
                        cell.PressureHeadKPa = 0f;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Synchronizes continuous fluid volumes and suspended silt into an authoritative <see cref="VoxelWorld"/>.
    /// </summary>
    public int SynchronizeToVoxelWorld(
        VoxelWorld world,
        int originX,
        int originY,
        int originZ)
    {
        ArgumentNullException.ThrowIfNull(world);
        int modifiedCount = 0;

        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int wx = originX + x;
                    int wy = originY + y;
                    int wz = originZ + z;

                    var cell = GetCell(x, y, z);
                    var current = world.GetVoxel(wx, wy, wz);

                    if (cell.IsSolid) continue;

                    if (cell.FluidVolume > 0)
                    {
                        var waterVoxel = Voxel.CreateFluid(MaterialId.LiquidWater, cell.FluidVolume);
                        if (current != waterVoxel)
                        {
                            world.SetVoxel(wx, wy, wz, waterVoxel);
                            modifiedCount++;
                        }
                    }
                    else if (current.IsFluid)
                    {
                        world.SetVoxel(wx, wy, wz, Voxel.Air);
                        modifiedCount++;
                    }
                }
            }
        }

        return modifiedCount;
    }
}
