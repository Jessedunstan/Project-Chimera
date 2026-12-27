using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Pure C# 60Hz 3D pressurized hydrology simulator for Hollow Earth radial gravity.
/// Reuses <see cref="DfPressurizedFluidCell"/> (0-7 WaterDepth, 0-3 MudSilt, PressureHeadKPa,
/// IsConfined, FlowVelocityX/Y/Z) over a preallocated bounded 3D grid covering the carved hollow sphere.
/// Ranks all 6 cardinal neighbors per cell by <c>dot(neighborDir, gDir)</c> where
/// <c>gDir = normalize(cellWorldPos - sphereCenter)</c>, so fluid falls radially outward (<c>dot &gt; 0</c>),
/// spreads tangentially (<c>|dot| ~ 0</c>), and rises radially inward (<c>dot &lt; 0</c>) only under
/// confined hydrostatic pressure. Zero <c>-Y</c> hardcoded gravity; 0-byte steady-state GC allocation.
/// </summary>
public sealed class RadialFluidSimulator
{
    public const int DefaultMaxActiveCellsPerTick = 512;
    private const float OutwardFallDotMin = 0.15f;
    private const float TangentialDotMax = 0.40f;
    private const float InwardDotMax = -0.25f;
    private const float FixedDt = 1.0f / 60.0f;

    // 6 cardinal direction unit vectors matching DirX/Y/Z tables.
    private static readonly int[] DirX = { 1, -1, 0, 0, 0, 0 };
    private static readonly int[] DirY = { 0, 0, 1, -1, 0, 0 };
    private static readonly int[] DirZ = { 0, 0, 0, 0, 1, -1 };

    public Vector3 SphereCenter { get; }
    public float GravitySign { get; }
    public int OriginX { get; }
    public int OriginY { get; }
    public int OriginZ { get; }
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }
    public int TotalCellCount { get; }

    public float FluidDensityKgM3 { get; set; } = 1000.0f;
    public float GravityMs2 { get; set; } = 9.81f;
    public float ErosionVelocityThreshold { get; set; } = 2.0f;
    public float DepositionVelocityThreshold { get; set; } = 0.5f;
    public bool EnableWallBlowouts { get; set; } = true;
    public int MaxActiveCellsPerTick { get; set; } = DefaultMaxActiveCellsPerTick;

    public int TotalWallBlowouts { get; private set; }
    public int TotalSiltScoured { get; private set; }
    public int TotalSiltDeposited { get; private set; }
    public float MaxPressureHeadObserved { get; private set; }
    public int ActiveCellCount => _activeCount;
    public int LastTickProcessedCells { get; private set; }

    private readonly DfPressurizedFluidCell[] _cells;
    private readonly DfPressurizedFluidCell[] _scratch;
    private readonly Vector3[] _gDirs;
    private readonly float[] _radii;
    private readonly int[] _activeIndices;
    private readonly int[] _stepBatch;
    private readonly byte[] _activeFlags;
    private readonly DfHydrologyBreachEvent[] _breachBuffer = new DfHydrologyBreachEvent[64];

    private int _activeCount;
    private int _activeRingCursor;
    private int _breachCount;

    public int TotalWaterVolume
    {
        get
        {
            int vol = 0;
            for (int i = 0; i < _activeCount; i++)
            {
                int idx = _activeIndices[i];
                if (!_cells[idx].IsSolid)
                {
                    vol += _cells[idx].WaterDepth;
                }
            }
            return vol;
        }
    }

    /// <summary>
    /// Creates a simulator covering the bounding box of <paramref name="config"/> plus <paramref name="padding"/> voxels.
    /// </summary>
    public RadialFluidSimulator(in HollowSphereConfig config, int padding = 2)
        : this(
            config.SphereCenter,
            (int)MathF.Floor(config.SphereCenter.X - config.OuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Y - config.OuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Z - config.OuterRadius - padding),
            ComputeAxisSpan(config.SphereCenter.X, config.OuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Y, config.OuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Z, config.OuterRadius, padding),
            gravitySign: 1.0f)
    {
    }

    /// <summary>
    /// Creates a simulator covering the bounding box of a spherical portal planetoid <paramref name="config"/>
    /// with inward <see cref="PlanetoidConfig.GravitySign"/> (<c>-1.0f</c>).
    /// </summary>
    public RadialFluidSimulator(in PlanetoidConfig config, int padding = 2)
        : this(
            config.SphereCenter,
            (int)MathF.Floor(config.SphereCenter.X - config.EffectiveOuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Y - config.EffectiveOuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Z - config.EffectiveOuterRadius - padding),
            ComputeAxisSpan(config.SphereCenter.X, config.EffectiveOuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Y, config.EffectiveOuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Z, config.EffectiveOuterRadius, padding),
            gravitySign: config.GravitySign)
    {
    }

    /// <summary>
    /// Creates a simulator over an explicit world-space bounded 3D grid with configurable <paramref name="gravitySign"/>
    /// (<c>+1.0f</c> outward for Hollow Earth, <c>-1.0f</c> inward toward core for Spherical Portal Planets).
    /// </summary>
    public RadialFluidSimulator(
        Vector3 sphereCenter,
        int originX,
        int originY,
        int originZ,
        int sizeX,
        int sizeY,
        int sizeZ,
        float gravitySign = 1.0f)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeX), "Grid dimensions must be strictly positive.");
        }

        SphereCenter = sphereCenter;
        GravitySign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
        OriginX = originX;
        OriginY = originY;
        OriginZ = originZ;
        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        long totalLong = (long)sizeX * sizeY * sizeZ;
        if (totalLong <= 0 || totalLong > int.MaxValue / 2)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeX), "Grid cell count exceeds supported array capacity.");
        }

        TotalCellCount = (int)totalLong;
        _cells = new DfPressurizedFluidCell[TotalCellCount];
        _scratch = new DfPressurizedFluidCell[TotalCellCount];
        _gDirs = new Vector3[TotalCellCount];
        _radii = new float[TotalCellCount];
        _activeIndices = new int[TotalCellCount];
        _stepBatch = new int[Math.Min(TotalCellCount, 4096)];
        _activeFlags = new byte[TotalCellCount];

        PrecomputeRadialGeometry();
    }

    private static int ComputeAxisSpan(float centerAxis, float outerRadius, int padding)
    {
        int min = (int)MathF.Floor(centerAxis - outerRadius - padding);
        int max = (int)MathF.Ceiling(centerAxis + outerRadius + padding);
        return Math.Max(1, max - min + 1);
    }

    private void PrecomputeRadialGeometry()
    {
        for (int ly = 0; ly < SizeY; ly++)
        {
            float wy = OriginY + ly + 0.5f;
            int yBase = ly * SizeZ;
            for (int lz = 0; lz < SizeZ; lz++)
            {
                float wz = OriginZ + lz + 0.5f;
                int rowBase = (yBase + lz) * SizeX;
                for (int lx = 0; lx < SizeX; lx++)
                {
                    float wx = OriginX + lx + 0.5f;
                    Vector3 cellWorldPos = new(wx, wy, wz);
                    Vector3 offset = cellWorldPos - SphereCenter;
                    float lenSq = offset.LengthSquared();
                    float radius = lenSq > 1e-8f ? MathF.Sqrt(lenSq) : 0.0f;
                    Vector3 gDir = (radius > 1e-4f ? offset / radius : Vector3.UnitX) * GravitySign;

                    int idx = rowBase + lx;
                    _gDirs[idx] = gDir;
                    _radii[idx] = radius;
                }
            }
        }
    }

    /// <summary>
    /// Computes radial gravity direction <c>gravitySign * normalize(cellWorldPos - sphereCenter)</c>.
    /// Uses a neutral <c>+X/-X</c> fallback strictly at the sphere center singularity (zero <c>+Y/-Y</c> bias).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeRadialGravityDirection(
        Vector3 cellWorldPos,
        Vector3 sphereCenter,
        float gravitySign = 1.0f)
    {
        float sign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
        Vector3 offset = cellWorldPos - sphereCenter;
        float lenSq = offset.LengthSquared();
        return (lenSq > 1e-8f ? offset / MathF.Sqrt(lenSq) : Vector3.UnitX) * sign;
    }

    /// <summary>
    /// Ranks the 6 cardinal neighbors (0:+X, 1:-X, 2:+Y, 3:-Y, 4:+Z, 5:-Z) in descending order
    /// of <c>dot(neighborDir, gDir)</c> using a 6-element stack sort (0 bytes allocated).
    /// </summary>
    public static void RankCardinalNeighbors(
        Vector3 gDir,
        Span<int> rankedDirs,
        Span<float> rankedDots,
        int tieRotation = 0)
    {
        rankedDirs[0] = 0; rankedDots[0] = gDir.X;
        rankedDirs[1] = 1; rankedDots[1] = -gDir.X;
        rankedDirs[2] = 2; rankedDots[2] = gDir.Y;
        rankedDirs[3] = 3; rankedDots[3] = -gDir.Y;
        rankedDirs[4] = 4; rankedDots[4] = gDir.Z;
        rankedDirs[5] = 5; rankedDots[5] = -gDir.Z;

        // Deterministic insertion sort by dot descending; rotate tie-breaking cleanly on equal dots.
        for (int i = 1; i < 6; i++)
        {
            int keyDir = rankedDirs[i];
            float keyDot = rankedDots[i];
            int keyTie = (keyDir + tieRotation) % 6;
            if (keyTie < 0) keyTie += 6;

            int j = i - 1;
            while (j >= 0)
            {
                float jDot = rankedDots[j];
                bool swap = keyDot > jDot + 1e-5f;
                if (!swap && MathF.Abs(keyDot - jDot) <= 1e-5f)
                {
                    int jTie = (rankedDirs[j] + tieRotation) % 6;
                    if (jTie < 0) jTie += 6;
                    swap = keyTie < jTie;
                }

                if (!swap)
                {
                    break;
                }

                rankedDirs[j + 1] = rankedDirs[j];
                rankedDots[j + 1] = rankedDots[j];
                j--;
            }

            rankedDirs[j + 1] = keyDir;
            rankedDots[j + 1] = keyDot;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int worldX, int worldY, int worldZ)
    {
        int lx = worldX - OriginX;
        int ly = worldY - OriginY;
        int lz = worldZ - OriginZ;
        return (uint)lx < (uint)SizeX && (uint)ly < (uint)SizeY && (uint)lz < (uint)SizeZ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int worldX, int worldY, int worldZ)
    {
        int lx = worldX - OriginX;
        int ly = worldY - OriginY;
        int lz = worldZ - OriginZ;
        return (ly * SizeZ + lz) * SizeX + lx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetLocalIndex(int lx, int ly, int lz) => (ly * SizeZ + lz) * SizeX + lx;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DecodeLocalCoords(int idx, out int lx, out int ly, out int lz)
    {
        int plane = SizeX * SizeZ;
        ly = idx / plane;
        int rem = idx - (ly * plane);
        lz = rem / SizeX;
        lx = rem - (lz * SizeX);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 GetGravityDirection(int worldX, int worldY, int worldZ)
    {
        if (!InBounds(worldX, worldY, worldZ))
        {
            return ComputeRadialGravityDirection(
                new Vector3(worldX + 0.5f, worldY + 0.5f, worldZ + 0.5f),
                SphereCenter,
                GravitySign);
        }
        return _gDirs[GetIndex(worldX, worldY, worldZ)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetRadialDistance(int worldX, int worldY, int worldZ)
    {
        if (!InBounds(worldX, worldY, worldZ))
        {
            return (new Vector3(worldX + 0.5f, worldY + 0.5f, worldZ + 0.5f) - SphereCenter).Length();
        }
        return _radii[GetIndex(worldX, worldY, worldZ)];
    }

    public ref DfPressurizedFluidCell GetCell(int worldX, int worldY, int worldZ) =>
        ref _cells[GetIndex(worldX, worldY, worldZ)];

    public bool TryGetCellSample(int worldX, int worldY, int worldZ, out DfPressurizedFluidCell cell)
    {
        if (!InBounds(worldX, worldY, worldZ))
        {
            cell = default;
            return false;
        }
        cell = _cells[GetIndex(worldX, worldY, worldZ)];
        return true;
    }

    public void ResetGrid()
    {
        Array.Clear(_cells, 0, _cells.Length);
        Array.Clear(_scratch, 0, _scratch.Length);
        Array.Clear(_activeFlags, 0, _activeFlags.Length);
        _activeCount = 0;
        _activeRingCursor = 0;
        _breachCount = 0;
        LastTickProcessedCells = 0;
        MaxPressureHeadObserved = 0.0f;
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

    public void SetSolid(int worldX, int worldY, int worldZ, MaterialId voxelMaterial)
    {
        if (!InBounds(worldX, worldY, worldZ)) return;
        int idx = GetIndex(worldX, worldY, worldZ);
        ref var cell = ref _cells[idx];
        cell.IsSolid = true;
        cell.IsBreached = false;
        cell.IsConfined = false;
        cell.MaterialId = DfPressurizedHydrologyEngine.MapMaterialIdToDfCode(voxelMaterial);
        cell.VoxelMaterialId = (ushort)voxelMaterial;
        cell.WaterDepth = 0;
        cell.SuspendedSilt = 0;
        cell.PressureHeadKPa = 0.0f;
        cell.FlowVelocityX = 0.0f;
        cell.FlowVelocityY = 0.0f;
        cell.FlowVelocityZ = 0.0f;
    }

    public void SetAir(int worldX, int worldY, int worldZ)
    {
        if (!InBounds(worldX, worldY, worldZ)) return;
        int idx = GetIndex(worldX, worldY, worldZ);
        ref var cell = ref _cells[idx];
        cell.IsSolid = false;
        cell.IsBreached = false;
        cell.IsConfined = false;
        cell.MaterialId = DfMaterialManifest.MatNone;
        cell.VoxelMaterialId = 0;
        cell.WaterDepth = 0;
        cell.SuspendedSilt = 0;
        cell.PressureHeadKPa = 0.0f;
        cell.StructuralStressKPa = 0.0f;
        cell.FlowVelocityX = 0.0f;
        cell.FlowVelocityY = 0.0f;
        cell.FlowVelocityZ = 0.0f;
    }

    public void AddWater(int worldX, int worldY, int worldZ, byte depth)
    {
        if (!InBounds(worldX, worldY, worldZ)) return;
        int idx = GetIndex(worldX, worldY, worldZ);
        ref var cell = ref _cells[idx];
        if (!cell.IsSolid)
        {
            cell.WaterDepth = (byte)Math.Clamp(cell.WaterDepth + depth, 0, 7);
            if (cell.WaterDepth > 0)
            {
                EnsureActive(idx);
            }
        }
    }

    public void SetWaterDepth(int worldX, int worldY, int worldZ, byte depth)
    {
        if (!InBounds(worldX, worldY, worldZ)) return;
        int idx = GetIndex(worldX, worldY, worldZ);
        ref var cell = ref _cells[idx];
        if (!cell.IsSolid)
        {
            cell.WaterDepth = (byte)Math.Clamp((int)depth, 0, 7);
            if (cell.WaterDepth > 0)
            {
                EnsureActive(idx);
            }
        }
    }

    public void SetMudSilt(int worldX, int worldY, int worldZ, byte siltLevel03)
    {
        if (!InBounds(worldX, worldY, worldZ)) return;
        int idx = GetIndex(worldX, worldY, worldZ);
        _cells[idx].MudSilt = (byte)Math.Clamp((int)siltLevel03, 0, 3);
    }

    /// <summary>
    /// Synchronizes solid occupancy, materials, fluid depth, and mud silt from <paramref name="world"/>
    /// across the simulator's bounded 3D region.
    /// </summary>
    public void SyncFromVoxelWorld(IVoxelVolume world)
    {
        ArgumentNullException.ThrowIfNull(world);
        ResetGrid();

        for (int ly = 0; ly < SizeY; ly++)
        {
            int wy = OriginY + ly;
            int yBase = ly * SizeZ;
            for (int lz = 0; lz < SizeZ; lz++)
            {
                int wz = OriginZ + lz;
                int rowBase = (yBase + lz) * SizeX;
                for (int lx = 0; lx < SizeX; lx++)
                {
                    int wx = OriginX + lx;
                    int idx = rowBase + lx;
                    Voxel v = world.GetVoxel(wx, wy, wz);
                    ref var cell = ref _cells[idx];

                    if (v.IsSolid)
                    {
                        cell.IsSolid = true;
                        cell.VoxelMaterialId = (ushort)v.Material;
                        cell.MaterialId = DfPressurizedHydrologyEngine.MapMaterialIdToDfCode(v.Material);
                        cell.MudSilt = v.Sliders.MudSiltLevel;
                    }
                    else if (v.IsFluid && v.FluidVolume > 0)
                    {
                        cell.WaterDepth = v.FluidDepth1To7;
                        EnsureActive(idx);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Writes updated fluid depths and mud silt levels back to <paramref name="world"/>.
    /// </summary>
    public int SyncToVoxelWorld(VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        int updated = 0;

        for (int i = 0; i < _activeCount; i++)
        {
            int idx = _activeIndices[i];
            ref readonly var cell = ref _cells[idx];
            if (cell.IsSolid) continue;

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            int wx = OriginX + lx;
            int wy = OriginY + ly;
            int wz = OriginZ + lz;

            Voxel existing = world.GetVoxel(wx, wy, wz);
            if (cell.WaterDepth > 0)
            {
                byte vol = (byte)Math.Clamp((int)MathF.Round((cell.WaterDepth / 7.0f) * 255.0f), 1, 255);
                if (!existing.IsFluid || existing.FluidVolume != vol)
                {
                    var sliders = existing.Sliders.WithMoisture(1.0f).WithSilt(cell.MudSilt);
                    var fluid = new Voxel(
                        MaterialId.LiquidWater,
                        existing.TemperatureK,
                        existing.Bioluminescence,
                        VoxelFlags.Fluid | VoxelFlags.Transparent,
                        existing.LightLevel,
                        vol,
                        sliders);
                    world.SetVoxel(wx, wy, wz, in fluid);
                    updated++;
                }
            }
            else if (existing.IsFluid)
            {
                world.SetVoxel(wx, wy, wz, Voxel.Air);
                updated++;
            }
        }

        return updated;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EnsureActive(int idx)
    {
        if (_activeFlags[idx] == 0)
        {
            _activeFlags[idx] = 1;
            _activeIndices[_activeCount++] = idx;
        }
    }

    private void CompactActiveList()
    {
        int write = 0;
        for (int i = 0; i < _activeCount; i++)
        {
            int idx = _activeIndices[i];
            ref readonly var cell = ref _cells[idx];
            bool keep = !cell.IsSolid &&
                        (cell.WaterDepth > 0 ||
                         cell.SuspendedSilt > 0 ||
                         cell.PressureHeadKPa > 0.0f ||
                         cell.VelocityMagnitude > 1e-4f);
            if (keep)
            {
                _activeIndices[write++] = idx;
            }
            else
            {
                _activeFlags[idx] = 0;
            }
        }
        _activeCount = write;
    }

    /// <summary>
    /// Executes a fixed 60Hz radial hydrology tick over active cells, capping per-tick work
    /// via <see cref="MaxActiveCellsPerTick"/> and an amortized ring cursor when active cells exceed budget.
    /// Zero heap allocations in steady state.
    /// </summary>
    public void Step(ulong microTickIndex)
    {
        CompactActiveList();
        if (_activeCount == 0)
        {
            _activeRingCursor = 0;
            LastTickProcessedCells = 0;
            MaxPressureHeadObserved = 0.0f;
            return;
        }

        int budget = Math.Clamp(MaxActiveCellsPerTick, 1, _stepBatch.Length);
        int batchCount = Math.Min(_activeCount, budget);
        if (_activeRingCursor >= _activeCount)
        {
            _activeRingCursor = 0;
        }

        if (batchCount == _activeCount)
        {
            _activeIndices.AsSpan(0, batchCount).CopyTo(_stepBatch);
            _activeRingCursor = 0;
        }
        else
        {
            int firstPart = Math.Min(batchCount, _activeCount - _activeRingCursor);
            _activeIndices.AsSpan(_activeRingCursor, firstPart).CopyTo(_stepBatch);
            int remaining = batchCount - firstPart;
            if (remaining > 0)
            {
                _activeIndices.AsSpan(0, remaining).CopyTo(_stepBatch.AsSpan(firstPart));
            }
            _activeRingCursor = (_activeRingCursor + batchCount) % _activeCount;
        }

        LastTickProcessedCells = batchCount;
        Span<int> batch = _stepBatch.AsSpan(0, batchCount);

        // 1. Sort batch cells along gravity direction (outermost first when +1f, innermost first when -1f)
        //    so free-falling radial columns advance cleanly without single-tick multi-voxel teleportation.
        if (GravitySign >= 0.0f)
        {
            SortActiveByRadiusDescending(batch, _radii);
        }
        else
        {
            SortActiveByRadiusAscending(batch, _radii);
        }

        // 2. Radial gravity outward flow (ranked by dot(neighborDir, gDir) > 0).
        StepRadialGravity(microTickIndex, batch);

        // 3. Compute radial hydrostatic pressure heads and confinement across connected wet cells.
        StepRadialHydrostaticPressure(batch);

        // 4. Pressurized inward U-tube / conduit flow when PressureHeadKPa exceeds local column weight.
        StepRadialPressurizedFlow(microTickIndex, batch);

        // 5. Evaluate radial/tangential hydrostatic shear stress on adjacent walls (optional blowouts).
        if (EnableWallBlowouts)
        {
            StepWallShearStressAndBlowouts(batch);
        }

        // 6. Silt scour and deposition against radially outward solid shell faces.
        StepRadialSiltScourAndDeposition(batch);

        // 7. Tangential equalization (|dot(neighborDir, gDir)| ~ 0) using start-of-phase snapshot.
        StepTangentialEqualization(microTickIndex, batch);

        // 8. Refresh post-step hydrostatic pressure head & confinement state.
        StepRadialHydrostaticPressure(batch);
    }

    private void StepRadialGravity(ulong microTickIndex, ReadOnlySpan<int> batch)
    {
        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var curr = ref _cells[idx];
            if (curr.IsSolid || curr.WaterDepth == 0)
            {
                continue;
            }

            Vector3 gDir = _gDirs[idx];
            float radialVel = Vector3.Dot(curr.Velocity, gDir);

            // If fluid currently has strong radially inward momentum (-gDir) from a pressurized spout,
            // decelerate under radial gravity at 60Hz before allowing outward fall.
            if (radialVel < -0.5f)
            {
                float decel = GravityMs2 * FixedDt;
                Vector3 v = curr.Velocity + (gDir * decel);
                if (Vector3.Dot(v, gDir) > 0.0f)
                {
                    v -= gDir * Vector3.Dot(v, gDir);
                }
                curr.FlowVelocityX = v.X;
                curr.FlowVelocityY = v.Y;
                curr.FlowVelocityZ = v.Z;
                continue;
            }

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            int tieRot = (int)((microTickIndex + (ulong)(lx + ly + lz)) % 6UL);
            RankCardinalNeighbors(gDir, rankedDirs, rankedDots, tieRot);

            float fallSpeed = MathF.Sqrt(2.0f * GravityMs2 * 1.0f);

            for (int r = 0; r < 6 && curr.WaterDepth > 0; r++)
            {
                float dot = rankedDots[r];
                if (dot <= OutwardFallDotMin)
                {
                    break;
                }

                int dir = rankedDirs[r];
                int nx = lx + DirX[dir];
                int ny = ly + DirY[dir];
                int nz = lz + DirZ[dir];

                if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                {
                    continue;
                }

                int nIdx = GetLocalIndex(nx, ny, nz);
                // Strictly move down the gravitational potential gradient (prevents r->0 equal-radius ping-pong).
                if (((_radii[nIdx] - _radii[idx]) * GravitySign) <= 1e-3f)
                {
                    continue;
                }

                ref var below = ref _cells[nIdx];
                if (below.IsSolid || below.WaterDepth >= 7)
                {
                    continue;
                }

                byte transfer = (byte)Math.Min((int)curr.WaterDepth, 7 - below.WaterDepth);
                curr.WaterDepth -= transfer;
                below.WaterDepth += transfer;

                Vector3 nDir = new(DirX[dir], DirY[dir], DirZ[dir]);
                Vector3 flowVel = nDir * fallSpeed;
                below.FlowVelocityX = flowVel.X;
                below.FlowVelocityY = flowVel.Y;
                below.FlowVelocityZ = flowVel.Z;

                EnsureActive(nIdx);
            }
        }
    }

    private void StepRadialHydrostaticPressure(ReadOnlySpan<int> batch)
    {
        float unitVoxelPressureKPa = (FluidDensityKgM3 * GravityMs2 * 1.0f) / 1000.0f;
        float maxP = 0.0f;
        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        // Pass 1: Initialize local fraction pressure and radial confinement flag.
        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var cell = ref _cells[idx];
            if (cell.IsSolid || cell.WaterDepth == 0)
            {
                cell.PressureHeadKPa = 0.0f;
                cell.IsConfined = false;
                continue;
            }

            float localP = (cell.WaterDepth / 7.0f) * unitVoxelPressureKPa;
            cell.PressureHeadKPa = localP;
            if (localP > maxP) maxP = localP;

            if (cell.IsFull)
            {
                DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
                RankCardinalNeighbors(_gDirs[idx], rankedDirs, rankedDots);

                // Most inward cardinal neighbor (lowest dot < 0) determines confinement.
                int inwardDir = rankedDirs[5];
                int ix = lx + DirX[inwardDir];
                int iy = ly + DirY[inwardDir];
                int iz = lz + DirZ[inwardDir];

                bool inwardBlockedOrFull = false;
                if ((uint)ix < (uint)SizeX && (uint)iy < (uint)SizeY && (uint)iz < (uint)SizeZ)
                {
                    ref readonly var inward = ref _cells[GetLocalIndex(ix, iy, iz)];
                    inwardBlockedOrFull = inward.IsSolid || inward.IsFull;
                }
                else
                {
                    inwardBlockedOrFull = true;
                }

                cell.IsConfined = inwardBlockedOrFull;
            }
            else
            {
                cell.IsConfined = false;
            }
        }

        // Pass 2: Conservative radial hydrostatic propagation: P_i = max(P_i, P_n + (r_i - r_n) * unitP).
        int maxPasses = batch.Length > 256 ? 12 : 32;
        bool changed = true;
        for (int pass = 0; pass < maxPasses && changed; pass++)
        {
            changed = false;
            for (int i = 0; i < batch.Length; i++)
            {
                int idx = batch[i];
                ref var cell = ref _cells[idx];
                if (cell.IsSolid || cell.WaterDepth == 0)
                {
                    continue;
                }

                DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
                float rCell = _radii[idx];

                for (int dir = 0; dir < 6; dir++)
                {
                    int nx = lx + DirX[dir];
                    int ny = ly + DirY[dir];
                    int nz = lz + DirZ[dir];
                    if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                    {
                        continue;
                    }

                    int nIdx = GetLocalIndex(nx, ny, nz);
                    ref readonly var neighbor = ref _cells[nIdx];
                    if (neighbor.IsSolid || neighbor.WaterDepth == 0)
                    {
                        continue;
                    }

                    float downDepthDelta = (rCell - _radii[nIdx]) * GravitySign;

                    // Full/confined cells transmit Pascal hydrostatic head in all directions;
                    // actively flowing conduit cells (WaterDepth >= 5) also sustain tangential head propagation.
                    if (!neighbor.IsFull && !neighbor.IsConfined)
                    {
                        bool activeConduit = neighbor.WaterDepth >= 5 && MathF.Abs(downDepthDelta) <= 0.45f;
                        bool partialColumn = downDepthDelta > 0.1f && neighbor.WaterDepth >= 4;
                        if (!activeConduit && !partialColumn)
                        {
                            continue;
                        }
                    }

                    float candidateP = neighbor.PressureHeadKPa + (downDepthDelta * unitVoxelPressureKPa);
                    if (candidateP > cell.PressureHeadKPa + 1e-3f)
                    {
                        cell.PressureHeadKPa = candidateP;
                        if (candidateP > maxP) maxP = candidateP;
                        changed = true;
                    }
                }
            }
        }

        MaxPressureHeadObserved = maxP;
    }

    private void StepRadialPressurizedFlow(ulong microTickIndex, ReadOnlySpan<int> batch)
    {
        float unitVoxelPressureKPa = (FluidDensityKgM3 * GravityMs2 * 1.0f) / 1000.0f;
        float minInwardThreshold = unitVoxelPressureKPa * 1.25f;

        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var curr = ref _cells[idx];
            if (curr.IsSolid || curr.WaterDepth < 4 || curr.PressureHeadKPa <= minInwardThreshold)
            {
                continue;
            }

            Vector3 gDir = _gDirs[idx];
            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            int tieRot = (int)((microTickIndex + (ulong)(lx + ly + lz)) % 6UL);
            RankCardinalNeighbors(gDir, rankedDirs, rankedDots, tieRot);

            float rCurr = _radii[idx];

            // Iterate from most radially inward (rank 5) upward toward tangential.
            for (int r = 5; r >= 0 && curr.WaterDepth >= 4; r--)
            {
                float dot = rankedDots[r];
                if (dot >= InwardDotMax)
                {
                    break;
                }

                int dir = rankedDirs[r];
                int nx = lx + DirX[dir];
                int ny = ly + DirY[dir];
                int nz = lz + DirZ[dir];
                if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                {
                    continue;
                }

                int nIdx = GetLocalIndex(nx, ny, nz);
                ref var inward = ref _cells[nIdx];
                if (inward.IsSolid || inward.IsFull)
                {
                    continue;
                }

                float climb = MathF.Max(0.25f, (rCurr - _radii[nIdx]) * GravitySign);
                float requiredP = unitVoxelPressureKPa * (1.0f + (0.25f * climb));
                if (curr.PressureHeadKPa <= requiredP)
                {
                    continue;
                }

                float excessKPa = curr.PressureHeadKPa - requiredP;
                float deltaPPa = excessKPa * 1000.0f;
                float jetSpeed = Math.Clamp(MathF.Sqrt(2.0f * MathF.Max(0.0f, deltaPPa) / FluidDensityKgM3), 1.5f, 20.0f);

                byte maxShare = (byte)Math.Max(1, curr.WaterDepth / 2);
                byte needed = (byte)(7 - inward.WaterDepth);
                byte transfer = needed < maxShare ? needed : maxShare;
                if (transfer == 0)
                {
                    continue;
                }

                curr.WaterDepth -= transfer;
                inward.WaterDepth += transfer;

                Vector3 inwardVec = -gDir;
                Vector3 jetVel = inwardVec * jetSpeed;
                inward.FlowVelocityX = jetVel.X;
                inward.FlowVelocityY = jetVel.Y;
                inward.FlowVelocityZ = jetVel.Z;
                curr.FlowVelocityX = jetVel.X;
                curr.FlowVelocityY = jetVel.Y;
                curr.FlowVelocityZ = jetVel.Z;

                inward.PressureHeadKPa = MathF.Max(inward.PressureHeadKPa, curr.PressureHeadKPa - (climb * unitVoxelPressureKPa));
                EnsureActive(nIdx);
            }
        }
    }

    private void StepWallShearStressAndBlowouts(ReadOnlySpan<int> batch)
    {
        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var water = ref _cells[idx];
            if (water.IsSolid || water.WaterDepth == 0 || water.PressureHeadKPa <= 0.0f)
            {
                continue;
            }

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            for (int dir = 0; dir < 6; dir++)
            {
                int nx = lx + DirX[dir];
                int ny = ly + DirY[dir];
                int nz = lz + DirZ[dir];
                if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                {
                    continue;
                }

                int nIdx = GetLocalIndex(nx, ny, nz);
                ref var wall = ref _cells[nIdx];
                if (!wall.IsSolid)
                {
                    continue;
                }

                if (water.PressureHeadKPa > wall.StructuralStressKPa)
                {
                    wall.StructuralStressKPa = water.PressureHeadKPa;
                }

                float shearYield = wall.VoxelMaterialId != 0
                    ? MaterialRegistry.GetProperties((MaterialId)wall.VoxelMaterialId).ShearYield
                    : DfMaterialManifest.Get(wall.MaterialId).ShearYield;

                if (shearYield > 0.0f && water.PressureHeadKPa > shearYield)
                {
                    ushort breachedDfMat = wall.MaterialId;
                    ushort breachedVoxelMat = wall.VoxelMaterialId != 0
                        ? wall.VoxelMaterialId
                        : (ushort)DfPressurizedHydrologyEngine.MapDfCodeToMaterialId(breachedDfMat);

                    wall.IsSolid = false;
                    wall.IsBreached = true;
                    wall.MaterialId = DfMaterialManifest.MatNone;
                    wall.VoxelMaterialId = 0;
                    TotalWallBlowouts++;

                    float burstSpeed = MathF.Min(20.0f, MathF.Sqrt(2.0f * (water.PressureHeadKPa * 1000.0f) / FluidDensityKgM3));
                    Vector3 burstDir = new(DirX[dir], DirY[dir], DirZ[dir]);
                    Vector3 burstVel = burstDir * burstSpeed;
                    wall.FlowVelocityX = burstVel.X;
                    wall.FlowVelocityY = burstVel.Y;
                    wall.FlowVelocityZ = burstVel.Z;

                    byte take = water.WaterDepth;
                    water.WaterDepth = 0;
                    wall.WaterDepth = take;
                    wall.PressureHeadKPa = water.PressureHeadKPa;
                    EnsureActive(nIdx);

                    if (_breachCount < _breachBuffer.Length)
                    {
                        _breachBuffer[_breachCount++] = new DfHydrologyBreachEvent(
                            OriginX + nx,
                            OriginY + ny,
                            OriginZ + nz,
                            breachedDfMat,
                            breachedVoxelMat,
                            water.PressureHeadKPa,
                            shearYield,
                            burstSpeed,
                            take);
                    }
                }
            }
        }
    }

    private void StepRadialSiltScourAndDeposition(ReadOnlySpan<int> batch)
    {
        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var cell = ref _cells[idx];
            if (cell.IsSolid || cell.WaterDepth == 0)
            {
                continue;
            }

            float speed = cell.VelocityMagnitude;
            if (speed < ErosionVelocityThreshold && !(speed <= DepositionVelocityThreshold && cell.SuspendedSilt > 0))
            {
                continue;
            }

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            RankCardinalNeighbors(_gDirs[idx], rankedDirs, rankedDots);
            int outwardDir = rankedDirs[0];
            if (rankedDots[0] <= OutwardFallDotMin)
            {
                continue;
            }

            int ox = lx + DirX[outwardDir];
            int oy = ly + DirY[outwardDir];
            int oz = lz + DirZ[outwardDir];
            if ((uint)ox >= (uint)SizeX || (uint)oy >= (uint)SizeY || (uint)oz >= (uint)SizeZ)
            {
                continue;
            }

            ref var floor = ref _cells[GetLocalIndex(ox, oy, oz)];
            if (!floor.IsSolid)
            {
                continue;
            }

            if (speed >= ErosionVelocityThreshold && floor.MudSilt > 0)
            {
                floor.MudSilt--;
                cell.SuspendedSilt = (byte)Math.Min(10, cell.SuspendedSilt + 1);
                TotalSiltScoured++;
            }
            else if (speed <= DepositionVelocityThreshold && cell.SuspendedSilt > 0 && floor.MudSilt < 3)
            {
                floor.MudSilt++;
                cell.SuspendedSilt--;
                TotalSiltDeposited++;
            }
        }
    }

    private void StepTangentialEqualization(ulong microTickIndex, ReadOnlySpan<int> batch)
    {
        // Copy batch cells and their 6 cardinal neighbors into _scratch in O(batch.Length) time.
        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            _scratch[idx] = _cells[idx];

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            for (int dir = 0; dir < 6; dir++)
            {
                int nx = lx + DirX[dir];
                int ny = ly + DirY[dir];
                int nz = lz + DirZ[dir];
                if ((uint)nx < (uint)SizeX && (uint)ny < (uint)SizeY && (uint)nz < (uint)SizeZ)
                {
                    int nIdx = GetLocalIndex(nx, ny, nz);
                    _scratch[nIdx] = _cells[nIdx];
                }
            }
        }

        float unitVoxelPressureKPa = (FluidDensityKgM3 * GravityMs2 * 1.0f) / 1000.0f;
        float pressurizedThreshold = unitVoxelPressureKPa * 1.15f;

        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var cell = ref _cells[idx];
            ref readonly var scratchCell = ref _scratch[idx];
            if (cell.IsSolid || cell.WaterDepth <= 1)
            {
                continue;
            }

            Vector3 gDir = _gDirs[idx];
            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            int tieRot = (int)((microTickIndex + (ulong)(lx + ly + lz)) % 6UL);
            RankCardinalNeighbors(gDir, rankedDirs, rankedDots, tieRot);

            int minDelta = scratchCell.PressureHeadKPa > pressurizedThreshold ? 1 : 2;
            bool movedCardinally = false;

            for (int r = 0; r < 6 && cell.WaterDepth > 1; r++)
            {
                float dot = rankedDots[r];
                if (dot > TangentialDotMax || dot < -TangentialDotMax)
                {
                    continue;
                }

                int dir = rankedDirs[r];
                int nx = lx + DirX[dir];
                int ny = ly + DirY[dir];
                int nz = lz + DirZ[dir];
                if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                {
                    continue;
                }

                int nIdx = GetLocalIndex(nx, ny, nz);
                ref var target = ref _cells[nIdx];
                ref readonly var targetSnap = ref _scratch[nIdx];
                if (target.IsSolid || targetSnap.WaterDepth >= scratchCell.WaterDepth)
                {
                    continue;
                }

                int delta = scratchCell.WaterDepth - targetSnap.WaterDepth;
                if (delta < minDelta)
                {
                    continue;
                }

                byte transfer = delta >= 2
                    ? (byte)Math.Clamp(delta / 2, 1, cell.WaterDepth - 1)
                    : (byte)1;

                if (target.WaterDepth + transfer > 7)
                {
                    transfer = (byte)(7 - target.WaterDepth);
                }
                if (transfer == 0)
                {
                    continue;
                }

                cell.WaterDepth -= transfer;
                target.WaterDepth += transfer;
                movedCardinally = true;

                Vector3 tanDir = new(DirX[dir], DirY[dir], DirZ[dir]);
                Vector3 tanVel = tanDir * 1.5f;
                target.FlowVelocityX = tanVel.X;
                target.FlowVelocityY = tanVel.Y;
                target.FlowVelocityZ = tanVel.Z;

                EnsureActive(nIdx);
            }

            // Diagonal tangential slope-seeking fallback (prevents water from stalling on curved-shell diagonal steps
            // without draining depth-1 resting films or cutting radially past solid catch-basin edges).
            if (!movedCardinally && cell.WaterDepth > 1)
            {
                const float invSqrt2 = 0.70710678f;
                int bestDiagIdx = -1;
                float bestPotGain = 0.05f;
                Vector3 bestDiagDir = Vector3.Zero;

                for (int d0 = 0; d0 < 6; d0++)
                {
                    for (int d1 = d0 + 1; d1 < 6; d1++)
                    {
                        int ox = DirX[d0] + DirX[d1];
                        int oy = DirY[d0] + DirY[d1];
                        int oz = DirZ[d0] + DirZ[d1];
                        if ((ox == 0 && oy == 0 && oz == 0) || (Math.Abs(ox) + Math.Abs(oy) + Math.Abs(oz) != 2))
                        {
                            continue;
                        }

                        float diagDot = ((ox * gDir.X) + (oy * gDir.Y) + (oz * gDir.Z)) * invSqrt2;
                        if (MathF.Abs(diagDot) > TangentialDotMax)
                        {
                            continue;
                        }

                        int nx = lx + ox;
                        int ny = ly + oy;
                        int nz = lz + oz;
                        if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                        {
                            continue;
                        }

                        int nIdx = GetLocalIndex(nx, ny, nz);
                        ref readonly var diagCell = ref _cells[nIdx];
                        if (diagCell.IsSolid || diagCell.WaterDepth >= 7)
                        {
                            continue;
                        }

                        int diagDelta = cell.WaterDepth - diagCell.WaterDepth;
                        if (diagDelta < minDelta)
                        {
                            continue;
                        }

                        float potGain = (_radii[nIdx] - _radii[idx]) * GravitySign;
                        if (potGain > bestPotGain)
                        {
                            bestPotGain = potGain;
                            bestDiagIdx = nIdx;
                            bestDiagDir = new Vector3(ox, oy, oz);
                        }
                    }
                }

                if (bestDiagIdx >= 0)
                {
                    ref var diagTarget = ref _cells[bestDiagIdx];
                    int diagDelta = cell.WaterDepth - diagTarget.WaterDepth;
                    byte transfer = diagDelta >= 2
                        ? (byte)Math.Clamp(diagDelta / 2, 1, cell.WaterDepth - 1)
                        : (byte)1;
                    if (diagTarget.WaterDepth + transfer > 7)
                    {
                        transfer = (byte)(7 - diagTarget.WaterDepth);
                    }
                    if (transfer > 0)
                    {
                        cell.WaterDepth -= transfer;
                        diagTarget.WaterDepth += transfer;
                        Vector3 flowVel = Vector3.Normalize(bestDiagDir) * 1.6f;
                        diagTarget.FlowVelocityX = flowVel.X;
                        diagTarget.FlowVelocityY = flowVel.Y;
                        diagTarget.FlowVelocityZ = flowVel.Z;
                        EnsureActive(bestDiagIdx);
                    }
                }
            }
        }
    }

    private static void SortActiveByRadiusDescending(Span<int> indices, float[] radii)
    {
        if (indices.Length <= 1)
        {
            return;
        }
        QuickSortDescending(indices, radii, 0, indices.Length - 1);
    }

    private static void SortActiveByRadiusAscending(Span<int> indices, float[] radii)
    {
        if (indices.Length <= 1)
        {
            return;
        }
        QuickSortAscending(indices, radii, 0, indices.Length - 1);
    }

    private static void QuickSortAscending(Span<int> indices, float[] radii, int left, int right)
    {
        while (left < right)
        {
            if (right - left <= 16)
            {
                for (int i = left + 1; i <= right; i++)
                {
                    int keyIdx = indices[i];
                    float keyR = radii[keyIdx];
                    int j = i - 1;
                    while (j >= left && radii[indices[j]] > keyR)
                    {
                        indices[j + 1] = indices[j];
                        j--;
                    }
                    indices[j + 1] = keyIdx;
                }
                return;
            }

            int mid = left + ((right - left) >> 1);
            float pivot = radii[indices[mid]];
            int iPtr = left;
            int jPtr = right;

            while (iPtr <= jPtr)
            {
                while (radii[indices[iPtr]] < pivot) iPtr++;
                while (radii[indices[jPtr]] > pivot) jPtr--;
                if (iPtr <= jPtr)
                {
                    (indices[iPtr], indices[jPtr]) = (indices[jPtr], indices[iPtr]);
                    iPtr++;
                    jPtr--;
                }
            }

            if (jPtr - left < right - iPtr)
            {
                if (left < jPtr) QuickSortAscending(indices, radii, left, jPtr);
                left = iPtr;
            }
            else
            {
                if (iPtr < right) QuickSortAscending(indices, radii, iPtr, right);
                right = jPtr;
            }
        }
    }

    private static void QuickSortDescending(Span<int> indices, float[] radii, int left, int right)
    {
        while (left < right)
        {
            if (right - left <= 16)
            {
                for (int i = left + 1; i <= right; i++)
                {
                    int keyIdx = indices[i];
                    float keyR = radii[keyIdx];
                    int j = i - 1;
                    while (j >= left && radii[indices[j]] < keyR)
                    {
                        indices[j + 1] = indices[j];
                        j--;
                    }
                    indices[j + 1] = keyIdx;
                }
                return;
            }

            int mid = left + ((right - left) >> 1);
            float pivot = radii[indices[mid]];
            int iPtr = left;
            int jPtr = right;

            while (iPtr <= jPtr)
            {
                while (radii[indices[iPtr]] > pivot) iPtr++;
                while (radii[indices[jPtr]] < pivot) jPtr--;
                if (iPtr <= jPtr)
                {
                    (indices[iPtr], indices[jPtr]) = (indices[jPtr], indices[iPtr]);
                    iPtr++;
                    jPtr--;
                }
            }

            if (jPtr - left < right - iPtr)
            {
                if (left < jPtr) QuickSortDescending(indices, radii, left, jPtr);
                left = iPtr;
            }
            else
            {
                if (iPtr < right) QuickSortDescending(indices, radii, iPtr, right);
                right = jPtr;
            }
        }
    }
}
