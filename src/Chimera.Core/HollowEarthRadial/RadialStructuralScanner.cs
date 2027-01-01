using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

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
/// Pure C# radial structural integrity &amp; cave-in scanner adapting <see cref="StonewrightIntegrityCheck"/>
/// (<c>CalculateMaxUnsupportedSpan</c>, <see cref="DfMaterialTensor"/>, <c>No-Floating-Blocks</c> invariant)
/// to 360-degree Hollow Earth spherical geometry.
/// Anchors solid voxels at the outer crust (<c>r &gt;= OuterAnchorRadius</c> or <see cref="MaterialId.RockSlade"/>),
/// propagates radial and tangential BFS support using preallocated buffers, and collapses floating islands
/// and over-span cantilevers radially outward along <c>gDir = normalize(pos - sphereCenter)</c>.
/// Zero steady-state GC allocations.
/// </summary>
public sealed class RadialStructuralScanner
{
    public const float EarthGravity = StonewrightIntegrityCheck.EarthGravity;
    public const int MaxLocalBoxRadius = 6;

    private static readonly int[] DirX = { 1, -1, 0, 0, 0, 0 };
    private static readonly int[] DirY = { 0, 0, 1, -1, 0, 0 };
    private static readonly int[] DirZ = { 0, 0, 0, 0, 1, -1 };

    public Vector3 SphereCenter { get; }
    public float GravitySign { get; }
    public bool AnchorAtInnerCore { get; }
    public float OuterAnchorRadius { get; }
    public float CoreAnchorRadius => OuterAnchorRadius;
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
    private readonly int[] _rootIndex;
    private readonly byte[] _archBridged;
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
    /// Creates a scanner sized to cover the carved hollow sphere described by <paramref name="config"/>
    /// (outward gravity <c>+1.0f</c>, anchored at outer crust).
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
            ComputeAxisSpan(config.SphereCenter.Z, config.OuterRadius, padding),
            gravitySign: 1.0f,
            anchorAtInnerCore: false)
    {
    }

    /// <summary>
    /// Creates a scanner sized to cover the spherical portal planetoid described by <paramref name="config"/>
    /// (inward gravity <c>-1.0f</c>, anchored at inner core <c>r &lt;= CoreAnchorRadius</c>).
    /// </summary>
    public RadialStructuralScanner(in PlanetoidConfig config, int padding = 2)
        : this(
            config.SphereCenter,
            config.HasSolidCore ? MathF.Max(2.0f, config.CoreRadius) : 3.0f,
            (int)MathF.Floor(config.SphereCenter.X - config.EffectiveOuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Y - config.EffectiveOuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Z - config.EffectiveOuterRadius - padding),
            ComputeAxisSpan(config.SphereCenter.X, config.EffectiveOuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Y, config.EffectiveOuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Z, config.EffectiveOuterRadius, padding),
            gravitySign: config.GravitySign,
            anchorAtInnerCore: true)
    {
    }

    /// <summary>
    /// Creates a scanner over explicit bounded world coordinates, anchor radius, and gravity direction.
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
        int maxCollapsingPerScan = 65536,
        float gravitySign = 1.0f,
        bool anchorAtInnerCore = false)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeX), "Scan dimensions must be strictly positive.");
        }

        SphereCenter = sphereCenter;
        GravitySign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
        AnchorAtInnerCore = anchorAtInnerCore || GravitySign < 0.0f;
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
        _rootIndex = new int[TotalCapacity];
        _archBridged = new byte[TotalCapacity];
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
        StonewrightIntegrityCheck.CalculateMaxUnsupportedSpan(in rock, beamThicknessMeters);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateMaxUnsupportedSpan(MaterialId materialId, float beamThicknessMeters = 1.0f) =>
        StonewrightIntegrityCheck.CalculateMaxUnsupportedSpan(materialId, beamThicknessMeters);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeRadialGravityDirection(Vector3 worldPos, Vector3 sphereCenter, float gravitySign = 1.0f)
    {
        float sign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
        Vector3 offset = worldPos - sphereCenter;
        float lenSq = offset.LengthSquared();
        return (lenSq > 1e-8f ? offset / MathF.Sqrt(lenSq) : Vector3.UnitX) * sign;
    }

    private readonly struct ScanGravityWell
    {
        public readonly Vector3 Center;
        public readonly float AnchorRadius;
        public readonly float GravitySign;
        public readonly bool AnchorAtInnerCore;

        public ScanGravityWell(Vector3 center, float anchorRadius, float gravitySign, bool anchorAtInnerCore)
        {
            Center = center;
            GravitySign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
            AnchorAtInnerCore = anchorAtInnerCore || GravitySign < 0.0f;
            AnchorRadius = MathF.Max(1.0f, anchorRadius);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsAnchoredAtRadiusSq(float rSq)
        {
            if (AnchorAtInnerCore)
            {
                return rSq <= AnchorRadius * AnchorRadius;
            }
            return rSq >= AnchorRadius * AnchorRadius;
        }
    }

    private ScanGravityWell DefaultWell => new(SphereCenter, OuterAnchorRadius, GravitySign, AnchorAtInnerCore);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsAnchoredAtRadiusSq(float rSq)
    {
        if (AnchorAtInnerCore)
        {
            // Strict gravitational core center (r <= 1.5m) or configured solid core radius.
            float coreR = OuterAnchorRadius;
            return rSq <= coreR * coreR;
        }
        return rSq >= OuterAnchorRadius * OuterAnchorRadius;
    }

    /// <summary>
    /// Checks whether a solid voxel at (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>)
    /// has an unbroken solid radial column along <c>+gDir</c> to the anchor crust/core
    /// or <see cref="MaterialId.RockSlade"/> bedrock. Allocates 0 bytes.
    /// </summary>
    public bool IsRadiallyGrounded(IVoxelVolume world, int worldX, int worldY, int worldZ) =>
        IsRadiallyGrounded(world, worldX, worldY, worldZ, DefaultWell);

    private static bool IsRadiallyGrounded(IVoxelVolume world, int worldX, int worldY, int worldZ, in ScanGravityWell well)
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
        float startRSq = (startCenter - well.Center).LengthSquared();
        if (!well.AnchorAtInnerCore && startRSq >= well.AnchorRadius * well.AnchorRadius)
        {
            return true;
        }
        if (well.AnchorAtInnerCore && startRSq <= 1.5f * 1.5f)
        {
            return true;
        }

        Vector3 gDir = ComputeRadialGravityDirection(startCenter, well.Center, well.GravitySign);
        return RayMarchRadiallyGroundedStatic(world, null, useGrid: false, 0, 0, 0, 0, 0, 0, worldX, worldY, worldZ, gDir, in well);
    }

    /// <summary>
    /// Scans the full configured hollow sphere bounding box for floating islands and cantilever overhangs
    /// exceeding <c>MaxUnsupportedSpan</c>, collapsing unsupported blocks radially outward onto the shell.
    /// Zero steady-state GC allocations.
    /// </summary>
    public int ScanAndCollapse(VoxelWorld world, Span<RadialCaveInEvent> eventsBuffer)
    {
        ArgumentNullException.ThrowIfNull(world);
        ScanGravityWell well = DefaultWell;
        return ScanAndCollapseCore(
            world,
            OriginX,
            OriginY,
            OriginZ,
            SizeX,
            SizeY,
            SizeZ,
            useBorderAnchors: false,
            in well,
            eventsBuffer);
    }

    /// <summary>
    /// Scans a bounded dirty-box sub-region centered on (<paramref name="originX"/>, <paramref name="originY"/>, <paramref name="originZ"/>)
    /// with radius clamped to <c>[1, 6]</c> (<see cref="MaxLocalBoxRadius"/>) around a recent mine, place, or fluid-breach event.
    /// Guarantees bounded &lt;1ms steady-state 60Hz tick execution with 0 bytes GC.
    /// </summary>
    public int ScanLocalBox(
        VoxelWorld world,
        int originX,
        int originY,
        int originZ,
        int scanRadius,
        Span<RadialCaveInEvent> eventsBuffer)
    {
        int clampedRadius = Math.Clamp(scanRadius, 1, MaxLocalBoxRadius);
        ScanGravityWell well = DefaultWell;
        return ScanLocalBoxCore(world, originX, originY, originZ, clampedRadius, in well, eventsBuffer);
    }

    /// <summary>
    /// Scans a bounded dirty-box sub-region (radius clamped to <c>[1, 6]</c>) using an explicit local gravity well
    /// (e.g., a floating planetoid inside the Hollow Earth cavity). Zero steady-state GC allocations.
    /// </summary>
    public int ScanLocalBox(
        VoxelWorld world,
        int originX,
        int originY,
        int originZ,
        int scanRadius,
        Vector3 localSphereCenter,
        float localAnchorRadius,
        float localGravitySign,
        bool localAnchorAtInnerCore,
        Span<RadialCaveInEvent> eventsBuffer)
    {
        int clampedRadius = Math.Clamp(scanRadius, 1, MaxLocalBoxRadius);
        var well = new ScanGravityWell(localSphereCenter, localAnchorRadius, localGravitySign, localAnchorAtInnerCore);
        return ScanLocalBoxCore(world, originX, originY, originZ, clampedRadius, in well, eventsBuffer);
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
        ScanGravityWell well = DefaultWell;
        return ScanLocalBoxCore(world, originX, originY, originZ, Math.Max(1, scanRadius), in well, eventsBuffer);
    }

    /// <summary>
    /// Validates arch connectivity and enforces zero floating stone/dirt blocks around carved cave entrances
    /// using bounded multi-pass stabilization. Returns <c>true</c> when the region stabilizes with zero
    /// remaining floating or unsupported blocks. Allocates 0 bytes.
    /// </summary>
    public bool ValidateArchConnectivity(
        VoxelWorld world,
        int originX,
        int originY,
        int originZ,
        int scanRadius,
        Span<RadialCaveInEvent> eventsBuffer,
        out int totalCollapsedEvents)
    {
        ArgumentNullException.ThrowIfNull(world);
        int clampedRadius = Math.Clamp(scanRadius, 1, MaxLocalBoxRadius);
        ScanGravityWell well = DefaultWell;
        totalCollapsedEvents = 0;

        for (int pass = 0; pass < 4; pass++)
        {
            Span<RadialCaveInEvent> remaining = totalCollapsedEvents < eventsBuffer.Length
                ? eventsBuffer.Slice(totalCollapsedEvents)
                : Span<RadialCaveInEvent>.Empty;
            int passEvents = ScanLocalBoxCore(world, originX, originY, originZ, clampedRadius, in well, remaining);
            totalCollapsedEvents += passEvents;
            if (LastScanCollapsedCount == 0)
            {
                return true;
            }
        }

        return LastScanCollapsedCount == 0;
    }

    private int ScanLocalBoxCore(
        VoxelWorld world,
        int originX,
        int originY,
        int originZ,
        int scanRadius,
        in ScanGravityWell well,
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
            in well,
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
        in ScanGravityWell well,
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
        _rootIndex.AsSpan(0, total).Fill(-1);
        _archBridged.AsSpan(0, total).Clear();

        int head = 0;
        int tail = 0;

        // 1. Multi-source BFS seeding: outer crust anchors, RockSlade bedrock, and directly radially grounded blocks.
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
                    if (!v.IsSolid)
                    {
                        continue;
                    }

                    int wx = minX + dx;
                    Vector3 centerPos = new(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                    float rSq = (centerPos - well.Center).LengthSquared();

                    bool grounded = v.Material == MaterialId.RockSlade ||
                                    (well.AnchorAtInnerCore ? rSq <= 1.5f * 1.5f : well.IsAnchoredAtRadiusSq(rSq));

                    if (!grounded)
                    {
                        Vector3 gDir = ComputeRadialGravityDirection(centerPos, well.Center, well.GravitySign);
                        grounded = RayMarchRadiallyGroundedStatic(
                            world,
                            _voxelGrid,
                            useGrid: true,
                            minX, minY, minZ,
                            sx, sy, sz,
                            wx, wy, wz,
                            gDir,
                            in well);
                    }

                    if (!grounded && useBorderAnchors && MaterialRegistry.GetCategory(v.Material) != MaterialCategory.Soil)
                    {
                        if ((dx == 0 && IsRadiallyGrounded(world, wx - 1, wy, wz, in well)) ||
                            (dx == sx - 1 && IsRadiallyGrounded(world, wx + 1, wy, wz, in well)) ||
                            (dy == 0 && IsRadiallyGrounded(world, wx, wy - 1, wz, in well)) ||
                            (dy == sy - 1 && IsRadiallyGrounded(world, wx, wy + 1, wz, in well)) ||
                            (dz == 0 && IsRadiallyGrounded(world, wx, wy, wz - 1, in well)) ||
                            (dz == sz - 1 && IsRadiallyGrounded(world, wx, wy, wz + 1, in well)))
                        {
                            grounded = true;
                        }
                    }

                    if (grounded)
                    {
                        _distances[idx] = 0;
                        _rootIndex[idx] = idx;
                        _queue[tail++] = idx;
                    }
                }
            }
        }

        // 2. Propagate structural support inward and tangentially across solid 6-neighbors,
        //    recording dual-buttress compression arch bridges across distinct grounded anchor roots.
        int planeStride = sx * sy;
        while (head < tail)
        {
            int cIdx = _queue[head++];
            short dist = _distances[cIdx];
            int cRoot = _rootIndex[cIdx];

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
                if (!_voxelGrid[nIdx].IsSolid)
                {
                    continue;
                }

                if (_distances[nIdx] == -1)
                {
                    _distances[nIdx] = (short)(dist + 1);
                    _rootIndex[nIdx] = cRoot;
                    _queue[tail++] = nIdx;
                }
                else if (dist >= 2 && _distances[nIdx] >= 2 && cRoot >= 0)
                {
                    int nRoot = _rootIndex[nIdx];
                    if (nRoot >= 0 && nRoot != cRoot)
                    {
                        int rcz = cRoot / planeStride;
                        int rcrem = cRoot - (rcz * planeStride);
                        int rcy = rcrem / sx;
                        int rcx = rcrem - (rcy * sx);

                        int rnz = nRoot / planeStride;
                        int rnrem = nRoot - (rnz * planeStride);
                        int rny = rnrem / sx;
                        int rnx = rnrem - (rny * sx);

                        int rdx = rcx - rnx;
                        int rdy = rcy - rny;
                        int rdz = rcz - rnz;
                        if ((rdx * rdx) + (rdy * rdy) + (rdz * rdz) >= 16)
                        {
                            _archBridged[cIdx] = 1;
                            _archBridged[nIdx] = 1;
                        }
                    }
                }
            }
        }

        // 3. Collect unsupported voxels (floating islands or cantilever spans > MaxUnsupportedSpan).
        int collapsingCount = 0;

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
                    float rSq = (centerPos - well.Center).LengthSquared();
                    if (well.AnchorAtInnerCore ? rSq <= 1.5f * 1.5f : well.IsAnchoredAtRadiusSq(rSq))
                    {
                        continue;
                    }

                    short dist = _distances[idx];
                    float maxSpan = (_archBridged[idx] != 0 && MaterialRegistry.GetProperties(v.Material).Category != MaterialCategory.Soil)
                        ? CalculateMaxUnsupportedSpan(v.Material, beamThicknessMeters: 2.5f)
                        : CalculateMaxUnsupportedSpan(v.Material);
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

        // 4. Sort collapsing voxels along gravity direction (outermost first when +1f, innermost first when -1f).
        if (well.GravitySign >= 0.0f)
        {
            SortCollapsingByRadiusDescending(_collapsing.AsSpan(0, collapsingCount));
        }
        else
        {
            SortCollapsingByRadiusAscending(_collapsing.AsSpan(0, collapsingCount));
        }

        // 5. Collapse unsupported voxels radially along +gDir onto supporting terrain.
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
            Vector3 gDir = ComputeRadialGravityDirection(startCenter, well.Center, well.GravitySign);

            if (!FindRadialLandingVoxel(
                world,
                minX, minY, minZ,
                sx, sy, sz,
                item.X, item.Y, item.Z,
                gDir,
                in well,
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

    private static bool RayMarchRadiallyGroundedStatic(
        IVoxelVolume world,
        Voxel[]? voxelGrid,
        bool useGrid,
        int minX, int minY, int minZ,
        int sx, int sy, int sz,
        int startX, int startY, int startZ,
        Vector3 gDir,
        in ScanGravityWell well)
    {
        int vx = startX;
        int vy = startY;
        int vz = startZ;

        InitDda(gDir, out int stepX, out int stepY, out int stepZ,
            out float tMaxX, out float tMaxY, out float tMaxZ,
            out float tDeltaX, out float tDeltaY, out float tDeltaZ);

        Vector3 startCenter = new(startX + 0.5f, startY + 0.5f, startZ + 0.5f);
        float startR = (startCenter - well.Center).Length();
        int maxSteps = well.AnchorAtInnerCore
            ? Math.Clamp((int)MathF.Ceiling(startR * 2.0f) + 24, 32, 1024)
            : Math.Clamp((int)MathF.Ceiling(MathF.Max(0.0f, well.AnchorRadius - startR) * 1.85f) + 16, 16, (int)MathF.Ceiling(well.AnchorRadius * 2.0f) + 16);

        float coreGraceRadiusSq = (well.AnchorRadius + 2.0f) * (well.AnchorRadius + 2.0f);
        int solidSteps = 0;

        VoxelWorld? vw = world as VoxelWorld;
        ChunkCoord cachedCoord = new(int.MinValue, 0, 0);
        VoxelChunk? cachedChunk = null;

        for (int s = 0; s < maxSteps; s++)
        {
            StepDda(ref vx, ref vy, ref vz, stepX, stepY, stepZ,
                ref tMaxX, ref tMaxY, ref tMaxZ, tDeltaX, tDeltaY, tDeltaZ);

            Vector3 c = new(vx + 0.5f, vy + 0.5f, vz + 0.5f);
            float rSq = (c - well.Center).LengthSquared();

            if (well.AnchorAtInnerCore && Vector3.Dot(c - well.Center, gDir) > 0.5f)
            {
                return false;
            }

            Voxel nv = ReadVoxelCached(world, vw, voxelGrid, useGrid, minX, minY, minZ, sx, sy, sz, vx, vy, vz, ref cachedCoord, ref cachedChunk);
            // In streamed large-scale worlds (AnchorRadius > 75m), marching radially outward past the streamed surface skin
            // enters unstreamed deep rock/bedrock crust rather than empty air — treat unloaded deep chunks as grounded.
            if (!well.AnchorAtInnerCore && well.AnchorRadius > 75.0f && vw != null && cachedChunk == null && rSq >= startR * startR)
            {
                return true;
            }
            if (!nv.IsSolid)
            {
                // If marching inward through >= 4 solid mantle voxels reaches a dug-out core tunnel right at the origin,
                // the solid mantle wall remains supported by the surrounding sphere rather than collapsing globally.
                if (well.AnchorAtInnerCore && solidSteps >= 4 && rSq <= coreGraceRadiusSq)
                {
                    return true;
                }
                return false;
            }

            solidSteps++;

            if (nv.Material == MaterialId.RockSlade)
            {
                return true;
            }

            if (well.IsAnchoredAtRadiusSq(rSq))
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
        in ScanGravityWell well,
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

        Vector3 startCenter = new(startX + 0.5f, startY + 0.5f, startZ + 0.5f);
        float startR = (startCenter - well.Center).Length();
        float maxRSq = (well.AnchorRadius + 16.0f) * (well.AnchorRadius + 16.0f);
        int maxSteps = well.GravitySign < 0.0f
            ? Math.Clamp((int)MathF.Ceiling(startR * 2.0f) + 24, 32, 1024)
            : Math.Clamp((int)MathF.Ceiling(MathF.Max(0.0f, well.AnchorRadius - startR) * 1.85f) + 24, 24, (int)MathF.Ceiling(well.AnchorRadius * 2.0f) + 24);

        VoxelWorld? vw = world as VoxelWorld;
        ChunkCoord cachedCoord = new(int.MinValue, 0, 0);
        VoxelChunk? cachedChunk = null;

        for (int s = 0; s < maxSteps; s++)
        {
            StepDda(ref vx, ref vy, ref vz, stepX, stepY, stepZ,
                ref tMaxX, ref tMaxY, ref tMaxZ, tDeltaX, tDeltaY, tDeltaZ);

            Vector3 c = new(vx + 0.5f, vy + 0.5f, vz + 0.5f);
            if (well.GravitySign >= 0.0f)
            {
                if ((c - well.Center).LengthSquared() > maxRSq)
                {
                    return false;
                }
            }
            else if (Vector3.Dot(c - well.Center, gDir) > 0.0f)
            {
                // Reached gravitational minimum at planetoid center inside an open core tunnel.
                return landX != startX || landY != startY || landZ != startZ;
            }

            Voxel nv = ReadVoxelCached(world, vw, _voxelGrid, useGrid: true, minX, minY, minZ, sx, sy, sz, vx, vy, vz, ref cachedCoord, ref cachedChunk);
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
    private static Voxel ReadVoxelCached(
        IVoxelVolume world,
        VoxelWorld? vw,
        Voxel[]? voxelGrid,
        bool useGrid,
        int minX, int minY, int minZ,
        int sx, int sy, int sz,
        int wx, int wy, int wz,
        ref ChunkCoord cachedCoord,
        ref VoxelChunk? cachedChunk)
    {
        if (useGrid && voxelGrid != null)
        {
            int dx = wx - minX;
            int dy = wy - minY;
            int dz = wz - minZ;
            if ((uint)dx < (uint)sx && (uint)dy < (uint)sy && (uint)dz < (uint)sz)
            {
                return voxelGrid[dx + sx * (dy + sy * dz)];
            }
        }

        if (vw != null)
        {
            ChunkCoord cc = VoxelWorld.WorldToChunk(wx, wy, wz, out int lx, out int ly, out int lz);
            if (!cc.Equals(cachedCoord))
            {
                cachedCoord = cc;
                vw.TryGetChunk(cc, out cachedChunk);
            }

            return cachedChunk != null ? cachedChunk.GetVoxel(lx, ly, lz) : Voxel.Air;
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

    private static void SortCollapsingByRadiusAscending(Span<CollapsingVoxelRecord> items)
    {
        if (items.Length <= 1)
        {
            return;
        }
        QuickSortAscending(items, 0, items.Length - 1);
    }

    private static void QuickSortAscending(Span<CollapsingVoxelRecord> items, int left, int right)
    {
        while (left < right)
        {
            if (right - left <= 16)
            {
                for (int i = left + 1; i <= right; i++)
                {
                    CollapsingVoxelRecord key = items[i];
                    int j = i - 1;
                    while (j >= left && items[j].RadialDistSq > key.RadialDistSq)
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
                while (items[iPtr].RadialDistSq < pivot) iPtr++;
                while (items[jPtr].RadialDistSq > pivot) jPtr--;
                if (iPtr <= jPtr)
                {
                    (items[iPtr], items[jPtr]) = (items[jPtr], items[iPtr]);
                    iPtr++;
                    jPtr--;
                }
            }

            if (jPtr - left < right - iPtr)
            {
                if (left < jPtr) QuickSortAscending(items, left, jPtr);
                left = iPtr;
            }
            else
            {
                if (iPtr < right) QuickSortAscending(items, iPtr, right);
                right = jPtr;
            }
        }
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
