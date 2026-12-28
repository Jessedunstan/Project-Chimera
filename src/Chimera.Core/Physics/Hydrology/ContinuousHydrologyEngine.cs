using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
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

    private readonly ContiguousBuffer<ContinuousFluidCell> _cells;
    private readonly ContiguousBuffer<ContinuousFluidCell> _scratch;
    private UnifiedPotentialField? _unifiedField;
    private int _unifiedOffsetX;
    private int _unifiedOffsetY;
    private int _unifiedOffsetZ;

    public UnifiedPotentialField? AttachedUnifiedField => _unifiedField;

    public ContinuousHydrologyEngine(int dimX, int dimY, int dimZ)
    {
        if (dimX <= 0 || dimY <= 0 || dimZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be strictly positive.");

        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;
        TotalCells = dimX * dimY * dimZ;

        _cells = new ContiguousBuffer<ContinuousFluidCell>(TotalCells) { Count = TotalCells };
        _scratch = new ContiguousBuffer<ContinuousFluidCell>(TotalCells) { Count = TotalCells };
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
        _cells.AsReadOnlySpan().CopyTo(_scratch.AsSpan());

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

        // 4. Route continuous fluid & erosion flux through attached UnifiedPotentialField
        if (_unifiedField != null)
        {
            SyncToUnifiedField();
        }
    }

    /// <summary>
    /// Attaches an authoritative <see cref="UnifiedPotentialField"/> at world origin (0, 0, 0)
    /// and synchronizes continuous fluid mass, hydrostatic head, and erosion state (0B GC).
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) =>
        AttachUnifiedField(unifiedField, 0, 0, 0);

    /// <summary>
    /// Attaches an authoritative <see cref="UnifiedPotentialField"/> at the specified world offset
    /// and synchronizes continuous fluid mass, hydrostatic head, and erosion state (0B GC).
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField, int offsetX, int offsetY, int offsetZ)
    {
        _unifiedField = unifiedField;
        _unifiedOffsetX = offsetX;
        _unifiedOffsetY = offsetY;
        _unifiedOffsetZ = offsetZ;

        if (unifiedField != null)
        {
            SyncToUnifiedField();
        }
    }

    /// <summary>
    /// Synchronizes continuous 0..255 fluid volume, hydrostatic head, suspended silt,
    /// and boundary shear stress into the attached <see cref="UnifiedPotentialField"/> (0B GC).
    /// </summary>
    public int SyncToUnifiedField()
    {
        UnifiedPotentialField? field = _unifiedField;
        if (field == null) return 0;

        float kPaPerMeter = (WaterDensityKgM3 * GravityMs2) / 1000.0f;
        int synced = 0;

        for (int y = 0; y < DimY; y++)
        {
            int wy = _unifiedOffsetY + y;
            for (int z = 0; z < DimZ; z++)
            {
                int wz = _unifiedOffsetZ + z;
                for (int x = 0; x < DimX; x++)
                {
                    ref readonly ContinuousFluidCell cell = ref _cells[GetIndex(x, y, z)];
                    int wx = _unifiedOffsetX + x;

                    bool exists = field.TryGetCell(wx, wy, wz, out UnifiedCellState uCell);
                    bool hasState = cell.IsSolid || cell.FluidVolume > 0 || cell.SuspendedSilt > 0 ||
                                    cell.IsBreached || cell.StructuralStressKPa > 0.0f;
                    if (!exists && !hasState)
                    {
                        continue;
                    }

                    if (!exists)
                    {
                        uCell = UnifiedCellState.CreateDefault();
                    }

                    float waterMassKg = !cell.IsSolid && cell.FluidVolume > 0
                        ? cell.FluidSlider * WaterDensityKgM3
                        : 0.0f;
                    uCell.WaterMassKg = waterMassKg;
                    uCell.HydrostaticHeadMeters = (!cell.IsSolid && cell.FluidVolume > 0)
                        ? (cell.PressureHeadKPa > 0.0f ? cell.PressureHeadKPa / kPaPerMeter : cell.FluidSlider)
                        : 0.0f;

                    float siltKg = cell.SuspendedSilt * 2.0f;
                    if (siltKg > 0.0f || !cell.IsSolid)
                    {
                        uCell.SiltMassKg = MathF.Max(uCell.SiltMassKg, siltKg);
                    }
                    float totalMass = waterMassKg + uCell.SiltMassKg;
                    uCell.SlurryPackingFraction = (!cell.IsSolid && totalMass > 1e-4f)
                        ? Math.Clamp(uCell.SiltMassKg / (totalMass + 1e-4f), 0.0f, UnifiedCellState.MaxSlurryPackingFraction)
                        : 0.0f;

                    uCell.ElasticStressPa = cell.StructuralStressKPa * 1000.0f;
                    if (cell.IsBreached)
                    {
                        uCell.FractureDamage01 = 1.0f;
                    }
                    if (!cell.IsSolid && cell.FluidVolume > 0)
                    {
                        uCell.SubstrateMoisture01 = 1.0f;
                    }

                    uCell.AccumulatedFluidFluxKg = 0.0f;

                    ushort flags = (ushort)(uCell.Flags | (ushort)UnifiedCellFlags.Active);
                    if (cell.IsSolid) flags |= (ushort)UnifiedCellFlags.Solid;
                    else flags &= (ushort)~UnifiedCellFlags.Solid;

                    if (!cell.IsSolid && cell.FluidVolume > 0) flags |= (ushort)UnifiedCellFlags.Fluid;
                    else flags &= (ushort)~UnifiedCellFlags.Fluid;

                    if (!cell.IsSolid && cell.IsFull) flags |= (ushort)UnifiedCellFlags.Saturated;
                    else flags &= (ushort)~UnifiedCellFlags.Saturated;

                    if (cell.IsBreached) flags |= (ushort)UnifiedCellFlags.Fractured;

                    uCell.Flags = flags;
                    uCell.MaterialIdRaw = cell.IsSolid
                        ? cell.MaterialId
                        : (cell.FluidVolume > 0 ? (ushort)MaterialId.LiquidWater : (ushort)0);

                    if (field.SetCell(wx, wy, wz, in uCell))
                    {
                        synced++;
                    }
                }
            }
        }

        return synced;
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
                        if (y > 0)
                        {
                            float speed = cell.VelocityMagnitude;
                            bool floorIsSolid = _cells[GetIndex(x, y - 1, z)].IsSolid;

                            if (voxelVolume != null)
                            {
                                Voxel floorVoxel = voxelVolume.GetVoxel(x, y - 1, z);
                                if (floorVoxel.IsSolid)
                                {
                                    floorIsSolid = true;

                                    // Fast water scours silt out, increasing coarse aggregate gravel
                                    if (speed >= ScourVelocityThreshold)
                                    {
                                        float newGravel = Math.Min(1.0f, floorVoxel.Sliders.AggregateGravelSlider + 0.05f);
                                        byte newSilt = (byte)Math.Max(0, floorVoxel.Sliders.MudSiltLevel - 1);
                                        Voxel scouredFloor = floorVoxel
                                            .WithAggregateGravel(newGravel)
                                            .WithMoisture(1.0f)
                                            .WithSliders(floorVoxel.Sliders.WithSilt(newSilt).WithAggregateGravel(newGravel).WithMoisture(1.0f));
                                        UnifiedPotentialField.CommitVoxelConservative(
                                            voxelVolume,
                                            x,
                                            y - 1,
                                            z,
                                            in scouredFloor,
                                            _unifiedField,
                                            _unifiedOffsetX,
                                            _unifiedOffsetY,
                                            _unifiedOffsetZ);
                                        TotalScourEvents++;
                                        RouteErosionFluxToUnifiedField(x, y, z, isScour: true, speed);
                                    }
                                    // Calm water deposits suspended silt
                                    else if (speed <= SettleVelocityThreshold && cell.SuspendedSilt > 0)
                                    {
                                        byte newSilt = (byte)Math.Min(3, floorVoxel.Sliders.MudSiltLevel + 1);
                                        cell.SuspendedSilt = (byte)Math.Max(0, cell.SuspendedSilt - 1);
                                        Voxel siltedFloor = floorVoxel
                                            .WithSliders(floorVoxel.Sliders.WithSilt(newSilt).WithMoisture(1.0f));
                                        UnifiedPotentialField.CommitVoxelConservative(
                                            voxelVolume,
                                            x,
                                            y - 1,
                                            z,
                                            in siltedFloor,
                                            _unifiedField,
                                            _unifiedOffsetX,
                                            _unifiedOffsetY,
                                            _unifiedOffsetZ);
                                        RouteErosionFluxToUnifiedField(x, y, z, isScour: false, speed);
                                    }
                                }
                            }
                            else if (_unifiedField != null && floorIsSolid)
                            {
                                if (speed >= ScourVelocityThreshold)
                                {
                                    cell.SuspendedSilt = (byte)Math.Min(255, cell.SuspendedSilt + 1);
                                    TotalScourEvents++;
                                    RouteErosionFluxToUnifiedField(x, y, z, isScour: true, speed);
                                }
                                else if (speed <= SettleVelocityThreshold && cell.SuspendedSilt > 0)
                                {
                                    cell.SuspendedSilt = (byte)Math.Max(0, cell.SuspendedSilt - 1);
                                    RouteErosionFluxToUnifiedField(x, y, z, isScour: false, speed);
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

    private void RouteErosionFluxToUnifiedField(int x, int y, int z, bool isScour, float flowSpeedMps)
    {
        UnifiedPotentialField? field = _unifiedField;
        if (field == null || y <= 0) return;

        int wx = _unifiedOffsetX + x;
        int wy = _unifiedOffsetY + y;
        int wz = _unifiedOffsetZ + z;

        if (!field.TryGetCell(wx, wy - 1, wz, out UnifiedCellState floorCell))
        {
            floorCell = UnifiedCellState.CreateDefault();
            floorCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        }

        const float unitSiltKg = 2.0f;
        if (isScour)
        {
            floorCell.SiltMassKg = MathF.Max(0.0f, floorCell.SiltMassKg - unitSiltKg);
            floorCell.ElasticStressPa += flowSpeedMps * flowSpeedMps * 0.5f * WaterDensityKgM3;
            floorCell.FractureDamage01 = Math.Clamp(floorCell.FractureDamage01 + 0.01f, 0.0f, 1.0f);
            floorCell.SubstrateMoisture01 = 1.0f;
            field.SetCell(wx, wy - 1, wz, in floorCell);

            if (field.TryGetCell(wx, wy, wz, out UnifiedCellState waterCell))
            {
                waterCell.SiltMassKg += unitSiltKg;
                field.SetCell(wx, wy, wz, in waterCell);
            }
        }
        else
        {
            floorCell.SiltMassKg += unitSiltKg;
            floorCell.NutrientCarbonMassKg += unitSiltKg * 0.02f;
            floorCell.SubstrateMoisture01 = 1.0f;
            floorCell.Flags |= (ushort)UnifiedCellFlags.Saturated;
            field.SetCell(wx, wy - 1, wz, in floorCell);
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
                        if (UnifiedPotentialField.CommitVoxelConservative(
                            world,
                            wx,
                            wy,
                            wz,
                            in waterVoxel,
                            _unifiedField,
                            _unifiedOffsetX - originX,
                            _unifiedOffsetY - originY,
                            _unifiedOffsetZ - originZ))
                        {
                            modifiedCount++;
                        }
                    }
                    else if (current.IsFluid)
                    {
                        var airVoxel = Voxel.Air;
                        if (UnifiedPotentialField.CommitVoxelConservative(
                            world,
                            wx,
                            wy,
                            wz,
                            in airVoxel,
                            _unifiedField,
                            _unifiedOffsetX - originX,
                            _unifiedOffsetY - originY,
                            _unifiedOffsetZ - originZ))
                        {
                            modifiedCount++;
                        }
                    }
                }
            }
        }

        return modifiedCount;
    }
}
