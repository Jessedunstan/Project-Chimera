using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.HollowEarthRadial;

/// <summary>
/// Unmanaged radial cave-in event emitted by <see cref="RadialStructuralScanner"/>
/// when an unsupported overhang or floating island collapses radially outward along <see cref="GravityDirection"/>.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct RadialCaveInEvent : IEquatable<RadialCaveInEvent>
{
    public readonly int X;
    public readonly int Y;
    public readonly int Z;
    public readonly int ImpactX;
    public readonly int ImpactY;
    public readonly int ImpactZ;
    public readonly ushort MaterialCode;
    public readonly float KineticEnergyJoules;
    public readonly float FallDistanceMeters;
    public readonly Vector3 GravityDirection;
    public readonly bool TriggeredCollapse;

    public RadialCaveInEvent(
        int x,
        int y,
        int z,
        int impactX,
        int impactY,
        int impactZ,
        ushort materialCode,
        float kineticEnergyJoules,
        float fallDistanceMeters,
        Vector3 gravityDirection,
        bool triggeredCollapse)
    {
        X = x;
        Y = y;
        Z = z;
        ImpactX = impactX;
        ImpactY = impactY;
        ImpactZ = impactZ;
        MaterialCode = materialCode;
        KineticEnergyJoules = kineticEnergyJoules;
        FallDistanceMeters = fallDistanceMeters;
        GravityDirection = gravityDirection;
        TriggeredCollapse = triggeredCollapse;
    }

    public bool Equals(RadialCaveInEvent other) =>
        X == other.X &&
        Y == other.Y &&
        Z == other.Z &&
        ImpactX == other.ImpactX &&
        ImpactY == other.ImpactY &&
        ImpactZ == other.ImpactZ &&
        MaterialCode == other.MaterialCode &&
        TriggeredCollapse == other.TriggeredCollapse &&
        FallDistanceMeters.Equals(other.FallDistanceMeters);

    public override bool Equals(object? obj) => obj is RadialCaveInEvent other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(X, Y, Z, ImpactX, ImpactY, ImpactZ, MaterialCode);
}

/// <summary>
/// Pure C# radial structural integrity &amp; cave-in scanner adapting <see cref="DfStructuralIntegrityScanner"/>
/// (<c>CalculateMaxUnsupportedSpan</c>, <see cref="DfMaterialTensor"/>, <c>No-Floating-Blocks</c> invariant)
/// to 360-degree Hollow Earth spherical geometry.
/// Anchors solid voxels at the outer crust (<c>r &gt;= OuterAnchorRadius</c> or <see cref="MaterialId.RockSlade"/>),
/// propagates radial and tangential BFS support using preallocated buffers, and collapses floating islands
/// and over-span cantilevers radially outward along <c>gDir = normalize(pos - sphereCenter)</c>.
/// Zero steady-state GC allocations.
/// </summary>
public sealed class RadialStructuralScanner
{
    public const float EarthGravity = DfStructuralIntegrityScanner.EarthGravity;

    private static readonly int[] DirX = { 1, -1, 0, 0, 0, 0 };
    private static readonly int[] DirY = { 0, 0, 1, -1, 0, 0 };
    private static readonly int[] DirZ = { 0, 0, 0, 0, 1, -1 };

    public Vector3 SphereCenter { get; }
    public float OuterAnchorRadius { get; }
    public int OriginX { get; }
    public int OriginY { get; }
    public int OriginZ { get; }
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }
    public int TotalCapacity { get; }

    public int TotalCollapsedVoxels { get; private set; }
    public int LastScanCollapsedCount { get; private set; }

    private readonly Voxel[] _voxelGrid;
    private readonly short[] _distances;
    private readonly int[] _queue;
    private readonly CollapsingVoxelRecord[] _collapsing;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private readonly struct CollapsingVoxelRecord
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Z;
        public readonly int LocalIdx;
        public readonly float RadialDistSq;
        public readonly MaterialId Material;

        public CollapsingVoxelRecord(int x, int y, int z, int localIdx, float radialDistSq, MaterialId material)
        {
            X = x;
            Y = y;
            Z = z;
            LocalIdx = localIdx;
            RadialDistSq = radialDistSq;
            Material = material;
        }
    }

    /// <summary>
    /// Creates a scanner sized to cover the carved hollow sphere described by <paramref name="config"/>.
    /// </summary>
    public RadialStructuralScanner(in HollowSphereConfig config, int padding = 2)
        : this(
            config.SphereCenter,
            MathF.Max(config.InnerRadius + 1.0f, config.OuterRadius - config.BedrockLayerThickness),
            (int)MathF.Floor(config.SphereCenter.X - config.OuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Y - config.OuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Z - config.OuterRadius - padding),
            ComputeAxisSpan(config.SphereCenter.X, config.OuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Y, config.OuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Z, config.OuterRadius, padding))
    {
    }

    /// <summary>
    /// Creates a scanner over explicit bounded world coordinates and anchor radius.
    /// </summary>
    public RadialStructuralScanner(
        Vector3 sphereCenter,
        float outerAnchorRadius,
        int originX,
        int originY,
        int originZ,
        int sizeX,
        int sizeY,
        int sizeZ,
        int maxCollapsingPerScan = 65536)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeX), "Scan dimensions must be strictly positive.");
        }

        SphereCenter = sphereCenter;
        OuterAnchorRadius = MathF.Max(1.0f, outerAnchorRadius);
        OriginX = originX;
        OriginY = originY;
        OriginZ = originZ;
        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        long totalLong = (long)sizeX * sizeY * sizeZ;
        if (totalLong <= 0 || totalLong > int.MaxValue / 2)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeX), "Grid capacity exceeds supported array bounds.");
        }

        TotalCapacity = (int)totalLong;
        _voxelGrid = new Voxel[TotalCapacity];
        _distances = new short[TotalCapacity];
        _queue = new int[TotalCapacity];
        _collapsing = new CollapsingVoxelRecord[Math.Clamp(maxCollapsingPerScan, 1024, TotalCapacity)];
    }

    private static int ComputeAxisSpan(float centerAxis, float outerRadius, int padding)
    {
        int min = (int)MathF.Floor(centerAxis - outerRadius - padding);
        int max = (int)MathF.Ceiling(centerAxis + outerRadius + padding);
        return Math.Max(1, max - min + 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateMaxUnsupportedSpan(in DfMaterialTensor rock, float beamThicknessMeters = 1.0f) =>
        DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(in rock, beamThicknessMeters);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateMaxUnsupportedSpan(MaterialId materialId, float beamThicknessMeters = 1.0f) =>
        DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(materialId, beamThicknessMeters);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeRadialGravityDirection(Vector3 worldPos, Vector3 sphereCenter)
    {
        Vector3 offset = worldPos - sphereCenter;
        float lenSq = offset.LengthSquared();
        return lenSq > 1e-8f ? offset / MathF.Sqrt(lenSq) : Vector3.UnitX;
    }

    /// <summary>
    /// Checks whether a solid voxel at (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>)
    /// has an unbroken solid radial column outward along <c>+gDir</c> to <see cref="OuterAnchorRadius"/>
    /// or <see cref="MaterialId.RockSlade"/> bedrock. Allocates 0 bytes.
    /// </summary>
    public bool IsRadiallyGrounded(IVoxelVolume world, int worldX, int worldY, int worldZ)
    {
        ArgumentNullException.ThrowIfNull(world);
        Voxel start = world.GetVoxel(worldX, worldY, worldZ);
        if (!start.IsSolid)
        {
            return false;
        }

        if (start.Material == MaterialId.RockSlade)
        {
            return true;
        }

        Vector3 startCenter = new(worldX + 0.5f, worldY + 0.5f, worldZ + 0.5f);
        float startR = (startCenter - SphereCenter).Length();
        if (startR >= OuterAnchorRadius)
        {
            return true;
        }

        Vector3 gDir = ComputeRadialGravityDirection(startCenter, SphereCenter);
        return RayMarchRadiallyGrounded(world, useGrid: false, 0, 0, 0, 0, 0, 0, worldX, worldY, worldZ, gDir);
    }

    /// <summary>
    /// Scans the full configured hollow sphere bounding box for floating islands and cantilever overhangs
    /// exceeding <c>MaxUnsupportedSpan</c>, collapsing unsupported blocks radially outward onto the shell.
    /// Zero steady-state GC allocations.
    /// </summary>
    public int ScanAndCollapse(VoxelWorld world, Span<RadialCaveInEvent> eventsBuffer)
    {
        ArgumentNullException.ThrowIfNull(world);
        return ScanAndCollapseCore(
            world,
            OriginX,
            OriginY,
            OriginZ,
            SizeX,
            SizeY,
            SizeZ,
            useBorderAnchors: false,
            eventsBuffer);
    }

    /// <summary>
    /// Scans a bounded cubic sub-region centered on (<paramref name="originX"/>, <paramref name="originY"/>, <paramref name="originZ"/>)
    /// with half-extent <paramref name="scanRadius"/> using preallocated buffers, collapsing unsupported blocks
    /// radially outward along <c>gDir</c>. Zero steady-state GC allocations.
    /// </summary>
    public int ScanAndCollapse(
        VoxelWorld world,
        int originX,
        int originY,
        int originZ,
        int scanRadius,
        Span<RadialCaveInEvent> eventsBuffer)
    {
        ArgumentNullException.ThrowIfNull(world);
        int r = Math.Max(1, scanRadius);
        int sx = (r * 2) + 1;
        int sy = (r * 2) + 1;
        int sz = (r * 2) + 1;

        while ((long)sx * sy * sz > TotalCapacity && r > 1)
        {
            r--;
            sx = (r * 2) + 1;
            sy = (r * 2) + 1;
            sz = (r * 2) + 1;
        }

        return ScanAndCollapseCore(
            world,
            originX - r,
            originY - r,
            originZ - r,
            sx,
            sy,
            sz,
            useBorderAnchors: true,
            eventsBuffer);
    }

    private int ScanAndCollapseCore(
        VoxelWorld world,
        int minX,
        int minY,
        int minZ,
        int sx,
        int sy,
        int sz,
        bool useBorderAnchors,
        Span<RadialCaveInEvent> eventsBuffer)
    {
        int total = sx * sy * sz;
        if (total <= 0 || total > TotalCapacity)
        {
            LastScanCollapsedCount = 0;
            return 0;
        }

        world.CopyVoxelRegion(minX, minY, minZ, sx, sy, sz, _voxelGrid.AsSpan(0, total), out _);
        _distances.AsSpan(0, total).Fill(-1);

        int head = 0;
        int tail = 0;

        // 1. Multi-source BFS seeding: outer crust anchors, RockSlade bedrock, and directly radially grounded blocks.
        for (int dz = 0; dz < sz; dz++)
        {
            int wz = minZ + dz;
            bool isBorderZ = dz == 0 || dz == sz - 1;
            int zBase = dz * sy;

            for (int dy = 0; dy < sy; dy++)
            {
                int wy = minY + dy;
                bool isBorderY = dy == 0 || dy == sy - 1;
                int rowBase = (zBase + dy) * sx;

                for (int dx = 0; dx < sx; dx++)
                {
                    int idx = rowBase + dx;
                    Voxel v = _voxelGrid[idx];
                    if (!v.IsSolid)
                    {
                        continue;
                    }

                    int wx = minX + dx;
                    Vector3 centerPos = new(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                    float rSq = (centerPos - SphereCenter).LengthSquared();

                    bool grounded = v.Material == MaterialId.RockSlade ||
                                    rSq >= (OuterAnchorRadius * OuterAnchorRadius);

                    if (!grounded)
                    {
                        Vector3 gDir = ComputeRadialGravityDirection(centerPos, SphereCenter);
                        grounded = RayMarchRadiallyGrounded(
                            world,
                            useGrid: true,
                            minX, minY, minZ,
                            sx, sy, sz,
                            wx, wy, wz,
                            gDir);
                    }

                    if (!grounded && useBorderAnchors)
                    {
                        bool isBorderX = dx == 0 || dx == sx - 1;
                        if (isBorderX || isBorderY || isBorderZ)
                        {
                            int checkX = dx == 0 ? wx - 1 : (dx == sx - 1 ? wx + 1 : wx);
                            int checkY = dy == 0 ? wy - 1 : (dy == sy - 1 ? wy + 1 : wy);
                            int checkZ = dz == 0 ? wz - 1 : (dz == sz - 1 ? wz + 1 : wz);
                            if (IsRadiallyGrounded(world, checkX, checkY, checkZ))
                            {
                                grounded = true;
                            }
                        }
                    }

                    if (grounded)
                    {
                        _distances[idx] = 0;
                        _queue[tail++] = idx;
                    }
                }
            }
        }

        // 2. Propagate structural support inward and tangentially across solid 6-neighbors.
        int planeStride = sx * sy;
        while (head < tail)
        {
            int cIdx = _queue[head++];
            short dist = _distances[cIdx];

            int dz = cIdx / planeStride;
            int rem = cIdx - (dz * planeStride);
            int dy = rem / sx;
            int dx = rem - (dy * sx);

            for (int dir = 0; dir < 6; dir++)
            {
                int nx = dx + DirX[dir];
                int ny = dy + DirY[dir];
                int nz = dz + DirZ[dir];
                if ((uint)nx >= (uint)sx || (uint)ny >= (uint)sy || (uint)nz >= (uint)sz)
                {
                    continue;
                }

                int nIdx = nx + sx * (ny + sy * nz);
                if (_distances[nIdx] == -1 && _voxelGrid[nIdx].IsSolid)
                {
                    _distances[nIdx] = (short)(dist + 1);
                    _queue[tail++] = nIdx;
                }
            }
        }

        // 3. Collect unsupported voxels (floating islands or cantilever spans > MaxUnsupportedSpan).
        int collapsingCount = 0;
        float anchorRSq = OuterAnchorRadius * OuterAnchorRadius;

        for (int dz = 0; dz < sz; dz++)
        {
            int wz = minZ + dz;
            int zBase = dz * sy;
            for (int dy = 0; dy < sy; dy++)
            {
                int wy = minY + dy;
                int rowBase = (zBase + dy) * sx;
                for (int dx = 0; dx < sx; dx++)
                {
                    int idx = rowBase + dx;
                    Voxel v = _voxelGrid[idx];
                    if (!v.IsSolid || v.Material == MaterialId.RockSlade)
                    {
                        continue;
                    }

                    int wx = minX + dx;
                    Vector3 centerPos = new(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                    float rSq = (centerPos - SphereCenter).LengthSquared();
                    if (rSq >= anchorRSq)
                    {
                        continue;
                    }

                    short dist = _distances[idx];
                    float maxSpan = CalculateMaxUnsupportedSpan(v.Material);
                    if (dist == -1 || (float)dist > maxSpan)
                    {
                        if (collapsingCount < _collapsing.Length)
                        {
                            _collapsing[collapsingCount++] = new CollapsingVoxelRecord(wx, wy, wz, idx, rSq, v.Material);
                        }
                    }
                }
            }
        }

        if (collapsingCount == 0)
        {
            LastScanCollapsedCount = 0;
            return 0;
        }

        // 4. Sort collapsing voxels by radial distance descending (outermost falls & settles first).
        SortCollapsingByRadiusDescending(_collapsing.AsSpan(0, collapsingCount));

        // 5. Collapse unsupported voxels radially outward along +gDir onto the shell.
        int eventsWritten = 0;
        int collapsedTotal = 0;

        for (int i = 0; i < collapsingCount; i++)
        {
            CollapsingVoxelRecord item = _collapsing[i];
            Voxel currentVoxel = _voxelGrid[item.LocalIdx];
            if (!currentVoxel.IsSolid)
            {
                continue;
            }

            Vector3 startCenter = new(item.X + 0.5f, item.Y + 0.5f, item.Z + 0.5f);
            Vector3 gDir = ComputeRadialGravityDirection(startCenter, SphereCenter);

            if (!FindRadialLandingVoxel(
                world,
                minX, minY, minZ,
                sx, sy, sz,
                item.X, item.Y, item.Z,
                gDir,
                out int landX,
                out int landY,
                out int landZ))
            {
                continue;
            }

            if (landX == item.X && landY == item.Y && landZ == item.Z)
            {
                continue;
            }

            Vector3 delta = new(landX - item.X, landY - item.Y, landZ - item.Z);
            float fallDistanceMeters = MathF.Max(0.0f, Vector3.Dot(delta, gDir));
            if (fallDistanceMeters <= 0.0f)
            {
                fallDistanceMeters = delta.Length();
            }

            RawMaterialProperties props = MaterialRegistry.GetProperties(item.Material);
            float massKg = MathF.Max(100.0f, props.SolidDensity);
            float impactVelocity = MathF.Sqrt(2.0f * EarthGravity * MathF.Max(1.0f, fallDistanceMeters));
            float kineticEnergy = 0.5f * massKg * impactVelocity * impactVelocity;

            float fractureRefJ = MathF.Max(1000.0f, props.ImpactFracture * 4.0f);
            float shatter01 = Math.Clamp(kineticEnergy / fractureRefJ, 0.15f, 1.0f);
            var impactSliders = new VoxelSliderVector(
                currentVoxel.Sliders.MoistureSlider,
                floraGrowth01: 0.0f,
                aggregateGravel01: Math.Clamp(currentVoxel.Sliders.AggregateGravelSlider + (shatter01 * 0.75f), 0.0f, 1.0f),
                strain01: MathF.Max(currentVoxel.Sliders.StrainNormalized, shatter01),
                siltLevel03: currentVoxel.Sliders.MudSiltLevel);

            Voxel debrisVoxel = Voxel.CreateSolid(
                item.Material,
                currentVoxel.TemperatureK,
                currentVoxel.Bioluminescence,
                impactSliders);

            _voxelGrid[item.LocalIdx] = Voxel.Air;
            world.SetVoxel(item.X, item.Y, item.Z, Voxel.Air);

            int landDx = landX - minX;
            int landDy = landY - minY;
            int landDz = landZ - minZ;
            if ((uint)landDx < (uint)sx && (uint)landDy < (uint)sy && (uint)landDz < (uint)sz)
            {
                int landIdx = landDx + sx * (landDy + sy * landDz);
                _voxelGrid[landIdx] = debrisVoxel;
            }
            world.SetVoxel(landX, landY, landZ, in debrisVoxel);

            collapsedTotal++;
            TotalCollapsedVoxels++;

            if (eventsWritten < eventsBuffer.Length)
            {
                eventsBuffer[eventsWritten++] = new RadialCaveInEvent(
                    item.X,
                    item.Y,
                    item.Z,
                    landX,
                    landY,
                    landZ,
                    (ushort)item.Material,
                    kineticEnergy,
                    fallDistanceMeters,
                    gDir,
                    triggeredCollapse: true);
            }
        }

        LastScanCollapsedCount = collapsedTotal;
        return eventsWritten;
    }

    private bool RayMarchRadiallyGrounded(
        IVoxelVolume world,
        bool useGrid,
        int minX, int minY, int minZ,
        int sx, int sy, int sz,
        int startX, int startY, int startZ,
        Vector3 gDir)
    {
        int vx = startX;
        int vy = startY;
        int vz = startZ;

        InitDda(gDir, out int stepX, out int stepY, out int stepZ,
            out float tMaxX, out float tMaxY, out float tMaxZ,
            out float tDeltaX, out float tDeltaY, out float tDeltaZ);

        float anchorRSq = OuterAnchorRadius * OuterAnchorRadius;
        int maxSteps = (int)MathF.Ceiling(OuterAnchorRadius * 2.0f) + 16;

        for (int s = 0; s < maxSteps; s++)
        {
            StepDda(ref vx, ref vy, ref vz, stepX, stepY, stepZ,
                ref tMaxX, ref tMaxY, ref tMaxZ, tDeltaX, tDeltaY, tDeltaZ);

            Voxel nv = ReadVoxel(world, useGrid, minX, minY, minZ, sx, sy, sz, vx, vy, vz);
            if (!nv.IsSolid)
            {
                return false;
            }

            if (nv.Material == MaterialId.RockSlade)
            {
                return true;
            }

            Vector3 c = new(vx + 0.5f, vy + 0.5f, vz + 0.5f);
            if ((c - SphereCenter).LengthSquared() >= anchorRSq)
            {
                return true;
            }
        }

        return false;
    }

    private bool FindRadialLandingVoxel(
        IVoxelVolume world,
        int minX, int minY, int minZ,
        int sx, int sy, int sz,
        int startX, int startY, int startZ,
        Vector3 gDir,
        out int landX,
        out int landY,
        out int landZ)
    {
        int vx = startX;
        int vy = startY;
        int vz = startZ;
        landX = startX;
        landY = startY;
        landZ = startZ;

        InitDda(gDir, out int stepX, out int stepY, out int stepZ,
            out float tMaxX, out float tMaxY, out float tMaxZ,
            out float tDeltaX, out float tDeltaY, out float tDeltaZ);

        float maxRSq = (OuterAnchorRadius + 16.0f) * (OuterAnchorRadius + 16.0f);
        int maxSteps = (int)MathF.Ceiling(OuterAnchorRadius * 2.0f) + 24;

        for (int s = 0; s < maxSteps; s++)
        {
            StepDda(ref vx, ref vy, ref vz, stepX, stepY, stepZ,
                ref tMaxX, ref tMaxY, ref tMaxZ, tDeltaX, tDeltaY, tDeltaZ);

            Vector3 c = new(vx + 0.5f, vy + 0.5f, vz + 0.5f);
            if ((c - SphereCenter).LengthSquared() > maxRSq)
            {
                return false;
            }

            Voxel nv = ReadVoxel(world, useGrid: true, minX, minY, minZ, sx, sy, sz, vx, vy, vz);
            if (nv.IsSolid)
            {
                return true;
            }

            landX = vx;
            landY = vy;
            landZ = vz;
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Voxel ReadVoxel(
        IVoxelVolume world,
        bool useGrid,
        int minX, int minY, int minZ,
        int sx, int sy, int sz,
        int wx, int wy, int wz)
    {
        if (useGrid)
        {
            int dx = wx - minX;
            int dy = wy - minY;
            int dz = wz - minZ;
            if ((uint)dx < (uint)sx && (uint)dy < (uint)sy && (uint)dz < (uint)sz)
            {
                return _voxelGrid[dx + sx * (dy + sy * dz)];
            }
        }

        return world.GetVoxel(wx, wy, wz);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void InitDda(
        Vector3 dir,
        out int stepX, out int stepY, out int stepZ,
        out float tMaxX, out float tMaxY, out float tMaxZ,
        out float tDeltaX, out float tDeltaY, out float tDeltaZ)
    {
        if (MathF.Abs(dir.X) > 1e-6f)
        {
            stepX = dir.X > 0.0f ? 1 : -1;
            tDeltaX = MathF.Abs(1.0f / dir.X);
            tMaxX = 0.5f * tDeltaX;
        }
        else
        {
            stepX = 0;
            tDeltaX = float.PositiveInfinity;
            tMaxX = float.PositiveInfinity;
        }

        if (MathF.Abs(dir.Y) > 1e-6f)
        {
            stepY = dir.Y > 0.0f ? 1 : -1;
            tDeltaY = MathF.Abs(1.0f / dir.Y);
            tMaxY = 0.5f * tDeltaY;
        }
        else
        {
            stepY = 0;
            tDeltaY = float.PositiveInfinity;
            tMaxY = float.PositiveInfinity;
        }

        if (MathF.Abs(dir.Z) > 1e-6f)
        {
            stepZ = dir.Z > 0.0f ? 1 : -1;
            tDeltaZ = MathF.Abs(1.0f / dir.Z);
            tMaxZ = 0.5f * tDeltaZ;
        }
        else
        {
            stepZ = 0;
            tDeltaZ = float.PositiveInfinity;
            tMaxZ = float.PositiveInfinity;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StepDda(
        ref int vx, ref int vy, ref int vz,
        int stepX, int stepY, int stepZ,
        ref float tMaxX, ref float tMaxY, ref float tMaxZ,
        float tDeltaX, float tDeltaY, float tDeltaZ)
    {
        if (tMaxX <= tMaxY && tMaxX <= tMaxZ)
        {
            vx += stepX;
            tMaxX += tDeltaX;
        }
        else if (tMaxY <= tMaxZ)
        {
            vy += stepY;
            tMaxY += tDeltaY;
        }
        else
        {
            vz += stepZ;
            tMaxZ += tDeltaZ;
        }
    }

    private static void SortCollapsingByRadiusDescending(Span<CollapsingVoxelRecord> items)
    {
        if (items.Length <= 1)
        {
            return;
        }
        QuickSortDescending(items, 0, items.Length - 1);
    }

    private static void QuickSortDescending(Span<CollapsingVoxelRecord> items, int left, int right)
    {
        while (left < right)
        {
            if (right - left <= 16)
            {
                for (int i = left + 1; i <= right; i++)
                {
                    CollapsingVoxelRecord key = items[i];
                    int j = i - 1;
                    while (j >= left && items[j].RadialDistSq < key.RadialDistSq)
                    {
                        items[j + 1] = items[j];
                        j--;
                    }
                    items[j + 1] = key;
                }
                return;
            }

            int mid = left + ((right - left) >> 1);
            float pivot = items[mid].RadialDistSq;
            int iPtr = left;
            int jPtr = right;

            while (iPtr <= jPtr)
            {
                while (items[iPtr].RadialDistSq > pivot) iPtr++;
                while (items[jPtr].RadialDistSq < pivot) jPtr--;
                if (iPtr <= jPtr)
                {
                    (items[iPtr], items[jPtr]) = (items[jPtr], items[iPtr]);
                    iPtr++;
                    jPtr--;
                }
            }

            if (jPtr - left < right - iPtr)
            {
                if (left < jPtr) QuickSortDescending(items, left, jPtr);
                left = iPtr;
            }
            else
            {
                if (iPtr < right) QuickSortDescending(items, iPtr, right);
                right = jPtr;
            }
        }
    }
}
