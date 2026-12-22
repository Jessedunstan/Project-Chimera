using System;
using System.Runtime.InteropServices;
using System.Threading;
using Chimera.Core.Macro.Materials;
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
public static class DfStructuralIntegrityScanner
{
    public const float EarthGravity = 9.81f;

    // Fixed capacity buffer for multi-source BFS structural scanning (scaled for macro-structures & mega-trees)
    private const int MaxScanBufferSize = 65536;

    private static readonly ThreadLocal<StructuralScanBuffers> ScanBuffers = new(() => new StructuralScanBuffers(MaxScanBufferSize));

    private sealed class StructuralScanBuffers
    {
        public readonly short[] Distances;
        public readonly short[] QueueX;
        public readonly short[] QueueY;
        public readonly short[] QueueZ;
        public readonly CollapsingVoxelRecord[] Collapsing;

        public StructuralScanBuffers(int capacity)
        {
            Distances = new short[capacity];
            QueueX = new short[capacity];
            QueueY = new short[capacity];
            QueueZ = new short[capacity];
            Collapsing = new CollapsingVoxelRecord[8192];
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
        float density = MathF.Max(100.0f, rock.SolidDensity);
        float bendingKpa = MathF.Max(10.0f, rock.BendingFracture);
        float bendingPa = bendingKpa * 1000.0f; // Convert kPa to N/m^2

        float denominator = 3.0f * density * EarthGravity;
        float lSq = (bendingPa * beamThicknessMeters) / denominator;

        return MathF.Sqrt(MathF.Max(0.1f, lSq));
    }

    /// <summary>
    /// Computes the maximum safe unsupported overhang span from <see cref="MaterialId"/>.
    /// </summary>
    public static float CalculateMaxUnsupportedSpan(MaterialId materialId, float beamThicknessMeters = 1.0f)
    {
        if (materialId == MaterialId.None)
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
            if (voxel.Material == Chimera.Core.Macro.Materials.MaterialId.MalachorV &&
                checkY >= 90 && checkY <= 215 && dy <= 10)
            {
                return true; // Magnetically suspended by Malachor V diamagnetic anchor within load/altitude envelope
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

        if (totalVoxels > buffers.Distances.Length)
        {
            distanceToPillar = int.MaxValue;
            return false;
        }

        Array.Fill(buffers.Distances, (short)-1, 0, totalVoxels);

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

        if (totalVoxels > buffers.Distances.Length)
        {
            // Bounding box exceeds buffer capacity; clamp height
            sy = buffers.Distances.Length / (sx * sz);
            maxY = minY + sy - 1;
            totalVoxels = sx * sy * sz;
        }

        Array.Fill(buffers.Distances, (short)-1, 0, totalVoxels);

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
                    if (!grounded && (isBorderX || isBorderZ))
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

                    // Unreached (floating) or distance exceeds cantilever beam max span
                    if (dist == -1 || (float)dist > maxSpan)
                    {
                        if (collapsingCount < buffers.Collapsing.Length)
                        {
                            buffers.Collapsing[collapsingCount++] = new CollapsingVoxelRecord(wx, wy, wz, voxel.Material);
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
        buffers.Collapsing.AsSpan(0, collapsingCount).Sort();

        // 5. Execute Cave-In Collapses & Debris Placement
        int eventsWritten = 0;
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
            world.SetVoxel(item.X, item.Y, item.Z, Voxel.Air);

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
            world.SetVoxel(
                item.X,
                landingY,
                item.Z,
                Voxel.CreateSolid(item.Material, currentVoxel.TemperatureK, currentVoxel.Bioluminescence, impactSliders));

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

        return eventsWritten;
    }

    private sealed class CollapsingComparer : System.Collections.Generic.IComparer<CollapsingVoxelRecord>
    {
        public static readonly CollapsingComparer Instance = new();
        public int Compare(CollapsingVoxelRecord a, CollapsingVoxelRecord b) => a.Y.CompareTo(b.Y);
    }
}
