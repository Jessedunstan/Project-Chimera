using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;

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

    private readonly DfPressurizedFluidCell[] _cells;
    private readonly DfPressurizedFluidCell[] _scratch;
    private readonly DfHydrologyBreachEvent[] _breachBuffer = new DfHydrologyBreachEvent[64];
    private int _breachCount;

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
            for (int i = 0; i < _cells.Length; i++)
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
        _cells = new DfPressurizedFluidCell[total];
        _scratch = new DfPressurizedFluidCell[total];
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
        Array.Clear(_cells, 0, _cells.Length);
        Array.Clear(_scratch, 0, _scratch.Length);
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
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell.IsSolid = true;
        cell.IsBreached = false;
        cell.MaterialId = materialId;
        cell.VoxelMaterialId = 0;
        cell.WaterDepth = 0;
        cell.PressureHeadKPa = 0;
        cell.FlowVelocityX = 0;
        cell.FlowVelocityY = 0;
        cell.FlowVelocityZ = 0;
    }

    public void SetSolid(int x, int y, int z, MaterialId voxelMaterial)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell.IsSolid = true;
        cell.IsBreached = false;
        cell.MaterialId = MapMaterialIdToDfCode(voxelMaterial);
        cell.VoxelMaterialId = (ushort)voxelMaterial;
        cell.WaterDepth = 0;
        cell.PressureHeadKPa = 0;
        cell.FlowVelocityX = 0;
        cell.FlowVelocityY = 0;
        cell.FlowVelocityZ = 0;
    }

    public void SetAir(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell.IsSolid = false;
        cell.IsBreached = false;
        cell.MaterialId = DfMaterialManifest.MatNone;
        cell.VoxelMaterialId = 0;
        cell.WaterDepth = 0;
        cell.PressureHeadKPa = 0;
        cell.StructuralStressKPa = 0;
        cell.FlowVelocityX = 0;
        cell.FlowVelocityY = 0;
        cell.FlowVelocityZ = 0;
    }

    public void AddWater(int x, int y, int z, byte depth)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        if (!cell.IsSolid)
        {
            cell.WaterDepth = (byte)Math.Clamp(cell.WaterDepth + depth, 0, 7);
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
        Array.Copy(_cells, _scratch, _cells.Length);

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

        // 7. Lateral equalization for unconfined open water (8-neighbor + slope-seeking)
        StepLateralEqualization();

        // 8. Capillary puddle thinning & wet-earth soil infiltration on drained surfaces
        StepCapillaryPuddleDrainage();
    }

    private void StepGravity()
    {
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

                    if (curr.IsSolid || below.IsSolid) continue;

                    // If cell has upward momentum from a pressurized fountain, decelerate under gravity
                    if (curr.FlowVelocityY > 0)
                    {
                        curr.FlowVelocityY -= GravityMs2 * 0.1f; // 10Hz tick deceleration
                        if (curr.FlowVelocityY < 0) curr.FlowVelocityY = 0;
                        continue; // Do not fall downward while upward jet momentum is positive!
                    }

                    if (curr.WaterDepth > 0 && below.WaterDepth < 7)
                    {
                        byte transfer = (byte)Math.Min((int)curr.WaterDepth, 7 - below.WaterDepth);
                        curr.WaterDepth -= transfer;
                        below.WaterDepth += transfer;

                        // Downward gravity velocity
                        below.FlowVelocityY = -MathF.Sqrt(2.0f * GravityMs2 * 1.0f);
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

    private void StepLateralEqualization()
    {
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];
                    ref var scratchCell = ref _scratch[idx];
                    if (cell.IsSolid || cell.WaterDepth == 0) continue;

                    // Clear capillary flag whenever cell is actively flowing/deep
                    if (cell.WaterDepth >= 2)
                    {
                        cell.IsCapillaryFilm = false;
                    }

                    // 1. Slope/drop-off seeking across all 8 horizontal neighbors (prevents stuck water on ledges/diagonal minima)
                    if (TrySeekDropOff(ref cell, x, y, z))
                    {
                        continue;
                    }

                    if (cell.WaterDepth <= 1) continue;

                    // 2. Cardinal equalization
                    TryEqualize(ref cell, scratchCell.WaterDepth, x, z, x + 1, y, z);
                    TryEqualize(ref cell, scratchCell.WaterDepth, x, z, x - 1, y, z);
                    TryEqualize(ref cell, scratchCell.WaterDepth, x, z, x, y, z + 1);
                    TryEqualize(ref cell, scratchCell.WaterDepth, x, z, x, y, z - 1);

                    // 3. Diagonal equalization (eliminates diagonal local minima)
                    TryEqualize(ref cell, scratchCell.WaterDepth, x, z, x + 1, y, z + 1);
                    TryEqualize(ref cell, scratchCell.WaterDepth, x, z, x - 1, y, z + 1);
                    TryEqualize(ref cell, scratchCell.WaterDepth, x, z, x + 1, y, z - 1);
                    TryEqualize(ref cell, scratchCell.WaterDepth, x, z, x - 1, y, z - 1);
                }
            }
        }
    }

    private bool TrySeekDropOff(ref DfPressurizedFluidCell source, int sx, int sy, int sz)
    {
        if (sy <= 0 || source.WaterDepth == 0) return false;

        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                int tx = sx + dx;
                int tz = sz + dz;
                if (!InBounds(tx, sy, tz)) continue;

                ref var target = ref _cells[GetIndex(tx, sy, tz)];
                if (target.IsSolid || target.WaterDepth >= 7) continue;

                ref readonly var belowTarget = ref _cells[GetIndex(tx, sy - 1, tz)];
                if (belowTarget.IsSolid || belowTarget.WaterDepth >= 7) continue;

                // Diagonal move requires at least one open cardinal flank so water doesn't clip through solid corners
                if (dx != 0 && dz != 0)
                {
                    bool flankXOpen = InBounds(sx + dx, sy, sz) && !_cells[GetIndex(sx + dx, sy, sz)].IsSolid;
                    bool flankZOpen = InBounds(sx, sy, sz + dz) && !_cells[GetIndex(sx, sy, sz + dz)].IsSolid;
                    if (!flankXOpen && !flankZOpen) continue;
                }

                byte transfer = source.WaterDepth > 2 ? (byte)(source.WaterDepth / 2) : (byte)1;
                source.WaterDepth -= transfer;
                target.WaterDepth = (byte)Math.Min(7, target.WaterDepth + transfer);
                target.IsCapillaryFilm = false;
                float invLen = (dx != 0 && dz != 0) ? 0.70710678f : 1.0f;
                target.FlowVelocityX = dx * 1.8f * invLen;
                target.FlowVelocityZ = dz * 1.8f * invLen;
                return true;
            }
        }

        return false;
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
                    if (cell.IsSolid || cell.WaterDepth == 0) continue;

                    ref var below = ref _cells[GetIndex(x, y - 1, z)];
                    if (!below.IsSolid) continue;

                    below.IsWetSoil = true;

                    if (cell.WaterDepth == 1 && !HasDeepFluidNeighbor(x, y, z))
                    {
                        if (!cell.IsCapillaryFilm)
                        {
                            // First tick isolated: thin into a capillary puddle
                            cell.IsCapillaryFilm = true;
                        }
                        else if (IsPermeableSoil(below.MaterialId))
                        {
                            // Second tick on permeable soil: absorb completely into wet-earth soil state
                            cell.WaterDepth = 0;
                            cell.IsCapillaryFilm = false;
                        }
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool HasDeepFluidNeighbor(int x, int y, int z)
    {
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                int nx = x + dx;
                int nz = z + dz;
                if (InBounds(nx, y, nz) && _cells[GetIndex(nx, y, nz)].WaterDepth >= 2)
                {
                    return true;
                }
            }
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsPermeableSoil(ushort dfMaterialId) =>
        dfMaterialId == DfMaterialManifest.MatSoilDirt ||
        dfMaterialId == DfMaterialManifest.MatClay;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void TryEqualize(ref DfPressurizedFluidCell source, byte sourceSnapshotDepth, int sx, int sz, int tx, int ty, int tz)
    {
        if (!InBounds(tx, ty, tz)) return;
        int targetIdx = GetIndex(tx, ty, tz);
        ref var target = ref _cells[targetIdx];
        ref var targetSnapshot = ref _scratch[targetIdx];

        if (target.IsSolid || targetSnapshot.WaterDepth >= sourceSnapshotDepth || source.WaterDepth <= 1) return;

        int delta = sourceSnapshotDepth - targetSnapshot.WaterDepth;
        if (delta >= 2)
        {
            byte transfer = (byte)Math.Clamp(delta / 2, 1, source.WaterDepth - 1);
            source.WaterDepth -= transfer;
            target.WaterDepth = (byte)Math.Min(7, target.WaterDepth + transfer);

            // Calculate horizontal velocity component along lateral flow direction
            target.FlowVelocityX = (tx - sx) * 1.5f;
            target.FlowVelocityZ = (tz - sz) * 1.5f;
        }
    }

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
