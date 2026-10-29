using System;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Hydrology;

/// <summary>
/// Deterministic 3D subterranean hydrology and aquifer simulation engine based on Dwarf Fortress mechanics.
/// Simulates discrete fluid levels (0-7), light/heavy aquifers, hydrostatic pressure propagation,
/// and hydrothermal obsidianization (water + magma). Zero steady-state GC allocations.
/// </summary>
public sealed class DfSubterraneanHydrologyEngine
{
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }

    private readonly DfHydrologyCell[] _cells;
    private readonly DfHydrologyCell[] _scratch;

    // Statistics / Monitoring
    public int TotalObsidianFormations { get; private set; }
    public int TotalSteamExplosions { get; private set; }
    public int TotalWaterTiles { get; private set; }
    public int TotalMagmaTiles { get; private set; }
    public int TotalMudTiles { get; private set; }

    // Continuous Slider Modifiers
    public float PermeabilityMultiplier { get; set; } = 1.0f;
    public float FlowRateMultiplier { get; set; } = 1.0f;

    public DfSubterraneanHydrologyEngine(int sizeX, int sizeY, int sizeZ)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        int total = sizeX * sizeY * sizeZ;
        _cells = new DfHydrologyCell[total];
        _scratch = new DfHydrologyCell[total];
    }

    public int GetIndex(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

    public bool InBounds(int x, int y, int z) =>
        x >= 0 && x < SizeX && y >= 0 && y < SizeY && z >= 0 && z < SizeZ;

    public ref DfHydrologyCell GetCell(int x, int y, int z)
    {
        return ref _cells[GetIndex(x, y, z)];
    }

    public void SetSolid(int x, int y, int z, bool isSolid)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell.IsSolid = isSolid;
        if (isSolid)
        {
            cell.WaterDepth = 0;
            cell.MagmaDepth = 0;
            cell.PressureHead = 0;
        }
    }

    public void SetAquifer(int x, int y, int z, DfAquiferType aquifer)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell.Aquifer = aquifer;
        cell.IsSolid = true;
    }

    public void AddWater(int x, int y, int z, byte depth)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        if (!cell.IsSolid)
        {
            cell.WaterDepth = (byte)Math.Clamp(cell.WaterDepth + depth, 0, 7);
            if (cell.WaterDepth > 0) cell.IsDamp = true;
        }
    }

    public void AddMagma(int x, int y, int z, byte depth)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        if (!cell.IsSolid)
        {
            cell.MagmaDepth = (byte)Math.Clamp(cell.MagmaDepth + depth, 0, 7);
        }
    }

    /// <summary>
    /// Discrete tick step for fluid physics at 60 Hz microTicks.
    /// Hot loop: zero heap allocations.
    /// </summary>
    public void Step(ulong microTickIndex)
    {
        // 1. Copy current cells to scratch buffer
        Array.Copy(_cells, _scratch, _cells.Length);

        // 2. Aquifer seepage step (every 10 ticks for heavy, every 60 ticks for light)
        StepAquifers(microTickIndex);

        // 3. Gravity flow (falling fluids) from bottom to top
        StepGravity();

        // 4. Hydro-thermal interaction (Water + Magma -> Obsidian)
        StepHydrothermalReactions();

        // 5. Steam pressure expansion
        StepSteamExpansion();

        // 6. Lateral flow equalization
        StepLateralEqualization();

        // 7. Mud silt deposition (water drained/receded)
        StepMudDeposition();

        // 8. Update global metrics
        UpdateMetrics();
    }

    private void StepAquifers(ulong tick)
    {
        if (PermeabilityMultiplier <= 0.001f) return;

        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];

                    if (cell.Aquifer == DfAquiferType.None) continue;

                    // Light aquifer: emits every 60 ticks; Heavy aquifer: emits every 6 ticks (scaled by PermeabilityMultiplier)
                    int baseInterval = cell.Aquifer == DfAquiferType.Heavy ? 6 : 60;
                    int interval = (int)Math.Max(1, baseInterval / Math.Max(0.1f, PermeabilityMultiplier));
                    if (tick % (ulong)interval != 0) continue;

                    // Seep into any adjacent non-solid empty cells
                    TrySeepTo(x + 1, y, z);
                    TrySeepTo(x - 1, y, z);
                    TrySeepTo(x, y - 1, z);
                    TrySeepTo(x, y, z + 1);
                    TrySeepTo(x, y, z - 1);
                }
            }
        }
    }

    private void TrySeepTo(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return;
        int targetIdx = GetIndex(x, y, z);
        ref var target = ref _cells[targetIdx];
        if (!target.IsSolid && target.WaterDepth < 7)
        {
            target.WaterDepth = (byte)Math.Min(7, target.WaterDepth + 1);
            target.IsDamp = true;
        }
    }

    private void StepGravity()
    {
        // Process from y = 1 upwards to y = SizeY - 1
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

                    // Water falling down
                    if (curr.WaterDepth > 0 && below.WaterDepth < 7)
                    {
                        byte transfer = (byte)Math.Min(curr.WaterDepth, 7 - below.WaterDepth);
                        curr.WaterDepth -= transfer;
                        below.WaterDepth += transfer;
                    }

                    // Magma falling down
                    if (curr.MagmaDepth > 0 && below.MagmaDepth < 7)
                    {
                        byte transfer = (byte)Math.Min(curr.MagmaDepth, 7 - below.MagmaDepth);
                        curr.MagmaDepth -= transfer;
                        below.MagmaDepth += transfer;
                    }
                }
            }
        }
    }

    private void StepHydrothermalReactions()
    {
        // Check for cells where water and magma meet or are directly adjacent
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];

                    // Direct co-existence
                    if (cell.WaterDepth > 0 && cell.MagmaDepth > 0)
                    {
                        // Transform into solid Obsidian
                        cell.IsSolid = true;
                        cell.WaterDepth = 0;
                        cell.MagmaDepth = 0;
                        cell.PressureHead = 0;
                        cell.SteamPressure = 255;
                        TotalObsidianFormations++;
                        TotalSteamExplosions++;
                        continue;
                    }

                    // Adjacent contact (Water touches Magma)
                    if (cell.WaterDepth > 0)
                    {
                        if (CheckAdjacentMagma(x + 1, y, z) ||
                            CheckAdjacentMagma(x - 1, y, z) ||
                            CheckAdjacentMagma(x, y + 1, z) ||
                            CheckAdjacentMagma(x, y - 1, z) ||
                            CheckAdjacentMagma(x, y, z + 1) ||
                            CheckAdjacentMagma(x, y, z - 1))
                        {
                            // Convert this contact surface to Obsidian
                            cell.IsSolid = true;
                            cell.WaterDepth = 0;
                            cell.SteamPressure = 255;
                            TotalObsidianFormations++;
                            TotalSteamExplosions++;
                        }
                    }
                }
            }
        }
    }

    private void StepSteamExpansion()
    {
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var source = ref _scratch[idx];
                    if (source.SteamPressure == 0) continue;

                    // Strictly conservative dissipation: 50% retained, up to 10% distributed to each of 5 neighbors (total <= 100%)
                    byte distributed = (byte)(source.SteamPressure * 0.10f);
                    ref var active = ref _cells[idx];
                    active.SteamPressure = (byte)(source.SteamPressure * 0.50f);

                    if (distributed > 0)
                    {
                        SpreadSteam(x + 1, y, z, distributed);
                        SpreadSteam(x - 1, y, z, distributed);
                        SpreadSteam(x, y + 1, z, distributed);
                        SpreadSteam(x, y, z + 1, distributed);
                        SpreadSteam(x, y, z - 1, distributed);
                    }
                }
            }
        }
    }

    private void SpreadSteam(int x, int y, int z, byte pressure)
    {
        if (!InBounds(x, y, z)) return;
        ref var target = ref _cells[GetIndex(x, y, z)];
        if (!target.IsSolid)
        {
            target.SteamPressure = (byte)Math.Clamp(target.SteamPressure + pressure, 0, 255);
        }
    }

    private void StepMudDeposition()
    {
        int mudCount = 0;
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];

                    // If cell had water in previous step or was damp, and now has 0 water,
                    // and floor below (y-1) is solid, deposit mud silt on the floor
                    if ((_scratch[idx].WaterDepth > 0 || cell.IsDamp) && cell.WaterDepth == 0)
                    {
                        if (y > 0 && _cells[GetIndex(x, y - 1, z)].IsSolid)
                        {
                            cell.MudSiltLevel = (byte)Math.Min(3, cell.MudSiltLevel + 1);
                            cell.IsDamp = false;
                        }
                    }

                    if (cell.MudSiltLevel > 0) mudCount++;
                }
            }
        }
        TotalMudTiles = mudCount;
    }

    private bool CheckAdjacentMagma(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return false;
        ref var neighbor = ref _cells[GetIndex(x, y, z)];
        if (neighbor.MagmaDepth > 0)
        {
            neighbor.MagmaDepth = (byte)Math.Max(0, neighbor.MagmaDepth - 1);
            return true;
        }
        return false;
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

                    // Lateral flow to adjacent cells using double-buffered scratch values
                    TryLateralEqualizeWater(ref cell, scratchCell.WaterDepth, x + 1, y, z);
                    TryLateralEqualizeWater(ref cell, scratchCell.WaterDepth, x - 1, y, z);
                    TryLateralEqualizeWater(ref cell, scratchCell.WaterDepth, x, y, z + 1);
                    TryLateralEqualizeWater(ref cell, scratchCell.WaterDepth, x, y, z - 1);
                }
            }
        }
    }

    private void TryLateralEqualizeWater(ref DfHydrologyCell source, byte sourceSnapshotDepth, int targetX, int targetY, int targetZ)
    {
        if (!InBounds(targetX, targetY, targetZ)) return;
        int targetIdx = GetIndex(targetX, targetY, targetZ);
        ref var target = ref _cells[targetIdx];
        ref var targetSnapshot = ref _scratch[targetIdx];

        if (target.IsSolid || targetSnapshot.WaterDepth >= sourceSnapshotDepth || source.WaterDepth <= 1) return;

        int delta = sourceSnapshotDepth - targetSnapshot.WaterDepth;
        if (delta >= 2)
        {
            float rate = Math.Clamp(FlowRateMultiplier, 0.1f, 2.0f);
            byte transfer = (byte)Math.Clamp((int)MathF.Round((delta / 2.0f) * rate), 1, source.WaterDepth - 1);
            source.WaterDepth -= transfer;
            target.WaterDepth = (byte)Math.Min(7, target.WaterDepth + transfer);
        }
    }

    private void UpdateMetrics()
    {
        int water = 0;
        int magma = 0;

        for (int i = 0; i < _cells.Length; i++)
        {
            if (_cells[i].WaterDepth > 0) water++;
            if (_cells[i].MagmaDepth > 0) magma++;
        }

        TotalWaterTiles = water;
        TotalMagmaTiles = magma;
    }
}

