using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Geology;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfCaveInEvent
{
    public int X { get; }
    public int Y { get; }
    public int Z { get; }
    public ushort MaterialCode { get; }
    public float KineticEnergyJoules { get; }
    public bool TriggeredCollapse { get; }
    public int ImpactY { get; }

    public float FallDistanceMeters => MathF.Max(0, Y - ImpactY);

    public DfCaveInEvent(int x, int y, int z, ushort materialCode, float kineticEnergyJoules, bool triggeredCollapse, int impactY = -1)
    {
        X = x;
        Y = y;
        Z = z;
        MaterialCode = materialCode;
        KineticEnergyJoules = kineticEnergyJoules;
        TriggeredCollapse = triggeredCollapse;
        ImpactY = impactY == -1 ? y : impactY;
    }
}

/// <summary>
/// Unmanaged structural integrity and cave-in simulation scanner adhering to Dwarf Fortress physics.
/// Models beam bending stress, shear support propagation down to bedrock pillars, and collapse kinetics.
/// Enforces the universal "No-Floating-Blocks" invariant across VoxelWorld.
/// Zero steady-state heap allocations during evaluation.
/// </summary>
public static class StonewrightIntegrityCheck
{
    public const float EarthGravity = 9.81f;

    // Fixed capacity buffer for multi-source BFS structural scanning (scaled for macro-structures & mega-trees)
    private const int MaxScanBufferSize = 65536;

    private static UnifiedPotentialField? _unifiedField;
    private static CausalFluxBus? _fluxBus;

    private static readonly ThreadLocal<StructuralScanBuffers> ScanBuffers = new(() => new StructuralScanBuffers(MaxScanBufferSize));

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> for reading/writing cell elastic stress and fracture state.
    /// </summary>
    public static void AttachUnifiedField(UnifiedPotentialField? field) => _unifiedField = field;

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for emitting <see cref="CausalFluxKind.StructuralCaveIn"/> quanta.
    /// </summary>
    public static void AttachFluxBus(CausalFluxBus? bus) => _fluxBus = bus;

    private static float ComputeStressAdjustedMaxSpan(MaterialId materialId, float baseMaxSpan, in UnifiedCellState cell)
    {
        if (cell.ElasticStressPa <= 0.0f && cell.FractureDamage01 <= 0.0f)
        {
            return baseMaxSpan;
        }

        var props = MaterialRegistry.GetProperties(materialId);
        var tensor = props.ToDfMaterialTensor();
        float bendingFracturePa = MathF.Max(10_000.0f, tensor.BendingFracture * 1000.0f);
        float stressRatio = float.IsFinite(cell.ElasticStressPa) && cell.ElasticStressPa > 0.0f
            ? Math.Clamp(cell.ElasticStressPa / bendingFracturePa, 0.0f, 1.0f)
            : 0.0f;
        float damagePenalty = float.IsFinite(cell.FractureDamage01)
            ? Math.Clamp(cell.FractureDamage01, 0.0f, 0.95f)
            : 0.0f;

        float factor = MathF.Max(0.1f, 1.0f - (0.5f * stressRatio) - (0.4f * damagePenalty));
        return baseMaxSpan * factor;
    }

    private static float ComputeCantileverStressPa(MaterialId materialId, int distanceToPillarVoxels, float beamThicknessMeters = 1.0f)
    {
        if (distanceToPillarVoxels <= 0)
        {
            return 0.0f;
        }

        var props = MaterialRegistry.GetProperties(materialId);
        float density = MathF.Max(100.0f, props.SolidDensity);
        float t = MathF.Max(0.25f, beamThicknessMeters);
        float len = distanceToPillarVoxels;
        return (3.0f * density * EarthGravity * len * len) / t;
    }

    private sealed class StructuralScanBuffers
    {
        public readonly ContiguousBuffer<short> Distances;
        public readonly ContiguousBuffer<short> QueueX;
        public readonly ContiguousBuffer<short> QueueY;
        public readonly ContiguousBuffer<short> QueueZ;
        public readonly ContiguousBuffer<CollapsingVoxelRecord> Collapsing;

        public StructuralScanBuffers(int capacity)
        {
            Distances = new ContiguousBuffer<short>(capacity) { Count = capacity };
            QueueX = new ContiguousBuffer<short>(capacity) { Count = capacity };
            QueueY = new ContiguousBuffer<short>(capacity) { Count = capacity };
            QueueZ = new ContiguousBuffer<short>(capacity) { Count = capacity };
            Collapsing = new ContiguousBuffer<CollapsingVoxelRecord>(8192) { Count = 8192 };
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct CollapsingVoxelRecord(int X, int Y, int Z, MaterialId Material) : IComparable<CollapsingVoxelRecord>
    {
        public int CompareTo(CollapsingVoxelRecord other) => Y.CompareTo(other.Y);
    }

    /// <summary>
    /// Computes the maximum safe unsupported overhang span (in meters / voxels) for a rock ceiling beam.
    /// Derived from classical cantilever beam mechanics:
    /// sigma_max = (3 * rho * g * L^2) / t <= BendingFracture
    /// L_crit = sqrt((BendingFracture * t) / (3 * rho * g))
    /// </summary>
    public static float CalculateMaxUnsupportedSpan(in DfMaterialTensor rock, float beamThicknessMeters = 1.0f)
    {
        if (rock.Category == (byte)MaterialCategory.Soil)
        {
            return 0.0f;
        }

        float density = MathF.Max(100.0f, rock.SolidDensity);
        float bendingKpa = MathF.Max(10.0f, rock.BendingFracture);
        float bendingPa = bendingKpa * 1000.0f; // Convert kPa to N/m^2

        float denominator = 3.0f * density * EarthGravity;
        float lSq = (bendingPa * beamThicknessMeters) / denominator;

        return MathF.Sqrt(MathF.Max(0.1f, lSq));
    }

    /// <summary>
    /// Computes the maximum safe unsupported overhang span from <see cref="MaterialId"/>.
    /// Returns 0 for <see cref="MaterialId.None"/> and <see cref="MaterialCategory.Soil"/> (soil cannot cantilever horizontally).
    /// </summary>
    public static float CalculateMaxUnsupportedSpan(MaterialId materialId, float beamThicknessMeters = 1.0f)
    {
        if (materialId == MaterialId.None || MaterialRegistry.GetCategory(materialId) == MaterialCategory.Soil)
        {
            return 0.0f;
        }

        var props = MaterialRegistry.GetProperties(materialId);
        var tensor = props.ToDfMaterialTensor();
        return CalculateMaxUnsupportedSpan(in tensor, beamThicknessMeters);
    }

    /// <summary>
    /// Evaluates whether a ceiling voxel at (x, y, z) has structural pillar support down to bedrock.
    /// If unsupported and distance to nearest solid pillar exceeds max span, triggers a cave-in event.
    /// </summary>
    public static DfCaveInEvent EvaluateCeilingSupport(
        in DfMaterialTensor ceilingMaterial,
        int x, int y, int z,
        int distanceToPillarVoxels,
        float fallHeightMeters = 5.0f,
        float beamThicknessMeters = 1.0f)
    {
        float maxSpan = CalculateMaxUnsupportedSpan(ceilingMaterial, beamThicknessMeters);

        // If span distance exceeds structural capacity, the roof collapses
        if ((float)distanceToPillarVoxels > maxSpan)
        {
            float massKg = ceilingMaterial.SolidDensity; // 1 m^3 rock block mass
            float impactVelocity = MathF.Sqrt(2.0f * EarthGravity * MathF.Max(1.0f, fallHeightMeters));
            float kineticEnergy = 0.5f * massKg * impactVelocity * impactVelocity;

            return new DfCaveInEvent(x, y, z, ceilingMaterial.MaterialCode, kineticEnergy, triggeredCollapse: true, impactY: (int)(y - fallHeightMeters));
        }

        return new DfCaveInEvent(x, y, z, ceilingMaterial.MaterialCode, kineticEnergyJoules: 0.0f, triggeredCollapse: false, impactY: y);
    }

    /// <summary>
    /// Checks whether a solid voxel column extending down from (x, y, z) is grounded down to bedrock/foundation.
    /// Returns true if solid without air cavities; false if suspended or floating over an air void.
    /// </summary>
    public static bool IsColumnGrounded(IVoxelVolume world, int x, int y, int z, int maxDepth = 32)
    {
        if (y <= 0)
        {
            return true; // Reached bedrock elevation
        }

        for (int dy = 0; dy <= maxDepth; dy++)
        {
            int checkY = y - dy;
            if (checkY <= 0)
            {
                return true; // Solid down to bedrock
            }

            var voxel = world.GetVoxel(x, checkY, z);
            if (voxel.Material == Chimera.Core.Macro.Materials.MaterialId.ShatteredSpireStone &&
                checkY >= 90 && checkY <= 215 && dy <= 10)
            {
                return true; // Magnetically suspended by Shattered Spire aetherstone anchor within load/altitude envelope
            }
            if (voxel.IsAir)
            {
                return false; // Found air cavity beneath column
            }
        }

        return true; // Solid down through maxDepth
    }

    /// <summary>
    /// Evaluates structural integrity of a single voxel at (x, y, z).
    /// Returns true if supported; false if floating or exceeding cantilever span.
    /// </summary>
    public static bool CheckStructuralIntegrity(
        IVoxelVolume world,
        int x, int y, int z,
        out int distanceToPillar,
        out float maxAllowedSpan,
        int maxSearchRadius = 16)
    {
        var targetVoxel = world.GetVoxel(x, y, z);
        if (targetVoxel.IsAir)
        {
            distanceToPillar = 0;
            maxAllowedSpan = 0.0f;
            return true;
        }

        maxAllowedSpan = CalculateMaxUnsupportedSpan(targetVoxel.Material);
        var unifiedField = _unifiedField;
        if (unifiedField != null && unifiedField.TryGetCell(x, y, z, out UnifiedCellState initialCell))
        {
            maxAllowedSpan = ComputeStressAdjustedMaxSpan(targetVoxel.Material, maxAllowedSpan, in initialCell);
        }

        // Check if directly grounded from below
        if (IsColumnGrounded(world, x, y, z))
        {
            distanceToPillar = 0;
            return true;
        }

        // Search for nearest grounded pillar via local BFS
        var buffers = ScanBuffers.Value!;
        int r = Math.Clamp(maxSearchRadius, 2, 8);
        int sx = r * 2 + 1;
        int sy = r * 2 + 1;
        int sz = r * 2 + 1;
        int totalVoxels = sx * sy * sz;

        if (totalVoxels > buffers.Distances.Capacity)
        {
            distanceToPillar = int.MaxValue;
            return false;
        }

        buffers.Distances.AsSpan().Slice(0, totalVoxels).Fill(-1);

        int head = 0;
        int tail = 0;

        // Seed with all directly grounded blocks in search neighborhood
        for (int lx = 0; lx < sx; lx++)
        {
            int wx = (x - r) + lx;
            for (int lz = 0; lz < sz; lz++)
            {
                int wz = (z - r) + lz;
                for (int ly = 0; ly < sy; ly++)
                {
                    int wy = (y - r) + ly;
                    var v = world.GetVoxel(wx, wy, wz);
                    if (!v.IsAir && IsColumnGrounded(world, wx, wy, wz))
                    {
                        int idx = (lx * sy + ly) * sz + lz;
                        buffers.Distances[idx] = 0;
                        buffers.QueueX[tail] = (short)lx;
                        buffers.QueueY[tail] = (short)ly;
                        buffers.QueueZ[tail] = (short)lz;
                        tail++;
                    }
                }
            }
        }

        if (tail == 0)
        {
            // Zero grounded pillars found -> floating block!
            distanceToPillar = int.MaxValue;
            return false;
        }

        // Execute BFS
        int targetLx = r;
        int targetLy = r;
        int targetLz = r;
        int targetIdx = (targetLx * sy + targetLy) * sz + targetLz;

        while (head < tail)
        {
            int cx = buffers.QueueX[head];
            int cy = buffers.QueueY[head];
            int cz = buffers.QueueZ[head];
            int cIdx = (cx * sy + cy) * sz + cz;
            short dist = buffers.Distances[cIdx];
            head++;

            if (cx == targetLx && cy == targetLy && cz == targetLz)
            {
                distanceToPillar = dist;
                if (unifiedField != null && dist > 0)
                {
                    float stressPa = ComputeCantileverStressPa(targetVoxel.Material, dist);
                    if (unifiedField.TryGetCell(x, y, z, out UnifiedCellState existing))
                    {
                        if (stressPa > existing.ElasticStressPa)
                        {
                            existing.ElasticStressPa = stressPa;
                            unifiedField.SetCell(x, y, z, in existing);
                        }
                    }
                    else
                    {
                        UnifiedCellState cellState = UnifiedCellState.CreateDefault();
                        cellState.MaterialIdRaw = (ushort)targetVoxel.Material;
                        cellState.Flags |= (ushort)UnifiedCellFlags.Solid;
                        cellState.ElasticStressPa = stressPa;
                        unifiedField.SetCell(x, y, z, in cellState);
                    }
                }
                return (float)distanceToPillar <= maxAllowedSpan;
            }

            // 6-directional orthogonal expansion
            for (int dir = 0; dir < 6; dir++)
            {
                int nx = cx + (dir == 0 ? 1 : dir == 1 ? -1 : 0);
                int ny = cy + (dir == 2 ? 1 : dir == 3 ? -1 : 0);
                int nz = cz + (dir == 4 ? 1 : dir == 5 ? -1 : 0);

                if (nx >= 0 && nx < sx && ny >= 0 && ny < sy && nz >= 0 && nz < sz)
                {
                    int nIdx = (nx * sy + ny) * sz + nz;
                    if (buffers.Distances[nIdx] == -1)
                    {
                        int nwx = (x - r) + nx;
                        int nwy = (y - r) + ny;
                        int nwz = (z - r) + nz;
                        var nv = world.GetVoxel(nwx, nwy, nwz);
                        if (!nv.IsAir)
                        {
                            buffers.Distances[nIdx] = (short)(dist + 1);
                            buffers.QueueX[tail] = (short)nx;
                            buffers.QueueY[tail] = (short)ny;
                            buffers.QueueZ[tail] = (short)nz;
                            tail++;
                        }
                    }
                }
            }
        }

        short finalDist = buffers.Distances[targetIdx];
        if (finalDist >= 0)
        {
            distanceToPillar = finalDist;
            if (unifiedField != null && finalDist > 0)
            {
                float stressPa = ComputeCantileverStressPa(targetVoxel.Material, finalDist);
                if (unifiedField.TryGetCell(x, y, z, out UnifiedCellState existing))
                {
                    if (stressPa > existing.ElasticStressPa)
                    {
                        existing.ElasticStressPa = stressPa;
                        unifiedField.SetCell(x, y, z, in existing);
                    }
                }
                else
                {
                    UnifiedCellState cellState = UnifiedCellState.CreateDefault();
                    cellState.MaterialIdRaw = (ushort)targetVoxel.Material;
                    cellState.Flags |= (ushort)UnifiedCellFlags.Solid;
                    cellState.ElasticStressPa = stressPa;
                    unifiedField.SetCell(x, y, z, in cellState);
                }
            }
            return (float)distanceToPillar <= maxAllowedSpan;
        }

        distanceToPillar = int.MaxValue;
        return false;
    }

    /// <summary>
    /// Scans the volume around (originX, originY, originZ) for unsupported or floating voxels.
    /// Any voxel violating structural integrity (cantilever span exceeded or zero ground connection)
    /// is collapsed, falling downward until impacting solid ground.
    /// Generates DfCaveInEvent records with kinetic energy calculations (E_k = m * g * h).
    /// Zero steady-state heap allocations.
    /// </summary>
    public static int ScanAndExecuteCaveIns(
        VoxelWorld world,
        int originX, int originY, int originZ,
        Span<DfCaveInEvent> eventsBuffer,
        int scanRadius = 8,
        int scanHeight = 16)
    {
        return ScanAndExecuteCaveIns(
            world,
            originX,
            originY,
            originZ,
            eventsBuffer,
            _unifiedField,
            _fluxBus,
            scanRadius,
            scanHeight);
    }

    /// <summary>
    /// Overload accepting explicit <see cref="UnifiedPotentialField"/> and <see cref="CausalFluxBus"/>
    /// instances for deterministic coupling with zero steady-state heap allocations.
    /// </summary>
    public static int ScanAndExecuteCaveIns(
        VoxelWorld world,
        int originX, int originY, int originZ,
        Span<DfCaveInEvent> eventsBuffer,
        UnifiedPotentialField? unifiedField,
        CausalFluxBus? fluxBus,
        int scanRadius = 8,
        int scanHeight = 16)
    {
        var buffers = ScanBuffers.Value!;

        int minX = originX - scanRadius;
        int maxX = originX + scanRadius;
        int minZ = originZ - scanRadius;
        int maxZ = originZ + scanRadius;
        int minY = Math.Max(-96, originY - 2);
        int maxY = Math.Max(minY, originY + scanHeight);

        int sx = Math.Max(1, maxX - minX + 1);
        int sy = Math.Max(1, maxY - minY + 1);
        int sz = Math.Max(1, maxZ - minZ + 1);
        int totalVoxels = sx * sy * sz;

        if (totalVoxels <= 0)
        {
            return 0;
        }

        if (totalVoxels > buffers.Distances.Capacity)
        {
            // Bounding box exceeds buffer capacity; clamp height
            sy = buffers.Distances.Capacity / (sx * sz);
            maxY = minY + sy - 1;
            totalVoxels = sx * sy * sz;
        }

        buffers.Distances.AsSpan().Slice(0, totalVoxels).Fill(-1);

        int head = 0;
        int tail = 0;

        // 1. Seed Multi-Source BFS with all directly grounded or border-supported blocks
        for (int lx = 0; lx < sx; lx++)
        {
            int wx = minX + lx;
            bool isBorderX = (lx == 0 || lx == sx - 1);

            for (int lz = 0; lz < sz; lz++)
            {
                int wz = minZ + lz;
                bool isBorderZ = (lz == 0 || lz == sz - 1);

                for (int ly = 0; ly < sy; ly++)
                {
                    int wy = minY + ly;
                    var voxel = world.GetVoxel(wx, wy, wz);
                    if (voxel.IsAir)
                    {
                        continue;
                    }

                    bool grounded = IsColumnGrounded(world, wx, wy, wz);

                    // Border blocks that continue into solid ground outside the scan box are treated as supported
                    // (soil cannot cantilever horizontally across box borders when unsupported beneath).
                    if (!grounded && (isBorderX || isBorderZ) && MaterialRegistry.GetCategory(voxel.Material) != MaterialCategory.Soil)
                    {
                        int checkX = lx == 0 ? wx - 1 : lx == sx - 1 ? wx + 1 : wx;
                        int checkZ = lz == 0 ? wz - 1 : lz == sz - 1 ? wz + 1 : wz;
                        var neighbor = world.GetVoxel(checkX, wy, checkZ);
                        if (!neighbor.IsAir && IsColumnGrounded(world, checkX, wy, checkZ))
                        {
                            grounded = true;
                        }
                    }

                    if (grounded)
                    {
                        int idx = (lx * sy + ly) * sz + lz;
                        buffers.Distances[idx] = 0;
                        buffers.QueueX[tail] = (short)lx;
                        buffers.QueueY[tail] = (short)ly;
                        buffers.QueueZ[tail] = (short)lz;
                        tail++;
                    }
                }
            }
        }

        // 2. Multi-source BFS propagation
        while (head < tail)
        {
            int cx = buffers.QueueX[head];
            int cy = buffers.QueueY[head];
            int cz = buffers.QueueZ[head];
            int cIdx = (cx * sy + cy) * sz + cz;
            short dist = buffers.Distances[cIdx];
            head++;

            for (int dir = 0; dir < 6; dir++)
            {
                int nx = cx + (dir == 0 ? 1 : dir == 1 ? -1 : 0);
                int ny = cy + (dir == 2 ? 1 : dir == 3 ? -1 : 0);
                int nz = cz + (dir == 4 ? 1 : dir == 5 ? -1 : 0);

                if (nx >= 0 && nx < sx && ny >= 0 && ny < sy && nz >= 0 && nz < sz)
                {
                    int nIdx = (nx * sy + ny) * sz + nz;
                    if (buffers.Distances[nIdx] == -1)
                    {
                        int nwx = minX + nx;
                        int nwy = minY + ny;
                        int nwz = minZ + nz;
                        var nv = world.GetVoxel(nwx, nwy, nwz);
                        if (!nv.IsAir)
                        {
                            buffers.Distances[nIdx] = (short)(dist + 1);
                            buffers.QueueX[tail] = (short)nx;
                            buffers.QueueY[tail] = (short)ny;
                            buffers.QueueZ[tail] = (short)nz;
                            tail++;
                        }
                    }
                }
            }
        }

        // 3. Identify all unsupported / floating blocks in the volume
        int collapsingCount = 0;
        for (int ly = 0; ly < sy; ly++)
        {
            int wy = minY + ly;
            for (int lx = 0; lx < sx; lx++)
            {
                int wx = minX + lx;
                for (int lz = 0; lz < sz; lz++)
                {
                    int wz = minZ + lz;
                    int idx = (lx * sy + ly) * sz + lz;
                    var voxel = world.GetVoxel(wx, wy, wz);
                    if (voxel.IsAir)
                    {
                        continue;
                    }

                    short dist = buffers.Distances[idx];
                    float maxSpan = CalculateMaxUnsupportedSpan(voxel.Material);

                    bool hasUnifiedCell = false;
                    UnifiedCellState unifiedCell = default;
                    if (unifiedField != null)
                    {
                        hasUnifiedCell = unifiedField.TryGetCell(wx, wy, wz, out unifiedCell);
                        if (hasUnifiedCell)
                        {
                            maxSpan = ComputeStressAdjustedMaxSpan(voxel.Material, maxSpan, in unifiedCell);
                        }
                    }

                    // Unreached (floating) or distance exceeds cantilever beam max span
                    if (dist == -1 || (float)dist > maxSpan)
                    {
                        if (collapsingCount < buffers.Collapsing.Capacity)
                        {
                            buffers.Collapsing[collapsingCount++] = new CollapsingVoxelRecord(wx, wy, wz, voxel.Material);
                        }
                    }
                    else if (unifiedField != null && dist > 0)
                    {
                        float cantileverStressPa = ComputeCantileverStressPa(voxel.Material, dist);
                        if (hasUnifiedCell)
                        {
                            if (cantileverStressPa > unifiedCell.ElasticStressPa)
                            {
                                unifiedCell.ElasticStressPa = cantileverStressPa;
                                unifiedField.SetCell(wx, wy, wz, in unifiedCell);
                            }
                        }
                        else
                        {
                            UnifiedCellState newCell = UnifiedCellState.CreateDefault();
                            newCell.MaterialIdRaw = (ushort)voxel.Material;
                            newCell.Flags |= (ushort)UnifiedCellFlags.Solid;
                            newCell.ElasticStressPa = cantileverStressPa;
                            unifiedField.SetCell(wx, wy, wz, in newCell);
                        }
                    }
                }
            }
        }

        if (collapsingCount == 0)
        {
            return 0;
        }

        // 4. Sort collapsing blocks by Y ascending (lowest Y falls and settles first)
        buffers.Collapsing.AsSpan().Slice(0, collapsingCount).Sort();

        // 5. Execute Cave-In Collapses & Debris Placement
        int eventsWritten = 0;
        double sumCollapseX = 0.0;
        double sumCollapseY = 0.0;
        double sumCollapseZ = 0.0;
        float totalCollapseEnergyJ = 0.0f;
        int collapsedForFlux = 0;

        for (int i = 0; i < collapsingCount; i++)
        {
            var item = buffers.Collapsing[i];
            var currentVoxel = world.GetVoxel(item.X, item.Y, item.Z);
            if (currentVoxel.IsAir)
            {
                continue;
            }

            // Find floor below falling block
            int floorY = item.Y - 1;
            while (floorY > 0 && world.GetVoxel(item.X, floorY, item.Z).IsAir)
            {
                floorY--;
            }

            int landingY = floorY + 1;
            if (landingY >= item.Y)
            {
                continue; // Already supported on floor
            }

            float fallHeight = (float)(item.Y - landingY);
            var props = MaterialRegistry.GetProperties(item.Material);
            float massKg = MathF.Max(100.0f, props.SolidDensity);
            float impactVelocity = MathF.Sqrt(2.0f * EarthGravity * MathF.Max(1.0f, fallHeight));
            float kineticEnergy = 0.5f * massKg * impactVelocity * impactVelocity;

            // Remove from ceiling / floating location
            UnifiedPotentialField.CommitConservativeVoxelSet(world, item.X, item.Y, item.Z, Voxel.Air, unifiedField);

            // Compute impact shatter strain & gravel fragmentation continuously from kinetic energy vs ImpactFracture
            float fractureRefJ = MathF.Max(1000.0f, props.ImpactFracture * 4.0f);
            float shatter01 = Math.Clamp(kineticEnergy / fractureRefJ, 0.15f, 1.0f);
            var impactSliders = new VoxelSliderVector(
                currentVoxel.Sliders.MoistureSlider,
                floraGrowth01: 0.0f,
                aggregateGravel01: Math.Clamp(currentVoxel.Sliders.AggregateGravelSlider + (shatter01 * 0.75f), 0.0f, 1.0f),
                strain01: MathF.Max(currentVoxel.Sliders.StrainNormalized, shatter01),
                siltLevel03: currentVoxel.Sliders.MudSiltLevel);

            // Place physically fractured impact debris at floor level
            UnifiedPotentialField.CommitConservativeVoxelSet(
                world,
                item.X,
                landingY,
                item.Z,
                Voxel.CreateSolid(item.Material, currentVoxel.TemperatureK, currentVoxel.Bioluminescence, impactSliders),
                unifiedField);

            if (unifiedField != null)
            {
                if (unifiedField.TryGetCell(item.X, item.Y, item.Z, out UnifiedCellState originCell))
                {
                    originCell.ElasticStressPa = 0.0f;
                    originCell.FractureDamage01 = 1.0f;
                    originCell.Flags = (ushort)((originCell.Flags | (ushort)UnifiedCellFlags.Fractured) & ~(ushort)UnifiedCellFlags.Solid);
                    unifiedField.SetCell(item.X, item.Y, item.Z, in originCell);
                }

                unifiedField.AddElasticStress(
                    item.X,
                    landingY,
                    item.Z,
                    kineticEnergy,
                    shatter01,
                    Math.Clamp(impactVelocity * 0.1f, 0.0f, 10.0f));
            }

            sumCollapseX += item.X;
            sumCollapseY += item.Y;
            sumCollapseZ += item.Z;
            totalCollapseEnergyJ += kineticEnergy;
            collapsedForFlux++;

            if (eventsWritten < eventsBuffer.Length)
            {
                eventsBuffer[eventsWritten++] = new DfCaveInEvent(
                    item.X, item.Y, item.Z,
                    (ushort)item.Material,
                    kineticEnergy,
                    triggeredCollapse: true,
                    impactY: landingY
                );
            }
        }

        if (fluxBus != null && collapsedForFlux > 0)
        {
            Vector3 centroid = new(
                (float)(sumCollapseX / collapsedForFlux),
                (float)(sumCollapseY / collapsedForFlux),
                (float)(sumCollapseZ / collapsedForFlux));
            float mag = Math.Clamp(MathF.Log10(MathF.Max(10.0f, totalCollapseEnergyJ)) * 0.45f, 0.35f, 6.0f);
            float radiusM = Math.Clamp(scanRadius * 1.5f, 8.0f, 48.0f);
            ulong emitTick = unifiedField != null ? unifiedField.CurrentMicroTick : 0UL;
            fluxBus.Emit(CausalFluxQuantum.Create(
                centroid,
                mag,
                radiusM,
                emitTick,
                CausalFluxKind.StructuralCaveIn,
                sourcePillarId: 3));
        }

        return eventsWritten;
    }

    private sealed class CollapsingComparer : System.Collections.Generic.IComparer<CollapsingVoxelRecord>
    {
        public static readonly CollapsingComparer Instance = new();
        public int Compare(CollapsingVoxelRecord a, CollapsingVoxelRecord b) => a.Y.CompareTo(b.Y);
    }
}
