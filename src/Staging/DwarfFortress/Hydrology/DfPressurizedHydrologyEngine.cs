using System;
using System.Numerics;
using Chimera.Staging.DwarfFortress.Materials;

namespace Chimera.Staging.DwarfFortress.Hydrology;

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
    public int TotalWaterVolume { get; private set; }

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

    public int GetIndex(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

    public bool InBounds(int x, int y, int z) =>
        x >= 0 && x < SizeX && y >= 0 && y < SizeY && z >= 0 && z < SizeZ;

    public ref DfPressurizedFluidCell GetCell(int x, int y, int z) =>
        ref _cells[GetIndex(x, y, z)];

    public void SetSolid(int x, int y, int z, ushort materialId)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell.IsSolid = true;
        cell.IsBreached = false;
        cell.MaterialId = materialId;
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
        cell.WaterDepth = 0;
        cell.PressureHeadKPa = 0;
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

        // 7. Lateral equalization for unconfined open water
        StepLateralEqualization();

        // 8. Update telemetry
        UpdateMetrics();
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
        int maxPasses = SizeX + SizeY + SizeZ;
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
                        if (cell.IsSolid || cell.WaterDepth < 7) continue;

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

    private bool PropagatePressureToFullNeighbor(ref DfPressurizedFluidCell cell, int nx, int ny, int nz)
    {
        if (!InBounds(nx, ny, nz)) return false;
        ref var neighbor = ref _cells[GetIndex(nx, ny, nz)];
        if (!neighbor.IsSolid && neighbor.WaterDepth >= 7)
        {
            if (cell.PressureHeadKPa > neighbor.PressureHeadKPa)
            {
                neighbor.PressureHeadKPa = cell.PressureHeadKPa;
                return true;
            }
            if (neighbor.PressureHeadKPa > cell.PressureHeadKPa)
            {
                cell.PressureHeadKPa = neighbor.PressureHeadKPa;
                return true;
            }
        }
        return false;
    }

    private void StepPressurizedUpwardAndJetFlow()
    {
        // U-Tube Upward Flow: High pressure forces fluid upward into lower-pressure open cells
        for (int y = 0; y < SizeY - 1; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int currentIdx = GetIndex(x, y, z);
                    int aboveIdx = GetIndex(x, y + 1, z);

                    ref var curr = ref _cells[currentIdx];
                    ref var above = ref _cells[aboveIdx];

                    if (curr.IsSolid || above.IsSolid || curr.WaterDepth == 0) continue;

                    // If current cell is pressurized (head > 1 voxel height equivalent ~ 9.81 kPa)
                    // and cell above is not completely full, fluid surges upward!
                    float minUpwardPressureThreshold = (FluidDensityKgM3 * GravityMs2 * 1.0f) / 1000.0f; // ~9.81 kPa
                    if (curr.PressureHeadKPa > minUpwardPressureThreshold && above.WaterDepth < 7)
                    {
                        byte transfer = (byte)Math.Min((int)curr.WaterDepth, 7 - above.WaterDepth);
                        curr.WaterDepth -= transfer;
                        above.WaterDepth += transfer;

                        // Torricelli jet velocity upwards: V = sqrt(2 * DeltaP / rho)
                        float deltaPPa = (curr.PressureHeadKPa - minUpwardPressureThreshold) * 1000.0f;
                        float jetVelocity = MathF.Sqrt(2.0f * MathF.Max(0f, deltaPPa) / FluidDensityKgM3);
                        above.FlowVelocityY = MathF.Min(25.0f, jetVelocity);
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

                    // Compare against Material Shear Yield strength
                    var tensor = DfMaterialManifest.Get(cell.MaterialId);
                    float shearYield = tensor.ShearYield;

                    // If shear stress exceeds shear yield -> CATASTROPHIC DAM BLOWOUT!
                    if (maxAdjacentPressure > shearYield && shearYield > 0f)
                    {
                        cell.IsSolid = false;
                        cell.IsBreached = true;
                        cell.MaterialId = DfMaterialManifest.MatNone;
                        TotalWallBlowouts++;

                        // Burst velocity into breached cell
                        float burstVelocity = MathF.Sqrt(2.0f * (maxAdjacentPressure * 1000.0f) / FluidDensityKgM3);
                        Vector3 burst = flowOutVector * MathF.Min(20.0f, burstVelocity);
                        cell.FlowVelocityX = burst.X;
                        cell.FlowVelocityY = burst.Y;
                        cell.FlowVelocityZ = burst.Z;

                        // Immediate fluid inrush
                        cell.WaterDepth = 7;
                    }
                }
            }
        }
    }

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
                    if (cell.IsSolid || cell.WaterDepth <= 1) continue;

                    TryEqualize(ref cell, scratchCell.WaterDepth, x + 1, y, z);
                    TryEqualize(ref cell, scratchCell.WaterDepth, x - 1, y, z);
                    TryEqualize(ref cell, scratchCell.WaterDepth, x, y, z + 1);
                    TryEqualize(ref cell, scratchCell.WaterDepth, x, y, z - 1);
                }
            }
        }
    }

    private void TryEqualize(ref DfPressurizedFluidCell source, byte sourceSnapshotDepth, int tx, int ty, int tz)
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

            // Calculate horizontal velocity component
            float vx = (tx - (int)(sourceSnapshotDepth % 1)) * 1.5f;
            float vz = (tz - (int)(sourceSnapshotDepth % 1)) * 1.5f;
            target.FlowVelocityX = vx;
            target.FlowVelocityZ = vz;
        }
    }

    private void UpdateMetrics()
    {
        int vol = 0;
        for (int i = 0; i < _cells.Length; i++)
        {
            if (!_cells[i].IsSolid)
            {
                vol += _cells[i].WaterDepth;
            }
        }
        TotalWaterVolume = vol;
    }
}
