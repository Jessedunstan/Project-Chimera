using System;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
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

    private readonly ContiguousBuffer<DfHydrologyCell> _cells;
    private readonly ContiguousBuffer<DfHydrologyCell> _scratch;

    // Lateral flow pass buffers: the depths at the start of the pass and the steep edge counts of each cell.
    private readonly byte[] _lateralDepth;
    private readonly byte[] _lateralLower;
    private readonly byte[] _lateralHigher;
    private const int MaxWaterDepth = 7; // a full cell
    private float _lateralPassCredit; // flow rate slider: lateral flow passes not run yet

    // Statistics / Monitoring
    public int TotalObsidianFormations { get; private set; }
    public int TotalSteamExplosions { get; private set; }
    public int TotalWaterTiles { get; private set; }
    public int TotalMagmaTiles { get; private set; }
    public int TotalMudTiles { get; private set; }
    public int TotalIceFormations { get; private set; }
    public int TotalSiphonTransfers { get; private set; }

    // Continuous Slider Modifiers
    public float PermeabilityMultiplier { get; set; } = 1.0f;
    public float FlowRateMultiplier { get; set; } = 1.0f;

    private UnifiedPotentialField? _unifiedField;
    private int _unifiedOffsetX;
    private int _unifiedOffsetY;
    private int _unifiedOffsetZ;

    public UnifiedPotentialField? AttachedUnifiedField => _unifiedField;

    public DfSubterraneanHydrologyEngine(int sizeX, int sizeY, int sizeZ)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        int total = sizeX * sizeY * sizeZ;
        _cells = new ContiguousBuffer<DfHydrologyCell>(total) { Count = total };
        _scratch = new ContiguousBuffer<DfHydrologyCell>(total) { Count = total };
        _lateralDepth = new byte[total];
        _lateralLower = new byte[total];
        _lateralHigher = new byte[total];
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
        _cells.AsReadOnlySpan().CopyTo(_scratch.AsSpan());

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

        // 7. Hydrostatic pressure head & U-Tube Siphon equalization across vertical z-levels
        StepHydrostaticPressure();

        // 8. Nether-Cap 10,000 Urist perpetual thermal chill & natural ice dam formation
        StepNetherCapFreezing();

        // 9. Mud silt deposition & stranded 1/7 thin-film absorption into wet earth
        StepMudDeposition(microTickIndex);

        // 10. Update global metrics
        UpdateMetrics();

        // 11. Route mud silt deposition, lateral head & fluid state through attached UnifiedPotentialField
        if (_unifiedField != null)
        {
            SyncToUnifiedField();
        }
    }

    /// <summary>
    /// Attaches an authoritative <see cref="UnifiedPotentialField"/> at world origin (0, 0, 0)
    /// and synchronizes subterranean water/magma, lateral head, and mud silt state (0B GC).
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) =>
        AttachUnifiedField(unifiedField, 0, 0, 0);

    /// <summary>
    /// Attaches an authoritative <see cref="UnifiedPotentialField"/> at the given world offset
    /// and synchronizes subterranean water/magma, lateral head, and mud silt state (0B GC).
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
    /// Synchronizes subterranean fluid depth, lateral piezometric head, mud silt deposition,
    /// steam pressure, and permeability onto the attached <see cref="UnifiedPotentialField"/> (0B GC).
    /// </summary>
    public int SyncToUnifiedField()
    {
        UnifiedPotentialField? field = _unifiedField;
        if (field == null) return 0;

        int synced = 0;
        const float waterDensity = 1000.0f;
        float effPerm = UnifiedCellState.DefaultPermeabilityM2 * MathF.Max(0.0f, PermeabilityMultiplier);

        for (int y = 0; y < SizeY; y++)
        {
            int wy = _unifiedOffsetY + y;
            for (int z = 0; z < SizeZ; z++)
            {
                int wz = _unifiedOffsetZ + z;
                for (int x = 0; x < SizeX; x++)
                {
                    ref readonly DfHydrologyCell cell = ref _cells[GetIndex(x, y, z)];
                    int wx = _unifiedOffsetX + x;

                    bool exists = field.TryGetCell(wx, wy, wz, out UnifiedCellState uCell);
                    bool isNetherCap = (cell.Flags & 0x08) != 0;
                    bool hasState = cell.IsSolid || cell.HasFluid || cell.IsDamp ||
                                    cell.MudSiltLevel > 0 || cell.SteamPressure > 0 ||
                                    cell.PressureHead > 0 || isNetherCap;
                    if (!exists && !hasState)
                    {
                        continue;
                    }

                    if (!exists)
                    {
                        uCell = UnifiedCellState.CreateDefault();
                    }

                    float waterMassKg = !cell.IsSolid && cell.WaterDepth > 0
                        ? (cell.WaterDepth / 7.0f) * waterDensity
                        : 0.0f;
                    float gaugeHeadM = !cell.IsSolid && (cell.WaterDepth > 0 || cell.PressureHead > 0)
                        ? (cell.PressureHead > y ? (cell.PressureHead - y) : 0.0f) + (cell.WaterDepth / 7.0f)
                        : 0.0f;

                    uCell.WaterMassKg = waterMassKg;
                    uCell.HydrostaticHeadMeters = gaugeHeadM;

                    float siltKg = cell.MudSiltLevel * 25.0f;
                    uCell.SiltMassKg = siltKg;
                    float totalMass = waterMassKg + siltKg;
                    uCell.SlurryPackingFraction = (!cell.IsSolid && totalMass > 1e-4f)
                        ? Math.Clamp(siltKg / (totalMass + 1e-4f), 0.0f, UnifiedCellState.MaxSlurryPackingFraction)
                        : 0.0f;
                    uCell.SteamMassKg = cell.SteamPressure * 0.5f;
                    uCell.PermeabilityM2 = cell.IsSolid ? 2.0e-7f : effPerm;
                    uCell.AccumulatedFluidFluxKg = 0.0f;

                    if (cell.IsDamp || cell.MudSiltLevel > 0)
                    {
                        uCell.SubstrateMoisture01 = 1.0f;
                    }

                    if (!cell.IsSolid && cell.MagmaDepth > 0)
                    {
                        uCell.TemperatureKelvin = 1450.0f;
                    }
                    else if (isNetherCap)
                    {
                        uCell.TemperatureKelvin = 273.15f;
                    }

                    ushort flags = (ushort)(uCell.Flags | (ushort)UnifiedCellFlags.Active);
                    if (cell.IsSolid) flags |= (ushort)UnifiedCellFlags.Solid;
                    else flags &= (ushort)~UnifiedCellFlags.Solid;

                    if (!cell.IsSolid && cell.HasFluid) flags |= (ushort)UnifiedCellFlags.Fluid;
                    else flags &= (ushort)~UnifiedCellFlags.Fluid;

                    if ((!cell.IsSolid && cell.WaterDepth >= 7) || cell.MudSiltLevel > 0 || cell.IsDamp)
                        flags |= (ushort)UnifiedCellFlags.Saturated;
                    else
                        flags &= (ushort)~UnifiedCellFlags.Saturated;

                    uCell.Flags = flags;
                    if (!cell.IsSolid && cell.MagmaDepth > 0)
                    {
                        uCell.MaterialIdRaw = (ushort)MaterialId.LiquidMagma;
                    }
                    else if (!cell.IsSolid && cell.WaterDepth > 0)
                    {
                        uCell.MaterialIdRaw = (ushort)MaterialId.LiquidWater;
                    }
                    else if (isNetherCap)
                    {
                        uCell.MaterialIdRaw = (ushort)MaterialId.SolidIce;
                    }

                    if (field.SetCell(wx, wy, wz, in uCell))
                    {
                        synced++;
                    }
                }
            }
        }

        return synced;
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

    private void StepMudDeposition(ulong microTickIndex)
    {
        int mudCount = 0;
        bool absorbThinFilms = microTickIndex > 0 && (microTickIndex % 45 == 0);
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];

                    // Absorb stranded 1/7 thin water films on solid floors into wet mud silt instead of leaving big blocks
                    if (absorbThinFilms && !cell.IsSolid && cell.WaterDepth == 1 && y > 0 && _cells[GetIndex(x, y - 1, z)].IsSolid)
                    {
                        bool hasAboveFluid = y + 1 < SizeY && !_cells[GetIndex(x, y + 1, z)].IsSolid && _cells[GetIndex(x, y + 1, z)].WaterDepth > 0;
                        if (!hasAboveFluid && IsStrandedThinFilm(x, y, z))
                        {
                            cell.WaterDepth = 0;
                            cell.IsDamp = true;
                        }
                    }

                    // If cell had water in previous step or was damp, and now has 0 water,
                    // and floor below (y-1) is solid, deposit mud silt on the floor
                    if ((_scratch[idx].WaterDepth > 0 || cell.IsDamp) && cell.WaterDepth == 0)
                    {
                        if (y > 0 && _cells[GetIndex(x, y - 1, z)].IsSolid)
                        {
                            cell.MudSiltLevel = (byte)MudSiltDepth.ArableSporeSoil;
                            _cells[GetIndex(x, y - 1, z)].MudSiltLevel = (byte)MudSiltDepth.ArableSporeSoil;
                            cell.IsDamp = false;

                            if (_unifiedField != null)
                            {
                                RouteMudSiltToUnifiedField(_unifiedField, x, y, z, cell.MudSiltLevel);
                                RouteMudSiltToUnifiedField(_unifiedField, x, y - 1, z, cell.MudSiltLevel);
                            }
                        }
                    }

                    if (cell.MudSiltLevel > 0) mudCount++;
                }
            }
        }
        TotalMudTiles = mudCount;
    }

    private bool IsStrandedThinFilm(int x, int y, int z)
    {
        for (int d = 0; d < 4; d++)
        {
            int nx = d == 0 ? x + 1 : d == 1 ? x - 1 : x;
            int nz = d == 2 ? z + 1 : d == 3 ? z - 1 : z;
            if (!InBounds(nx, y, nz)) continue;
            ref readonly var nb = ref _cells[GetIndex(nx, y, nz)];
            if (nb.Aquifer != DfAquiferType.None) return false;
            if (!nb.IsSolid && nb.WaterDepth > 1) return false;
        }
        return true;
    }

    private void RouteMudSiltToUnifiedField(UnifiedPotentialField field, int x, int y, int z, byte mudSiltLevel)
    {
        int wx = _unifiedOffsetX + x;
        int wy = _unifiedOffsetY + y;
        int wz = _unifiedOffsetZ + z;

        if (!field.TryGetCell(wx, wy, wz, out UnifiedCellState uCell))
        {
            uCell = UnifiedCellState.CreateDefault();
        }

        float targetSiltKg = mudSiltLevel * 25.0f;
        if (targetSiltKg > uCell.SiltMassKg)
        {
            uCell.NutrientCarbonMassKg += (targetSiltKg - uCell.SiltMassKg) * 0.02f;
            uCell.SiltMassKg = targetSiltKg;
        }

        uCell.SubstrateMoisture01 = 1.0f;
        uCell.Flags |= (ushort)(UnifiedCellFlags.Active | UnifiedCellFlags.Saturated);
        field.SetCell(wx, wy, wz, in uCell);
    }

    /// <summary>
    /// Synchronizes subterranean mud silt deposition levels (0..3) to floor voxels in <see cref="VoxelWorld"/>.
    /// Zero bit collision: writes mud silt levels into bits 6..7 of <see cref="VoxelCustomData"/>, strictly preserving
    /// bits 0..5 (residual micro-fissure plastic strain).
    /// </summary>
    public int SynchronizeMudSiltToVoxelWorld(VoxelWorld voxelWorld, int offsetX = 0, int offsetY = 0, int offsetZ = 0)
    {
        int syncedCount = 0;
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    ref readonly var cell = ref _cells[GetIndex(x, y, z)];
                    if (cell.MudSiltLevel > 0)
                    {
                        int floorY = (y > 0 && _cells[GetIndex(x, y - 1, z)].IsSolid) ? (y - 1) : y;
                        int wx = x + offsetX;
                        int wy = floorY + offsetY;
                        int wz = z + offsetZ;

                        Voxel floorVoxel = voxelWorld.GetVoxel(wx, wy, wz);
                        if (floorVoxel.IsSolid && floorVoxel.CustomData.MudSiltLevel < cell.MudSiltLevel)
                        {
                            if (UnifiedPotentialField.CommitVoxelConservative(
                                voxelWorld,
                                wx,
                                wy,
                                wz,
                                floorVoxel.WithMudSiltLevel(cell.MudSiltLevel),
                                _unifiedField,
                                _unifiedOffsetX - offsetX,
                                _unifiedOffsetY - offsetY,
                                _unifiedOffsetZ - offsetZ))
                            {
                                syncedCount++;
                            }
                        }
                    }
                }
            }
        }

        return syncedCount;
    }

    /// <summary>
    /// Deposits mud silt to an individual voxel cell, strictly preserving bits 0..5 (micro-fissure strain).
    /// </summary>
    public static Voxel DepositMudSilt(in Voxel voxel, byte mudSiltLevel)
    {
        return voxel.WithMudSiltLevel(mudSiltLevel);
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

    /// <summary>Most lateral flow passes in one step. A flow rate above 1 runs more passes, up to this bound.</summary>
    public const int MaxLateralFlowPasses = 3;

    /// <summary>
    /// Lateral flow. Each pass computes all transfers from the depths at the start of the pass, so the result does not
    /// depend on the loop order: a mirrored layout gives the mirrored result. A source with n lower neighbours gives each
    /// one d / (2n) (at least 1) of the depth difference d. A source never gives more than it has, and a target never
    /// gets above 7. The pass is kept only if it lowers the sum of the squared depths. If it does not, a careful pass runs
    /// instead: each transfer is strictly less than 2d / (s + t), where s and t are the counts of steep edges (difference
    /// 2 or more) at the two cells, and that bound always lowers the sum. So each pass that moves water lowers the sum,
    /// and the water always comes to rest. The flow rate slider sets the passes for each step: the rate adds to a
    /// pass credit, and each whole credit runs one pass (at most <see cref="MaxLateralFlowPasses"/> in a step). So 0.1x
    /// runs one pass in 10 steps, 1x one pass in each step, and 2.1x two passes in each step and a third in 10 steps.
    /// </summary>
    private void StepLateralEqualization()
    {
        _lateralPassCredit += Math.Clamp(FlowRateMultiplier, 0.1f, MaxLateralFlowPasses);
        int passes = Math.Min((int)_lateralPassCredit, MaxLateralFlowPasses);
        _lateralPassCredit -= passes;
        for (int pass = 0; pass < passes; pass++)
        {
            StepDownhillEdgeRunoff();
            if (!StepLateralFlowPass()) return; // at rest
        }
    }

    /// <summary>
    /// Allows even shallow 1/7 water films to flow off ledges and slopes into open air/drops
    /// instead of remaining stuck as isolated blocks on flat/diagonal local minima.
    /// </summary>
    private void StepDownhillEdgeRunoff()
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

                    // Try cardinal drops first
                    if (TryRunoffToEdge(ref cell, x + 1, y, z) ||
                        TryRunoffToEdge(ref cell, x - 1, y, z) ||
                        TryRunoffToEdge(ref cell, x, y, z + 1) ||
                        TryRunoffToEdge(ref cell, x, y, z - 1))
                    {
                        continue;
                    }

                    // Try diagonal slope drop when cardinal neighbors are solid/blocked or flat
                    if (cell.WaterDepth == 1)
                    {
                        _ = TryRunoffDiagonal(ref cell, x, y, z, x + 1, z + 1) ||
                            TryRunoffDiagonal(ref cell, x, y, z, x + 1, z - 1) ||
                            TryRunoffDiagonal(ref cell, x, y, z, x - 1, z + 1) ||
                            TryRunoffDiagonal(ref cell, x, y, z, x - 1, z - 1);
                    }
                }
            }
        }
    }

    private bool TryRunoffToEdge(ref DfHydrologyCell source, int tx, int ty, int tz)
    {
        if (!InBounds(tx, ty, tz) || !InBounds(tx, ty - 1, tz)) return false;
        ref var side = ref _cells[GetIndex(tx, ty, tz)];
        ref var belowSide = ref _cells[GetIndex(tx, ty - 1, tz)];
        if (side.IsSolid || side.WaterDepth >= source.WaterDepth) return false;
        if (belowSide.IsSolid || belowSide.WaterDepth >= 7) return false;

        source.WaterDepth--;
        side.WaterDepth++;
        side.IsDamp = true;
        return true;
    }

    private bool TryRunoffDiagonal(ref DfHydrologyCell source, int sx, int sy, int sz, int tx, int tz)
    {
        if (!InBounds(tx, sy, tz) || !InBounds(tx, sy - 1, tz)) return false;
        bool openPath = (InBounds(tx, sy, sz) && !_cells[GetIndex(tx, sy, sz)].IsSolid) ||
                        (InBounds(sx, sy, tz) && !_cells[GetIndex(sx, sy, tz)].IsSolid);
        if (!openPath) return false;

        ref var diag = ref _cells[GetIndex(tx, sy, tz)];
        ref var belowDiag = ref _cells[GetIndex(tx, sy - 1, tz)];
        if (diag.IsSolid || diag.WaterDepth >= source.WaterDepth) return false;
        if (belowDiag.IsSolid || belowDiag.WaterDepth >= 7) return false;

        source.WaterDepth--;
        diag.WaterDepth++;
        diag.IsDamp = true;
        return true;
    }

    /// <summary>One lateral flow pass. Returns false when no water moved.</summary>
    private bool StepLateralFlowPass()
    {
        // 1. The depths at the start of the pass, and the steep edges of each cell.
        for (int i = 0; i < _cells.Count; i++)
        {
            _lateralDepth[i] = _cells[i].IsSolid ? (byte)0 : _cells[i].WaterDepth;
        }
        bool anySteep = false;
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    int lower = 0, higher = 0;
                    if (!_cells[idx].IsSolid)
                    {
                        CountSteepEdge(idx, x + 1, y, z, ref lower, ref higher);
                        CountSteepEdge(idx, x - 1, y, z, ref lower, ref higher);
                        CountSteepEdge(idx, x, y, z + 1, ref lower, ref higher);
                        CountSteepEdge(idx, x, y, z - 1, ref lower, ref higher);
                    }
                    _lateralLower[idx] = (byte)lower;
                    _lateralHigher[idx] = (byte)higher;
                    anySteep |= lower > 0;
                }
            }
        }
        if (!anySteep) return false;

        // 2. The transfers, each from the start depths only. If the full pass does not lower the energy, undo it and
        //    run the careful pass.
        long energyBefore = LateralEnergy(useStartDepths: true);
        if (ApplyLateralTransfers(careful: false) && LateralEnergy(useStartDepths: false) < energyBefore) return true;
        for (int i = 0; i < _cells.Count; i++)
        {
            if (!_cells[i].IsSolid) _cells[i].WaterDepth = _lateralDepth[i];
        }
        return ApplyLateralTransfers(careful: true);
    }

    private long LateralEnergy(bool useStartDepths)
    {
        long energy = 0;
        for (int i = 0; i < _cells.Count; i++)
        {
            if (_cells[i].IsSolid) continue;
            int d = useStartDepths ? _lateralDepth[i] : _cells[i].WaterDepth;
            energy += d * d;
        }
        return energy;
    }

    private bool ApplyLateralTransfers(bool careful)
    {
        bool moved = false;
        for (int y = 0; y < SizeY; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    if (_lateralLower[idx] == 0) continue;
                    moved |= TryLateralTransfer(idx, x + 1, y, z, careful);
                    moved |= TryLateralTransfer(idx, x - 1, y, z, careful);
                    moved |= TryLateralTransfer(idx, x, y, z + 1, careful);
                    moved |= TryLateralTransfer(idx, x, y, z - 1, careful);
                }
            }
        }
        return moved;
    }

    private void CountSteepEdge(int idx, int nx, int ny, int nz, ref int lower, ref int higher)
    {
        if (!InBounds(nx, ny, nz)) return;
        int n = GetIndex(nx, ny, nz);
        if (_cells[n].IsSolid) return;
        int delta = _lateralDepth[idx] - _lateralDepth[n];
        if (delta >= 2) lower++;
        else if (delta <= -2) higher++;
    }

    private bool TryLateralTransfer(int source, int tx, int ty, int tz, bool careful)
    {
        if (!InBounds(tx, ty, tz)) return false;
        int target = GetIndex(tx, ty, tz);
        if (_cells[target].IsSolid) return false;
        int depthSource = _lateralDepth[source];
        int depthTarget = _lateralDepth[target];
        int delta = depthSource - depthTarget;
        if (delta < 2) return false;

        int transfer;
        if (careful)
        {
            int steepAtSource = _lateralLower[source] + _lateralHigher[source];
            int steepAtTarget = _lateralLower[target] + _lateralHigher[target];
            int energyBound = ((2 * delta) + steepAtSource + steepAtTarget - 1) / (steepAtSource + steepAtTarget) - 1; // ceil(2d / (s + t)) - 1
            transfer = Math.Min(delta / 2, energyBound);
        }
        else
        {
            transfer = Math.Max(1, delta / (2 * _lateralLower[source]));
        }
        transfer = Math.Min(transfer, depthSource / _lateralLower[source]);
        transfer = Math.Min(transfer, (MaxWaterDepth - depthTarget) / _lateralHigher[target]);
        if (transfer <= 0) return false;

        _cells[source].WaterDepth -= (byte)transfer;
        _cells[target].WaterDepth += (byte)transfer;
        return true;
    }

    private void StepHydrostaticPressure()
    {
        // 1. Calculate pressure heads from top to bottom
        for (int y = SizeY - 1; y >= 0; y--)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];
                    if (cell.IsSolid || cell.WaterDepth == 0)
                    {
                        cell.PressureHead = 0;
                        cell.IsPressurized = false;
                        continue;
                    }

                    // If cell above has fluid and is full, inherit its pressure head
                    if (y + 1 < SizeY)
                    {
                        ref readonly var above = ref _cells[GetIndex(x, y + 1, z)];
                        if (!above.IsSolid && above.WaterDepth == 7)
                        {
                            cell.PressureHead = above.PressureHead > 0 ? above.PressureHead : (byte)Math.Clamp(y + 1, 0, 255);
                            cell.IsPressurized = true;
                            continue;
                        }
                    }

                    // Otherwise, the pressure head is its own elevation
                    cell.PressureHead = (byte)Math.Clamp(y, 0, 255);
                    cell.IsPressurized = false;
                }
            }
        }

        // 2. Horizontal pressure propagation through contiguous full fluid ducts (Pascal's Law)
        for (int iter = 0; iter < 4; iter++)
        {
            for (int y = 0; y < SizeY; y++)
            {
                for (int z = 0; z < SizeZ; z++)
                {
                    for (int x = 0; x < SizeX; x++)
                    {
                        int idx = GetIndex(x, y, z);
                        ref var cell = ref _cells[idx];
                        if (cell.IsSolid || cell.WaterDepth < 7) continue;

                        byte maxHead = cell.PressureHead;
                        maxHead = Math.Max(maxHead, GetNeighborHead(x + 1, y, z));
                        maxHead = Math.Max(maxHead, GetNeighborHead(x - 1, y, z));
                        maxHead = Math.Max(maxHead, GetNeighborHead(x, y, z + 1));
                        maxHead = Math.Max(maxHead, GetNeighborHead(x, y, z - 1));

                        if (maxHead > cell.PressureHead)
                        {
                            cell.PressureHead = maxHead;
                            cell.IsPressurized = true;
                        }
                    }
                }
            }
        }

        // 3. U-Tube Siphon equalization: pressurized water pushes upward into lower-head outlets
        for (int y = 0; y < SizeY - 1; y++)
        {
            for (int z = 0; z < SizeZ; z++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref var cell = ref _cells[idx];
                    if (cell.IsSolid || cell.WaterDepth == 0 || cell.PressureHead <= y + 1) continue;

                    // Check if adjacent cells can push upward into a rising pipe/channel
                    TrySiphonUpward(ref cell, x, y, z);
                    TrySiphonUpward(ref cell, x + 1, y, z);
                    TrySiphonUpward(ref cell, x - 1, y, z);
                    TrySiphonUpward(ref cell, x, y, z + 1);
                    TrySiphonUpward(ref cell, x, y, z - 1);
                }
            }
        }
    }

    private byte GetNeighborHead(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return 0;
        ref readonly var cell = ref _cells[GetIndex(x, y, z)];
        return (!cell.IsSolid && cell.WaterDepth == 7) ? cell.PressureHead : (byte)0;
    }

    private void TrySiphonUpward(ref DfHydrologyCell source, int targetX, int targetY, int targetZ)
    {
        if (!InBounds(targetX, targetY + 1, targetZ)) return;
        int targetAboveIdx = GetIndex(targetX, targetY + 1, targetZ);
        ref var targetAbove = ref _cells[targetAboveIdx];

        // If target cell above is not solid and has room for fluid, and source pressure head exceeds target elevation
        if (!targetAbove.IsSolid && targetAbove.WaterDepth < 7 && source.PressureHead > targetY + 1 && source.WaterDepth > 1)
        {
            byte transfer = (byte)Math.Min((int)source.WaterDepth - 1, 7 - targetAbove.WaterDepth);
            if (transfer > 0)
            {
                source.WaterDepth -= transfer;
                targetAbove.WaterDepth += transfer;
                targetAbove.PressureHead = source.PressureHead;
                targetAbove.IsPressurized = true;
                TotalSiphonTransfers++;
            }
        }
    }

    private void StepNetherCapFreezing()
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

                    // If adjacent to a Nether-Cap chilled cell, water freezes into solid ice dam!
                    if (CheckAdjacentNetherCap(x + 1, y, z) ||
                        CheckAdjacentNetherCap(x - 1, y, z) ||
                        CheckAdjacentNetherCap(x, y + 1, z) ||
                        CheckAdjacentNetherCap(x, y - 1, z) ||
                        CheckAdjacentNetherCap(x, y, z + 1) ||
                        CheckAdjacentNetherCap(x, y, z - 1))
                    {
                        cell.IsSolid = true;
                        cell.WaterDepth = 0;
                        cell.PressureHead = 0;
                        TotalIceFormations++;
                    }
                }
            }
        }
    }

    private bool CheckAdjacentNetherCap(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return false;
        ref readonly var neighbor = ref _cells[GetIndex(x, y, z)];
        return (neighbor.Flags & 0x08) != 0;
    }

    /// <summary>
    /// Configures a solid cell as a Nether-Cap spore tree trunk exhibiting perpetual 10,000 Urist thermal chill (0 C).
    /// </summary>
    public void SetNetherCapChilled(int x, int y, int z, bool isNetherCap)
    {
        if (!InBounds(x, y, z)) return;
        ref var cell = ref _cells[GetIndex(x, y, z)];
        cell.IsSolid = true;
        if (isNetherCap)
        {
            cell.Flags |= 0x08;
        }
        else
        {
            cell.Flags &= unchecked((byte)~0x08);
        }
    }

    /// <summary>
    /// Executes an Archimedes screw pump cycle, lifting fluid from intake to output cistern by +1 z-level.
    /// </summary>
    public bool StepArchimedesScrewPump(int inX, int inY, int inZ, int outX, int outY, int outZ, byte maxTransfer = 7)
    {
        if (!InBounds(inX, inY, inZ) || !InBounds(outX, outY, outZ)) return false;

        ref var source = ref _cells[GetIndex(inX, inY, inZ)];
        ref var dest = ref _cells[GetIndex(outX, outY, outZ)];

        if (source.IsSolid || dest.IsSolid || source.WaterDepth == 0 || dest.WaterDepth >= 7) return false;

        byte transfer = (byte)Math.Min(Math.Min(source.WaterDepth, (byte)(7 - dest.WaterDepth)), maxTransfer);
        if (transfer > 0)
        {
            source.WaterDepth -= transfer;
            dest.WaterDepth += transfer;
            return true;
        }

        return false;
    }

    private void UpdateMetrics()
    {
        int water = 0;
        int magma = 0;

        for (int i = 0; i < _cells.Count; i++)
        {
            if (_cells[i].WaterDepth > 0) water++;
            if (_cells[i].MagmaDepth > 0) magma++;
        }

        TotalWaterTiles = water;
        TotalMagmaTiles = magma;
    }
}

