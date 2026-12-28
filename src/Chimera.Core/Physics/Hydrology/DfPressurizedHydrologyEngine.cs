using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;

namespace Chimera.Core.Physics.Hydrology;

/// <summary>
/// High-performance 3D pressurized hydrology and structural hydraulic erosion engine for Dwarf Fortress mechanics.
/// Simulates discrete 0-7 fluid volumes, hydrostatic head pressure (P = rho * g * h), U-tube upward fountains,
/// material shear yield blowouts (soft dirt dams bursting under pressure), and high-velocity silt scour/deposition.
/// Zero steady-state heap allocations in 60Hz tick loop.
/// </summary>
public sealed class DfPressurizedHydrologyEngine
{
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }

    private const byte StoneCapillaryEvaporationTicks = 8;

    private static readonly int[] NeighborDx8 = [1, -1, 0, 0, 1, -1, 1, -1];
    private static readonly int[] NeighborDz8 = [0, 0, 1, -1, 1, 1, -1, -1];
    private static readonly float[] NeighborInvDist8 = [1.0f, 1.0f, 1.0f, 1.0f, 0.70710678f, 0.70710678f, 0.70710678f, 0.70710678f];

    private readonly ContiguousBuffer<DfPressurizedFluidCell> _cells;
    private readonly ContiguousBuffer<DfPressurizedFluidCell> _scratch;
    private readonly byte[] _capillaryAge;
    private readonly byte[] _eqDepth;
    private readonly byte[] _eqLower;
    private readonly byte[] _eqHigher;
    private readonly DfHydrologyBreachEvent[] _breachBuffer = new DfHydrologyBreachEvent[64];
    private int _breachCount;
    private UnifiedPotentialField? _unifiedField;
    private int _unifiedOffsetX;
    private int _unifiedOffsetY;
    private int _unifiedOffsetZ;

    public UnifiedPotentialField? AttachedUnifiedField => _unifiedField;

    // Physical Constants & Sliders
    public float FluidDensityKgM3 { get; set; } = 1000.0f; // Water density: 1000 kg/m^3
    public float GravityMs2 { get; set; } = 9.81f;          // Gravitational acceleration
    public float ErosionVelocityThreshold { get; set; } = 2.0f;  // m/s to scour silt
    public float DepositionVelocityThreshold { get; set; } = 0.5f; // m/s to settle silt

    // Telemetry & Metrics
    public int TotalWallBlowouts { get; private set; }
    public int TotalSiltScoured { get; private set; }
    public int TotalSiltDeposited { get; private set; }
    public float MaxPressureHeadObserved { get; private set; }
    public int TotalWaterVolume
    {
        get
        {
            int vol = 0;
            for (int i = 0; i < _cells.Count; i++)
            {
                if (!_cells[i].IsSolid)
                {
                    vol += _cells[i].WaterDepth;
                }
            }
            return vol;
        }
    }

    public DfPressurizedHydrologyEngine(int sizeX, int sizeY, int sizeZ)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be strictly positive.");

        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        int total = sizeX * sizeY * sizeZ;
        _cells = new ContiguousBuffer<DfPressurizedFluidCell>(total) { Count = total };
        _scratch = new ContiguousBuffer<DfPressurizedFluidCell>(total) { Count = total };
        _capillaryAge = new byte[total];
        _eqDepth = new byte[total];
        _eqLower = new byte[total];
        _eqHigher = new byte[total];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        x >= 0 && x < SizeX && y >= 0 && y < SizeY && z >= 0 && z < SizeZ;

    public ref DfPressurizedFluidCell GetCell(int x, int y, int z) =>
        ref _cells[GetIndex(x, y, z)];

    public bool TryGetCellSample(int x, int y, int z, out DfPressurizedFluidCell cell)
    {
        if (!InBounds(x, y, z))
        {
            cell = default;
            return false;
        }
        cell = _cells[GetIndex(x, y, z)];
        return true;
    }

    public void ResetGrid()
    {
        _cells.AsSpan().Clear();
        _scratch.AsSpan().Clear();
        Array.Clear(_capillaryAge, 0, _capillaryAge.Length);
        _breachCount = 0;
        MaxPressureHeadObserved = 0f;
    }

    public int DrainBreachEvents(Span<DfHydrologyBreachEvent> destination)
    {
        int count = Math.Min(_breachCount, destination.Length);
        for (int i = 0; i < count; i++)
        {
            destination[i] = _breachBuffer[i];
        }
        _breachCount = 0;
        return count;
    }

    public void SetSolid(int x, int y, int z, ushort materialId)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        ref var cell = ref _cells[idx];
        cell.IsSolid = true;
        cell.IsBreached = false;
        cell.IsCapillaryFilm = false;
        cell.MaterialId = materialId;
        cell.VoxelMaterialId = 0;
        cell.WaterDepth = 0;
        cell.PressureHeadKPa = 0;
        cell.FlowVelocityX = 0;
        cell.FlowVelocityY = 0;
        cell.FlowVelocityZ = 0;
        _capillaryAge[idx] = 0;
    }

    public void SetSolid(int x, int y, int z, MaterialId voxelMaterial)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        ref var cell = ref _cells[idx];
        cell.IsSolid = true;
        cell.IsBreached = false;
        cell.IsCapillaryFilm = false;
        cell.MaterialId = MapMaterialIdToDfCode(voxelMaterial);
        cell.VoxelMaterialId = (ushort)voxelMaterial;
        cell.WaterDepth = 0;
        cell.PressureHeadKPa = 0;
        cell.FlowVelocityX = 0;
        cell.FlowVelocityY = 0;
        cell.FlowVelocityZ = 0;
        _capillaryAge[idx] = 0;
    }

    public void SetAir(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        ref var cell = ref _cells[idx];
        cell.IsSolid = false;
        cell.IsBreached = false;
        cell.IsCapillaryFilm = false;
        cell.MaterialId = DfMaterialManifest.MatNone;
        cell.VoxelMaterialId = 0;
        cell.WaterDepth = 0;
        cell.PressureHeadKPa = 0;
        cell.StructuralStressKPa = 0;
        cell.FlowVelocityX = 0;
        cell.FlowVelocityY = 0;
        cell.FlowVelocityZ = 0;
        _capillaryAge[idx] = 0;
    }

    public void AddWater(int x, int y, int z, byte depth)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        ref var cell = ref _cells[idx];
        if (!cell.IsSolid)
        {
            cell.WaterDepth = (byte)Math.Clamp(cell.WaterDepth + depth, 0, 7);
            if (cell.WaterDepth >= 2)
            {
                cell.IsCapillaryFilm = false;
                _capillaryAge[idx] = 0;
            }
        }
    }

    /// <summary>
    /// Executes a discrete 60Hz tick step of pressurized hydrology.
    /// Operates purely on contiguous unmanaged memory buffers.
    /// Zero heap allocations.
    /// </summary>
    public void Step(ulong microTickIndex)
    {
        // 1. Copy active cells to scratch double-buffer
        _cells.AsReadOnlySpan().CopyTo(_scratch.AsSpan());

        // 2. Vertical gravity flow (free fluid falling down)
        StepGravity();

        // 3. Compute hydrostatic pressure heads across connected fluid columns
        StepHydrostaticPressureHeads();

        // 4. Pressurized U-tube upward flow and high-pressure jet propagation
        StepPressurizedUpwardAndJetFlow();

        // 5. Evaluate lateral hydrostatic shear stress against solid retaining walls (Blowouts)
        StepWallShearStressAndBlowouts();

        // 6. High-velocity scour and calm deposition of agricultural mud silt
        StepSiltScourAndDeposition();

        // 7. Lateral equalization for unconfined open water (steepest-gradient 8-neighbor drop-off + symmetric flux equalization)
        StepLateralEqualization(microTickIndex);

        // 8. Capillary puddle thinning, wet-earth soil infiltration & stone evaporation on drained surfaces
        StepCapillaryPuddleDrainage();

        // 9. Synchronize discrete 0-7 depth, hydrostatic head, capillary film & silt onto attached UnifiedPotentialField
        if (_unifiedField != null)
        {
            SyncToUnifiedField();
        }
    }

    /// <summary>
    /// Attaches an authoritative <see cref="UnifiedPotentialField"/> at world origin (0, 0, 0)
    /// and immediately maps discrete 0-7 fluid depth and capillary state onto <see cref="UnifiedCellState"/>.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) =>
        AttachUnifiedField(unifiedField, 0, 0, 0);

    /// <summary>
    /// Attaches an authoritative <see cref="UnifiedPotentialField"/> at the specified world offset
    /// and immediately maps discrete 0-7 fluid depth and capillary state onto <see cref="UnifiedCellState"/>.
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
    /// Maps discrete 0-7 pressurized water depth, capillary film, wet-soil infiltration,
    /// hydrostatic head, and silt onto the attached <see cref="UnifiedPotentialField"/> (0B GC).
    /// </summary>
    public int SyncToUnifiedField()
    {
        UnifiedPotentialField? field = _unifiedField;
        if (field == null) return 0;

        float safeDensity = MathF.Max(1.0f, FluidDensityKgM3);
        float kPaPerMeter = (safeDensity * MathF.Max(0.1f, GravityMs2)) / 1000.0f;
        int synced = 0;

        for (int y = 0; y < SizeY; y++)
        {
            int wy = _unifiedOffsetY + y;
            for (int z = 0; z < SizeZ; z++)
            {
                int wz = _unifiedOffsetZ + z;
                for (int x = 0; x < SizeX; x++)
                {
                    ref readonly DfPressurizedFluidCell cell = ref _cells[GetIndex(x, y, z)];
                    int wx = _unifiedOffsetX + x;

                    bool exists = field.TryGetCell(wx, wy, wz, out UnifiedCellState uCell);
                    bool hasState = cell.IsSolid || cell.WaterDepth > 0 || cell.IsBreached ||
                                    cell.IsWetSoil || cell.IsCapillaryFilm ||
                                    cell.MudSilt > 0 || cell.SuspendedSilt > 0 || cell.StructuralStressKPa > 0.0f;
                    if (!exists && !hasState)
                    {
                        continue;
                    }

                    if (!exists)
                    {
                        uCell = UnifiedCellState.CreateDefault();
                    }

                    float waterMassKg = 0.0f;
                    if (!cell.IsSolid && cell.WaterDepth > 0)
                    {
                        waterMassKg = (cell.IsCapillaryFilm && cell.WaterDepth == 1)
                            ? safeDensity * (16.0f / 255.0f)
                            : (cell.WaterDepth / 7.0f) * safeDensity;
                    }

                    uCell.WaterMassKg = waterMassKg;
                    uCell.HydrostaticHeadMeters = (!cell.IsSolid && cell.WaterDepth > 0)
                        ? (cell.PressureHeadKPa > 0.0f ? cell.PressureHeadKPa / kPaPerMeter : waterMassKg / safeDensity)
                        : 0.0f;

                    float siltKg = cell.IsSolid ? cell.MudSilt * 25.0f : cell.SuspendedSilt * 15.0f;
                    uCell.SiltMassKg = siltKg;
                    float totalMass = waterMassKg + siltKg;
                    uCell.SlurryPackingFraction = (!cell.IsSolid && totalMass > 1e-4f)
                        ? Math.Clamp(siltKg / (totalMass + 1e-4f), 0.0f, UnifiedCellState.MaxSlurryPackingFraction)
                        : 0.0f;

                    uCell.ElasticStressPa = cell.IsSolid ? cell.StructuralStressKPa * 1000.0f : 0.0f;
                    if (cell.IsBreached)
                    {
                        uCell.FractureDamage01 = 1.0f;
                    }

                    if (cell.IsWetSoil)
                    {
                        uCell.SubstrateMoisture01 = 1.0f;
                    }
                    else if (cell.IsCapillaryFilm)
                    {
                        uCell.SubstrateMoisture01 = MathF.Max(uCell.SubstrateMoisture01, 0.35f);
                    }

                    uCell.PermeabilityM2 = cell.IsSolid
                        ? (IsPermeableSoil(cell.MaterialId) ? 5.0e-5f : 2.0e-7f)
                        : 1.0e-4f;
                    uCell.AccumulatedFluidFluxKg = 0.0f;

                    ushort flags = (ushort)(uCell.Flags | (ushort)UnifiedCellFlags.Active);
                    if (cell.IsSolid) flags |= (ushort)UnifiedCellFlags.Solid;
                    else flags &= (ushort)~UnifiedCellFlags.Solid;

                    if (!cell.IsSolid && cell.WaterDepth > 0) flags |= (ushort)UnifiedCellFlags.Fluid;
                    else flags &= (ushort)~UnifiedCellFlags.Fluid;

                    if ((!cell.IsSolid && cell.WaterDepth >= 7) || cell.IsWetSoil) flags |= (ushort)UnifiedCellFlags.Saturated;
                    else flags &= (ushort)~UnifiedCellFlags.Saturated;

                    if (cell.IsBreached) flags |= (ushort)UnifiedCellFlags.Fractured;

                    uCell.Flags = flags;
                    uCell.MaterialIdRaw = cell.IsSolid
                        ? (cell.VoxelMaterialId != 0 ? cell.VoxelMaterialId : (ushort)MapDfCodeToMaterialId(cell.MaterialId))
                        : (cell.WaterDepth > 0 ? (ushort)MaterialId.LiquidWater : (ushort)0);

                    if (field.SetCell(wx, wy, wz, in uCell))
                    {
                        synced++;
                    }
                }
            }
        }

        return synced;
    }

    private void StepGravity()
    {
        // Decay resting vertical velocities at y = 0
        for (int z = 0; z < SizeZ; z++)
        {
            for (int x = 0; x < SizeX; x++)
            {
                ref var floorCell = ref _cells[GetIndex(x, 0, z)];
                if (!floorCell.IsSolid && floorCell.FlowVelocityY < 0f)
                {
                    floorCell.FlowVelocityY *= 0.5f;
                    if (MathF.Abs(floorCell.FlowVelocityY) < 0.05f) floorCell.FlowVelocityY = 0f;
                }
            }
        }

        // Process falling fluids from bottom upwards
        for (int y = 1; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int currentIdx = GetIndex(x, y, z);
                    int belowIdx = GetIndex(x, y - 1, z);

                    ref var curr = ref _cells[currentIdx];
                    ref var below = ref _cells[belowIdx];

                    if (curr.IsSolid) continue;

                    // If cell has upward momentum from a pressurized fountain, decelerate under gravity
                    if (curr.FlowVelocityY > 0)
                    {
                        curr.FlowVelocityY -= GravityMs2 * 0.1f; // 10Hz tick deceleration
                        if (curr.FlowVelocityY < 0) curr.FlowVelocityY = 0;
                        continue; // Do not fall downward while upward jet momentum is positive!
                    }

                    if (!below.IsSolid && curr.WaterDepth > 0 && below.WaterDepth < 7)
                    {
                        byte transfer = (byte)Math.Min((int)curr.WaterDepth, 7 - below.WaterDepth);
                        curr.WaterDepth -= transfer;
                        below.WaterDepth += transfer;
                        below.IsCapillaryFilm = false;
                        _capillaryAge[belowIdx] = 0;

                        // Downward gravity velocity
                        below.FlowVelocityY = -MathF.Sqrt(2.0f * GravityMs2 * 1.0f);
                    }
                    else if (curr.FlowVelocityY < 0f)
                    {
                        curr.FlowVelocityY *= 0.5f;
                        if (MathF.Abs(curr.FlowVelocityY) < 0.05f) curr.FlowVelocityY = 0f;
                    }
                }
            }
        }
    }

    private void StepHydrostaticPressureHeads()
    {
        float maxP = 0f;

        // For each column (X, Z), scan from top to bottom
        for (int x = 0; x < SizeX; x++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                int surfaceY = -1;

                // Find highest open water surface in this column
                for (int y = SizeY - 1; y >= 0; y--)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];
                    if (cell.IsSolid)
                    {
                        surfaceY = -1; // Blocked column
                        continue;
                    }

                    if (cell.WaterDepth > 0 && surfaceY < 0)
                    {
                        surfaceY = y;
                    }

                    if (cell.WaterDepth == 0)
                    {
                        surfaceY = -1;
                        cell.PressureHeadKPa = 0f;
                        cell.IsConfined = false;
                        continue;
                    }

                    // Water exists in this cell
                    int headDeltaY = (surfaceY >= y) ? (surfaceY - y) : 0;
                    
                    // Hydrostatic pressure in kPa: P = (rho * g * DeltaH) / 1000
                    float pressureKPa = (FluidDensityKgM3 * GravityMs2 * headDeltaY) / 1000.0f;
                    
                    // Add voxel local fraction pressure (full cell = +9.81 kPa)
                    pressureKPa += (cell.WaterDepth / 7.0f) * (FluidDensityKgM3 * GravityMs2 * 1.0f / 1000.0f);

                    cell.PressureHeadKPa = pressureKPa;
                    if (pressureKPa > maxP) maxP = pressureKPa;

                    // If cell is full and has solid block or full water above, mark confined
                    bool aboveSolidOrFull = (y + 1 < SizeY) && (_cells[GetIndex(x, y + 1, z)].IsSolid || _cells[GetIndex(x, y + 1, z)].IsFull);
                    cell.IsConfined = aboveSolidOrFull && cell.IsFull;
                }
            }
        }

        // Propagate pressure laterally and vertically through contiguous full cells (conduits/aqueducts/pipes)
        bool changed = true;
        int maxPasses = 8;
        for (int pass = 0; pass < maxPasses && changed; pass++)
        {
            changed = false;
            for (int y = 0; y < SizeY; y++)
            {
                for (int z = 0; z < SizeZ; z++)
                {
                    for (int x = 0; x < SizeX; x++)
                    {
                        int idx = GetIndex(x, y, z);
                        ref var cell = ref _cells[idx];
                        if (cell.IsSolid || cell.PressureHeadKPa <= 0 || (cell.WaterDepth < 7 && !cell.IsConfined)) continue;

                        if (PropagatePressureToFullNeighbor(ref cell, x + 1, y, z)) changed = true;
                        if (PropagatePressureToFullNeighbor(ref cell, x - 1, y, z)) changed = true;
                        if (PropagatePressureToFullNeighbor(ref cell, x, y + 1, z)) changed = true;
                        if (PropagatePressureToFullNeighbor(ref cell, x, y - 1, z)) changed = true;
                        if (PropagatePressureToFullNeighbor(ref cell, x, y, z + 1)) changed = true;
                        if (PropagatePressureToFullNeighbor(ref cell, x, y, z - 1)) changed = true;
                    }
                }
            }
        }

        MaxPressureHeadObserved = maxP;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool PropagatePressureToFullNeighbor(ref DfPressurizedFluidCell cell, int nx, int ny, int nz)
    {
        if (!InBounds(nx, ny, nz)) return false;
        ref var neighbor = ref _cells[GetIndex(nx, ny, nz)];
        if (!neighbor.IsSolid && (neighbor.WaterDepth >= 4 || neighbor.IsConfined))
        {
            if (cell.PressureHeadKPa > neighbor.PressureHeadKPa)
            {
                neighbor.PressureHeadKPa = cell.PressureHeadKPa;
                return true;
            }
        }
        return false;
    }

    private void StepPressurizedUpwardAndJetFlow()
    {
        // U-Tube Upward Flow: High pressure forces fluid upward into open air, creating sustained vertical fountain jet
        float minUpwardPressureThreshold = (FluidDensityKgM3 * GravityMs2 * 1.25f) / 1000.0f; // ~12.26 kPa (must exceed 1 open surface block)
        for (int y = 0; y < SizeY - 1; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int currentIdx = GetIndex(x, y, z);
                    ref var curr = ref _cells[currentIdx];

                    if (curr.IsSolid || curr.WaterDepth == 0 || curr.PressureHeadKPa <= minUpwardPressureThreshold) continue;

                    // Only open nozzles (opening into air) erupt a fountain spout
                    int aboveIdx = GetIndex(x, y + 1, z);
                    ref var above = ref _cells[aboveIdx];
                    if (above.IsSolid || above.IsFull) continue;

                    float excessPressureKPa = curr.PressureHeadKPa - minUpwardPressureThreshold;
                    int maxSpoutHeight = Math.Clamp((int)(excessPressureKPa / minUpwardPressureThreshold), 1, 8);

                    // Torricelli jet velocity upwards: V = sqrt(2 * DeltaP / rho)
                    float deltaPPa = excessPressureKPa * 1000.0f;
                    float baseJetVelocity = MathF.Sqrt(2.0f * MathF.Max(0f, deltaPPa) / FluidDensityKgM3);
                    curr.FlowVelocityY = MathF.Min(25.0f, baseJetVelocity);

                    // Conserve mass: jet volume is strictly drawn from source cell (no infinite water creation).
                    byte sourceBudget = curr.WaterDepth;
                    if (sourceBudget == 0) continue;

                    // Erupt upward fountain column into the open air above nozzle within available budget
                    for (int h = 1; h <= maxSpoutHeight && (y + h) < SizeY && sourceBudget > 0; h++)
                    {
                        int jetIdx = GetIndex(x, y + h, z);
                        ref var jetCell = ref _cells[jetIdx];
                        if (jetCell.IsSolid) break; // Hits overhead rock ceiling

                        byte targetDepth = (byte)Math.Clamp(7 - (h * 7 / (maxSpoutHeight + 1)), 2, 7);
                        if (jetCell.WaterDepth >= targetDepth) continue;

                        byte needed = (byte)(targetDepth - jetCell.WaterDepth);
                        byte transfer = needed <= sourceBudget ? needed : sourceBudget;
                        jetCell.WaterDepth += transfer;
                        curr.WaterDepth -= transfer;
                        sourceBudget -= transfer;

                        // Velocity decreases as jet climbs against gravity: v^2 = v0^2 - 2*g*h
                        float remVelSq = (baseJetVelocity * baseJetVelocity) - (2.0f * GravityMs2 * h);
                        jetCell.FlowVelocityY = remVelSq > 0 ? MathF.Sqrt(remVelSq) : 1.5f;
                        jetCell.PressureHeadKPa = MathF.Max(0f, curr.PressureHeadKPa - (h * minUpwardPressureThreshold));
                    }
                }
            }
        }
    }

    private void StepWallShearStressAndBlowouts()
    {
        // Evaluate hydrostatic shear stress on solid containment blocks
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];
                    if (!cell.IsSolid) continue;

                    // Find maximum lateral hydrostatic pressure exerted by any adjacent fluid neighbor
                    float maxAdjacentPressure = 0f;
                    Vector3 flowOutVector = Vector3.Zero;

                    CheckNeighborHydrostaticStress(x + 1, y, z, ref maxAdjacentPressure, ref flowOutVector, new Vector3(-1, 0, 0));
                    CheckNeighborHydrostaticStress(x - 1, y, z, ref maxAdjacentPressure, ref flowOutVector, new Vector3(1, 0, 0));
                    CheckNeighborHydrostaticStress(x, y, z + 1, ref maxAdjacentPressure, ref flowOutVector, new Vector3(0, 0, -1));
                    CheckNeighborHydrostaticStress(x, y, z - 1, ref maxAdjacentPressure, ref flowOutVector, new Vector3(0, 0, 1));

                    cell.StructuralStressKPa = maxAdjacentPressure;
                    if (maxAdjacentPressure <= 0f) continue;

                    // Compare against Material Shear Yield strength (preferring exact VoxelMaterialId registry when bound)
                    float shearYield = cell.VoxelMaterialId != 0
                        ? MaterialRegistry.GetProperties((MaterialId)cell.VoxelMaterialId).ShearYield
                        : DfMaterialManifest.Get(cell.MaterialId).ShearYield;

                    // If shear stress exceeds shear yield -> CATASTROPHIC DAM BLOWOUT!
                    if (maxAdjacentPressure > shearYield && shearYield > 0f)
                    {
                        ushort breachedDfMat = cell.MaterialId;
                        ushort breachedVoxelMat = cell.VoxelMaterialId != 0
                            ? cell.VoxelMaterialId
                            : (ushort)MapDfCodeToMaterialId(breachedDfMat);

                        cell.IsSolid = false;
                        cell.IsBreached = true;
                        cell.MaterialId = DfMaterialManifest.MatNone;
                        cell.VoxelMaterialId = 0;
                        TotalWallBlowouts++;

                        // Burst velocity into breached cell
                        float burstVelocity = MathF.Sqrt(2.0f * (maxAdjacentPressure * 1000.0f) / FluidDensityKgM3);
                        float clampedBurstSpeed = MathF.Min(20.0f, burstVelocity);
                        Vector3 burst = flowOutVector * clampedBurstSpeed;
                        cell.FlowVelocityX = burst.X;
                        cell.FlowVelocityY = burst.Y;
                        cell.FlowVelocityZ = burst.Z;

                        // Mass-conserving fluid inrush: drain only from adjacent pressurized fluid neighbors
                        byte drained = 0;
                        drained += DrainFromNeighbor(x + 1, y, z, (byte)(7 - drained));
                        drained += DrainFromNeighbor(x - 1, y, z, (byte)(7 - drained));
                        drained += DrainFromNeighbor(x, y, z + 1, (byte)(7 - drained));
                        drained += DrainFromNeighbor(x, y, z - 1, (byte)(7 - drained));
                        cell.WaterDepth = drained;
                        cell.PressureHeadKPa = maxAdjacentPressure;

                        if (_breachCount < _breachBuffer.Length)
                        {
                            _breachBuffer[_breachCount++] = new DfHydrologyBreachEvent(
                                x, y, z,
                                breachedDfMat,
                                breachedVoxelMat,
                                maxAdjacentPressure,
                                shearYield,
                                clampedBurstSpeed,
                                drained);
                        }
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private byte DrainFromNeighbor(int nx, int ny, int nz, byte maxTake)
    {
        if (maxTake == 0 || !InBounds(nx, ny, nz)) return 0;
        ref var n = ref _cells[GetIndex(nx, ny, nz)];
        if (n.IsSolid || n.WaterDepth == 0) return 0;
        byte take = n.WaterDepth <= maxTake ? n.WaterDepth : maxTake;
        n.WaterDepth -= take;
        return take;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CheckNeighborHydrostaticStress(int nx, int ny, int nz, ref float maxP, ref Vector3 flowDir, Vector3 pushFromNeighbor)
    {
        if (!InBounds(nx, ny, nz)) return;
        ref var neighbor = ref _cells[GetIndex(nx, ny, nz)];
        if (!neighbor.IsSolid && neighbor.WaterDepth > 0)
        {
            if (neighbor.PressureHeadKPa > maxP)
            {
                maxP = neighbor.PressureHeadKPa;
                flowDir = pushFromNeighbor;
            }
        }
    }

    private void StepSiltScourAndDeposition()
    {
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];
                    if (cell.IsSolid || cell.WaterDepth == 0) continue;

                    float speed = cell.VelocityMagnitude;

                    // High velocity flow: scour silt from floor below
                    if (speed >= ErosionVelocityThreshold && y > 0)
                    {
                        ref var floor = ref _cells[GetIndex(x, y - 1, z)];
                        if (floor.IsSolid && floor.MudSilt > 0)
                        {
                            floor.MudSilt--;
                            cell.SuspendedSilt = (byte)Math.Min(10, cell.SuspendedSilt + 1);
                            TotalSiltScoured++;
                        }
                    }
                    // Calm flow: deposit suspended silt onto floor below
                    else if (speed <= DepositionVelocityThreshold && cell.SuspendedSilt > 0 && y > 0)
                    {
                        ref var floor = ref _cells[GetIndex(x, y - 1, z)];
                        if (floor.IsSolid && floor.MudSilt < 3)
                        {
                            floor.MudSilt++;
                            cell.SuspendedSilt--;
                            TotalSiltDeposited++;
                        }
                    }
                }
            }
        }
    }

    private void StepLateralEqualization(ulong microTickIndex)
    {
        // Gently decay residual lateral velocity so calm pools settle and deposit suspended silt,
        // while active flows/blowouts maintain kinetic momentum.
        for (int i = 0; i < _cells.Count; i++)
        {
            ref var c = ref _cells[i];
            if (c.IsSolid || c.WaterDepth == 0)
            {
                c.FlowVelocityX = 0f;
                c.FlowVelocityZ = 0f;
                continue;
            }

            if (c.WaterDepth >= 2)
            {
                c.IsCapillaryFilm = false;
                _capillaryAge[i] = 0;
            }

            c.FlowVelocityX *= 0.65f;
            c.FlowVelocityZ *= 0.65f;
            if (MathF.Abs(c.FlowVelocityX) < 0.02f) c.FlowVelocityX = 0f;
            if (MathF.Abs(c.FlowVelocityZ) < 0.02f) c.FlowVelocityZ = 0f;
        }

        // 1. Steepest-gradient 8-neighbor drop-off seeking (unbiased across all 8 directions)
        StepSteepestDropOffFlow(microTickIndex);

        // 2. Symmetric energy-bounded 8-neighbor flux equalization (zero directional bias, guaranteed convergence)
        StepSymmetricLateralEqualization(microTickIndex);
    }

    private void StepSteepestDropOffFlow(ulong microTickIndex)
    {
        for (int i = 0; i < _cells.Count; i++)
        {
            _eqDepth[i] = _cells[i].IsSolid ? (byte)0 : _cells[i].WaterDepth;
        }

        for (int y = 1; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    byte snapDepth = _eqDepth[idx];
                    if (snapDepth == 0) continue;

                    ref var source = ref _cells[idx];
                    if (source.IsSolid || source.WaterDepth == 0) continue;

                    float bestGradient = 0f;
                    int bestMask = 0;
                    int tieCount = 0;

                    for (int dir = 0; dir < 8; dir++)
                    {
                        int dx = NeighborDx8[dir];
                        int dz = NeighborDz8[dir];
                        int tx = x + dx;
                        int tz = z + dz;
                        if (!InBounds(tx, y, tz)) continue;

                        int tIdx = GetIndex(tx, y, tz);
                        ref readonly var targetSnap = ref _cells[tIdx];
                        if (targetSnap.IsSolid || targetSnap.WaterDepth >= 7) continue;

                        if (dx != 0 && dz != 0 && !HasOpenDiagonalFlank(x, y, z, dx, dz)) continue;

                        int openDropLevels = 0;
                        float dropRoom = 0f;
                        int maxScan = Math.Min(4, y);
                        for (int d = 1; d <= maxScan; d++)
                        {
                            ref readonly var dropCell = ref _cells[GetIndex(tx, y - d, tz)];
                            if (dropCell.IsSolid || dropCell.WaterDepth >= 7) break;
                            openDropLevels++;
                            dropRoom += (7 - dropCell.WaterDepth) * (1.0f / 7.0f);
                        }
                        if (openDropLevels == 0) continue;

                        float headDiff = Math.Max(0, snapDepth - targetSnap.WaterDepth) * (1.0f / 7.0f);
                        float gradient = (dropRoom + headDiff) * NeighborInvDist8[dir];

                        if (gradient > bestGradient + 1e-4f)
                        {
                            bestGradient = gradient;
                            bestMask = 1 << dir;
                            tieCount = 1;
                        }
                        else if (gradient >= bestGradient - 1e-4f)
                        {
                            bestMask |= 1 << dir;
                            tieCount++;
                        }
                    }

                    if (tieCount == 0) continue;

                    byte sendBudget = source.WaterDepth > 2
                        ? (byte)Math.Min((int)source.WaterDepth, Math.Max(tieCount, (source.WaterDepth + 1) / 2))
                        : (byte)1;

                    int startOrder = (int)((microTickIndex + (ulong)(x * 31 + z * 17)) % (ulong)tieCount);
                    int matched = 0;

                    // Distribute budget evenly across tied steepest-gradient drop-offs starting at rotated offset
                    for (int pass = 0; pass < 8 && sendBudget > 0 && source.WaterDepth > 0; pass++)
                    {
                        // Walk all 8 directions starting from a rotated direction index for unbiased tie-breaking
                        int dir = (pass + startOrder) & 7;
                        if ((bestMask & (1 << dir)) == 0) continue;

                        int dx = NeighborDx8[dir];
                        int dz = NeighborDz8[dir];
                        int tIdx = GetIndex(x + dx, y, z + dz);
                        ref var target = ref _cells[tIdx];

                        byte room = (byte)(7 - target.WaterDepth);
                        if (room == 0) continue;

                        int remainingTies = Math.Max(1, tieCount - matched);
                        byte want = (byte)Math.Max(1, sendBudget / remainingTies);
                        byte actual = Math.Min(want, Math.Min(sendBudget, Math.Min(source.WaterDepth, room)));
                        if (actual == 0) continue;

                        source.WaterDepth -= actual;
                        target.WaterDepth += actual;
                        target.IsCapillaryFilm = false;
                        _capillaryAge[tIdx] = 0;

                        float invLen = NeighborInvDist8[dir];
                        target.FlowVelocityX = dx * 1.8f * invLen;
                        target.FlowVelocityZ = dz * 1.8f * invLen;

                        sendBudget -= actual;
                        matched++;
                    }
                }
            }
        }
    }

    private void StepSymmetricLateralEqualization(ulong microTickIndex)
    {
        for (int i = 0; i < _cells.Count; i++)
        {
            _eqDepth[i] = _cells[i].IsSolid ? (byte)0 : _cells[i].WaterDepth;
        }

        bool anySteep = false;
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    int lower = 0;
                    int higher = 0;

                    if (!_cells[idx].IsSolid)
                    {
                        byte dSelf = _eqDepth[idx];
                        for (int dir = 0; dir < 8; dir++)
                        {
                            int dx = NeighborDx8[dir];
                            int dz = NeighborDz8[dir];
                            int nx = x + dx;
                            int nz = z + dz;
                            if (!InBounds(nx, y, nz)) continue;
                            if (dx != 0 && dz != 0 && !HasOpenDiagonalFlank(x, y, z, dx, dz)) continue;

                            int nIdx = GetIndex(nx, y, nz);
                            if (_cells[nIdx].IsSolid) continue;

                            int delta = dSelf - _eqDepth[nIdx];
                            if (delta >= 2) lower++;
                            else if (delta <= -2) higher++;
                        }
                    }

                    _eqLower[idx] = (byte)lower;
                    _eqHigher[idx] = (byte)higher;
                    if (lower > 0) anySteep = true;
                }
            }
        }

        if (!anySteep) return;

        long energyBefore = ComputeLateralEnergy(useSnapshot: true);
        bool moved = ApplySymmetric8Transfers(careful: false);
        if (moved && ComputeLateralEnergy(useSnapshot: false) >= energyBefore)
        {
            for (int i = 0; i < _cells.Count; i++)
            {
                if (!_cells[i].IsSolid)
                {
                    _cells[i].WaterDepth = _eqDepth[i];
                }
            }
            ApplySymmetric8Transfers(careful: true);
        }

        // Low-depth remainder steepest-gradient pass: handles cases where 2 <= depth < lower (integer division == 0)
        // Strictly verifies liveDelta >= 2 so every single-unit spread reduces sum(d^2) monotonically.
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    if (_eqLower[idx] == 0) continue;

                    ref var source = ref _cells[idx];
                    if (source.IsSolid || source.WaterDepth < 2) continue;

                    float bestGradient = 0f;
                    int bestMask = 0;
                    int tieCount = 0;

                    for (int dir = 0; dir < 8; dir++)
                    {
                        int dx = NeighborDx8[dir];
                        int dz = NeighborDz8[dir];
                        int tx = x + dx;
                        int tz = z + dz;
                        if (!InBounds(tx, y, tz)) continue;
                        if (dx != 0 && dz != 0 && !HasOpenDiagonalFlank(x, y, z, dx, dz)) continue;

                        int tIdx = GetIndex(tx, y, tz);
                        ref readonly var target = ref _cells[tIdx];
                        if (target.IsSolid || target.WaterDepth >= 7) continue;

                        int liveDelta = source.WaterDepth - target.WaterDepth;
                        if (liveDelta < 2) continue;

                        float gradient = liveDelta * NeighborInvDist8[dir];
                        if (gradient > bestGradient + 1e-4f)
                        {
                            bestGradient = gradient;
                            bestMask = 1 << dir;
                            tieCount = 1;
                        }
                        else if (gradient >= bestGradient - 1e-4f)
                        {
                            bestMask |= 1 << dir;
                            tieCount++;
                        }
                    }

                    if (tieCount == 0) continue;

                    int maxMoves = Math.Min(tieCount, source.WaterDepth / 2);
                    int startOrder = (int)((microTickIndex + (ulong)(x * 31 + z * 17)) % (ulong)tieCount);
                    int moves = 0;

                    for (int pass = 0; pass < 8 && moves < maxMoves && source.WaterDepth >= 2; pass++)
                    {
                        int dir = (pass + startOrder) & 7;
                        if ((bestMask & (1 << dir)) == 0) continue;

                        int dx = NeighborDx8[dir];
                        int dz = NeighborDz8[dir];
                        int tIdx = GetIndex(x + dx, y, z + dz);
                        ref var target = ref _cells[tIdx];
                        if (target.WaterDepth >= 7 || (source.WaterDepth - target.WaterDepth) < 2) continue;

                        source.WaterDepth--;
                        target.WaterDepth++;
                        target.IsCapillaryFilm = false;
                        _capillaryAge[tIdx] = 0;

                        float invLen = NeighborInvDist8[dir];
                        target.FlowVelocityX = dx * 1.5f * invLen;
                        target.FlowVelocityZ = dz * 1.5f * invLen;
                        moves++;
                    }
                }
            }
        }
    }

    private bool ApplySymmetric8Transfers(bool careful)
    {
        bool moved = false;
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    int lower = _eqLower[idx];
                    if (lower == 0) continue;

                    byte dSrc = _eqDepth[idx];
                    for (int dir = 0; dir < 8; dir++)
                    {
                        int dx = NeighborDx8[dir];
                        int dz = NeighborDz8[dir];
                        int tx = x + dx;
                        int tz = z + dz;
                        if (!InBounds(tx, y, tz)) continue;
                        if (dx != 0 && dz != 0 && !HasOpenDiagonalFlank(x, y, z, dx, dz)) continue;

                        int tIdx = GetIndex(tx, y, tz);
                        if (_cells[tIdx].IsSolid) continue;

                        int dDst = _eqDepth[tIdx];
                        int delta = dSrc - dDst;
                        if (delta < 2) continue;

                        int transfer;
                        if (careful)
                        {
                            int s = lower + _eqHigher[idx];
                            int t = _eqLower[tIdx] + _eqHigher[tIdx];
                            int denom = s + t;
                            int energyBound = ((2 * delta) + denom - 1) / denom - 1;
                            transfer = Math.Min(delta / 2, energyBound);
                        }
                        else
                        {
                            transfer = Math.Max(1, delta / (2 * lower));
                        }

                        transfer = Math.Min(transfer, dSrc / lower);
                        int higherDst = Math.Max(1, (int)_eqHigher[tIdx]);
                        transfer = Math.Min(transfer, (7 - dDst) / higherDst);
                        if (transfer <= 0) continue;

                        _cells[idx].WaterDepth -= (byte)transfer;
                        ref var target = ref _cells[tIdx];
                        target.WaterDepth += (byte)transfer;
                        target.IsCapillaryFilm = false;
                        _capillaryAge[tIdx] = 0;

                        float invLen = NeighborInvDist8[dir];
                        target.FlowVelocityX = dx * 1.5f * invLen;
                        target.FlowVelocityZ = dz * 1.5f * invLen;
                        moved = true;
                    }
                }
            }
        }
        return moved;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private long ComputeLateralEnergy(bool useSnapshot)
    {
        long energy = 0;
        for (int i = 0; i < _cells.Count; i++)
        {
            if (_cells[i].IsSolid) continue;
            int d = useSnapshot ? _eqDepth[i] : _cells[i].WaterDepth;
            energy += d * d;
        }
        return energy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool HasOpenDiagonalFlank(int x, int y, int z, int dx, int dz)
    {
        bool flankX = InBounds(x + dx, y, z) && !_cells[GetIndex(x + dx, y, z)].IsSolid;
        bool flankZ = InBounds(x, y, z + dz) && !_cells[GetIndex(x, y, z + dz)].IsSolid;
        return flankX || flankZ;
    }

    private void StepCapillaryPuddleDrainage()
    {
        for (int y = 1; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];
                    if (cell.IsSolid || cell.WaterDepth == 0)
                    {
                        cell.IsCapillaryFilm = false;
                        _capillaryAge[idx] = 0;
                        continue;
                    }

                    ref var below = ref _cells[GetIndex(x, y - 1, z)];
                    if (!below.IsSolid)
                    {
                        cell.IsCapillaryFilm = false;
                        _capillaryAge[idx] = 0;
                        continue;
                    }

                    below.IsWetSoil = true;

                    bool hasFluidAbove = (y + 1 < SizeY) &&
                        !_cells[GetIndex(x, y + 1, z)].IsSolid &&
                        _cells[GetIndex(x, y + 1, z)].WaterDepth > 0;

                    if (cell.WaterDepth == 1 && !hasFluidAbove && !HasDeepFluidNeighbor(x, y, z))
                    {
                        if (!cell.IsCapillaryFilm)
                        {
                            // First tick isolated: thin into a capillary puddle film
                            cell.IsCapillaryFilm = true;
                            _capillaryAge[idx] = 1;
                        }
                        else if (IsPermeableSoil(below.MaterialId))
                        {
                            // Second tick on permeable soil: absorb completely into wet-earth soil state
                            cell.WaterDepth = 0;
                            cell.IsCapillaryFilm = false;
                            cell.FlowVelocityX = 0f;
                            cell.FlowVelocityY = 0f;
                            cell.FlowVelocityZ = 0f;
                            cell.PressureHeadKPa = 0f;
                            _capillaryAge[idx] = 0;
                        }
                        else
                        {
                            // Impermeable stone: gradually evaporate residual thin film so drained rock never keeps permanent 1-unit blocks
                            if (_capillaryAge[idx] < StoneCapillaryEvaporationTicks)
                            {
                                _capillaryAge[idx]++;
                            }
                            else
                            {
                                cell.WaterDepth = 0;
                                cell.IsCapillaryFilm = false;
                                cell.FlowVelocityX = 0f;
                                cell.FlowVelocityY = 0f;
                                cell.FlowVelocityZ = 0f;
                                cell.PressureHeadKPa = 0f;
                                _capillaryAge[idx] = 0;
                            }
                        }
                    }
                    else
                    {
                        cell.IsCapillaryFilm = false;
                        _capillaryAge[idx] = 0;
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool HasDeepFluidNeighbor(int x, int y, int z)
    {
        for (int dir = 0; dir < 8; dir++)
        {
            int nx = x + NeighborDx8[dir];
            int nz = z + NeighborDz8[dir];
            if (InBounds(nx, y, nz) && !_cells[GetIndex(nx, y, nz)].IsSolid && _cells[GetIndex(nx, y, nz)].WaterDepth >= 2)
            {
                return true;
            }
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPermeableSoil(ushort dfMaterialId) =>
        dfMaterialId == DfMaterialManifest.MatSoilDirt ||
        dfMaterialId == DfMaterialManifest.MatClay;

    public static ushort MapMaterialIdToDfCode(MaterialId mat) => mat switch
    {
        MaterialId.None => DfMaterialManifest.MatNone,
        MaterialId.SoilLoam or MaterialId.SoilPeat or MaterialId.SoilHumus or MaterialId.SoilSand or MaterialId.SoilSilt => DfMaterialManifest.MatSoilDirt,
        MaterialId.SoilClay => DfMaterialManifest.MatClay,
        MaterialId.RockLimestone => DfMaterialManifest.MatLimestone,
        MaterialId.RockDolomite => DfMaterialManifest.MatDolomite,
        MaterialId.RockChalk => DfMaterialManifest.MatChalk,
        MaterialId.RockMarble => DfMaterialManifest.MatMarble,
        MaterialId.RockSandstone => DfMaterialManifest.MatSandstone,
        MaterialId.RockQuartzite => DfMaterialManifest.MatQuartzite,
        MaterialId.RockSlate => DfMaterialManifest.MatSlate,
        MaterialId.RockGranite => DfMaterialManifest.MatGranite,
        MaterialId.RockGabbro => DfMaterialManifest.MatGabbro,
        MaterialId.RockBasalt => DfMaterialManifest.MatBasalt,
        MaterialId.RockObsidian => DfMaterialManifest.MatObsidian,
        MaterialId.MetalIron => DfMaterialManifest.MatIron,
        MaterialId.MetalSteel => DfMaterialManifest.MatSteel,
        MaterialId.MetalCopper => DfMaterialManifest.MatCopper,
        MaterialId.MetalBronze => DfMaterialManifest.MatBronze,
        MaterialId.MetalGold => DfMaterialManifest.MatGold,
        MaterialId.MetalSilver => DfMaterialManifest.MatSilver,
        MaterialId.MetalPlatinum => DfMaterialManifest.MatPlatinum,
        MaterialId.MetalAdamantine => DfMaterialManifest.MatAdamantine,
        MaterialId.WoodOak or MaterialId.WoodPine or MaterialId.WoodRedwood or MaterialId.WoodTowerCap => DfMaterialManifest.MatWoodOak,
        MaterialId.SolidIce => DfMaterialManifest.MatIce,
        MaterialId.LiquidWater => DfMaterialManifest.MatWater,
        MaterialId.LiquidMagma => DfMaterialManifest.MatMagma,
        _ => DfMaterialManifest.MatLimestone
    };

    public static MaterialId MapDfCodeToMaterialId(ushort dfCode) => dfCode switch
    {
        DfMaterialManifest.MatSoilDirt => MaterialId.SoilLoam,
        DfMaterialManifest.MatClay => MaterialId.SoilClay,
        DfMaterialManifest.MatLimestone => MaterialId.RockLimestone,
        DfMaterialManifest.MatDolomite => MaterialId.RockDolomite,
        DfMaterialManifest.MatChalk => MaterialId.RockChalk,
        DfMaterialManifest.MatMarble => MaterialId.RockMarble,
        DfMaterialManifest.MatSandstone => MaterialId.RockSandstone,
        DfMaterialManifest.MatQuartzite => MaterialId.RockQuartzite,
        DfMaterialManifest.MatSlate => MaterialId.RockSlate,
        DfMaterialManifest.MatGranite => MaterialId.RockGranite,
        DfMaterialManifest.MatGabbro => MaterialId.RockGabbro,
        DfMaterialManifest.MatBasalt => MaterialId.RockBasalt,
        DfMaterialManifest.MatObsidian => MaterialId.RockObsidian,
        DfMaterialManifest.MatIron => MaterialId.MetalIron,
        DfMaterialManifest.MatSteel => MaterialId.MetalSteel,
        DfMaterialManifest.MatCopper => MaterialId.MetalCopper,
        DfMaterialManifest.MatBronze => MaterialId.MetalBronze,
        DfMaterialManifest.MatWoodOak => MaterialId.WoodOak,
        DfMaterialManifest.MatIce => MaterialId.SolidIce,
        DfMaterialManifest.MatWater => MaterialId.LiquidWater,
        DfMaterialManifest.MatMagma => MaterialId.LiquidMagma,
        _ => MaterialId.None
    };
}
