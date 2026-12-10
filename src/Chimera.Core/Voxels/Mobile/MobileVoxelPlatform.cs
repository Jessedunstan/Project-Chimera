using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>
/// A mobile voxel structure (giant crab deck, ship, airship): a local grid of real voxels with a rigid pose.
/// <para>
/// Local voxel cell (x, y, z) occupies [x, x+1) × [y, y+1) × [z, z+1) in the platform frame. The pose maps a local
/// point p to the world point <c>Position + Rotate(Orientation, p)</c>. An edit writes only the local grid; the
/// global <see cref="VoxelWorld"/> is never written (Teardown pattern: no re-voxelization into the 1 m world grid).
/// </para>
/// <para>
/// Mass properties follow Law X (m = Σ V·ρ) and change incrementally on each edit. The grid reuses
/// <see cref="VoxelChunk"/> storage and is pre-sized at construction, so a step does not allocate.
/// </para>
/// </summary>
public sealed class MobileVoxelPlatform : IVoxelVolume
{
    /// <summary>Buffer capacity of the buoyancy sample array.</summary>
    public const int MaxBuoyancySamples = 32;
    /// <summary>Inset of hull contact points from the hull faces, m. A hull that rests on a face does not overlap it.</summary>
    public const float ContactSkin = 1e-3f;

    // Unit cube self inertia about its own centre: m (1² + 1²) / 12 = m / 6 (math constant).
    private const double CubeSelfInertiaFactor = 1.0 / 6.0;

    private readonly VoxelChunk[] _chunks;
    private readonly int _chunksX, _chunksY, _chunksZ;

    // Mass accumulators (double precision: an incremental update equals a full recompute).
    private double _mass, _momentX, _momentY, _momentZ;
    private double _sxx, _syy, _szz, _sxy, _sxz, _syz;
    private int _solidCount;

    private readonly int[] _regionX0, _regionX1, _regionZ0, _regionZ1;
    private readonly int[] _regionColumns;
    private readonly int[] _regionBottomSum;
    private readonly int[] _regionTop;

    private Vector3[] _contactPoints = Array.Empty<Vector3>();
    private int _contactCount;
    private bool _contactPointsDirty = true;
    private readonly int _contactSubdivision;

    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }

    /// <summary>World position of the local grid origin (corner 0,0,0).</summary>
    public Vector3 Position;
    /// <summary>Orientation of the local frame in the world.</summary>
    public Quaternion Orientation = Quaternion.Identity;
    /// <summary>World velocity of the centre of mass, m/s.</summary>
    public Vector3 LinearVelocity;
    /// <summary>World angular velocity, rad/s.</summary>
    public Vector3 AngularVelocity;
    /// <summary>Pose at the start of the current tick. Riders use it to stay on their deck cell.</summary>
    public Vector3 PreviousPosition;
    public Quaternion PreviousOrientation = Quaternion.Identity;

    public float MassKg => (float)_mass;
    public int SolidVoxelCount => _solidCount;
    public Vector3 CenterOfMassLocal { get; private set; }
    /// <summary>Inertia tensor about the centre of mass, in the local frame (upper 3×3 of the matrix), kg·m².</summary>
    public Matrix4x4 InertiaLocal { get; private set; }
    /// <summary>Inverse of <see cref="InertiaLocal"/> (upper 3×3), or zero when the platform has no mass.</summary>
    public Matrix4x4 InverseInertiaLocal { get; private set; }

    /// <summary>Counts the voxel edits. A presenter remeshes the grid when this value changes.</summary>
    public int EditVersion { get; private set; }

    /// <summary>Number of <see cref="VoxelChunk"/> storage blocks of the grid (for a mesher).</summary>
    public int ChunkStorageCount => _chunks.Length;

    /// <summary>One storage block. Its <see cref="VoxelChunk.Coord"/> is its chunk position in the local grid.</summary>
    public VoxelChunk GetChunkStorage(int index) => _chunks[index];

    public int BuoyancySampleCount { get; }
    public int ContactPointCount => ContactPointsLocal.Length;

    /// <summary>Hull contact points in the local frame (outer faces of the solid voxels).</summary>
    public ReadOnlySpan<Vector3> ContactPointsLocal
    {
        get
        {
            if (_contactPointsDirty) RebuildContactPoints();
            return _contactPoints.AsSpan(0, _contactCount);
        }
    }

    public MobileVoxelPlatform(int sizeX, int sizeY, int sizeZ, in MobilePlatformSettings settings)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
            throw new ArgumentOutOfRangeException(nameof(sizeX), "Give a platform size of at least 1 voxel on each axis.");

        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;
        _chunksX = (sizeX + VoxelChunk.SizeX - 1) / VoxelChunk.SizeX;
        _chunksY = (sizeY + VoxelChunk.SizeY - 1) / VoxelChunk.SizeY;
        _chunksZ = (sizeZ + VoxelChunk.SizeZ - 1) / VoxelChunk.SizeZ;
        _chunks = new VoxelChunk[_chunksX * _chunksY * _chunksZ];
        for (int cy = 0; cy < _chunksY; cy++)
            for (int cz = 0; cz < _chunksZ; cz++)
                for (int cx = 0; cx < _chunksX; cx++)
                    _chunks[(cy * _chunksZ + cz) * _chunksX + cx] = new VoxelChunk(new ChunkCoord(cx, cy, cz));

        // Buoyancy regions: a fixed grid of footprint regions. Each region has one sample point.
        int wanted = Math.Clamp(settings.BuoyancySampleCount, 1, MaxBuoyancySamples);
        int nx = Math.Clamp((int)MathF.Round(MathF.Sqrt(wanted * (float)sizeX / sizeZ)), 1, sizeX);
        int nz = Math.Clamp(wanted / nx, 1, sizeZ);
        while (nx * nz > MaxBuoyancySamples) nz--;
        BuoyancySampleCount = nx * nz;
        _regionX0 = new int[BuoyancySampleCount];
        _regionX1 = new int[BuoyancySampleCount];
        _regionZ0 = new int[BuoyancySampleCount];
        _regionZ1 = new int[BuoyancySampleCount];
        _regionColumns = new int[BuoyancySampleCount];
        _regionBottomSum = new int[BuoyancySampleCount];
        _regionTop = new int[BuoyancySampleCount];
        for (int iz = 0; iz < nz; iz++)
            for (int ix = 0; ix < nx; ix++)
            {
                int r = iz * nx + ix;
                _regionX0[r] = ix * sizeX / nx;
                _regionX1[r] = (ix + 1) * sizeX / nx;
                _regionZ0[r] = iz * sizeZ / nz;
                _regionZ1[r] = (iz + 1) * sizeZ / nz;
            }
        _regionCountX = nx;
        _regionCountZ = nz;

        // Contact spacing is at most 1 m, so every 1 m face has at least one point.
        _contactSubdivision = Math.Max(1, (int)MathF.Ceiling(1f / Math.Clamp(settings.ContactPointSpacing, 0.25f, 1f)));

        InertiaLocal = Matrix4x4.Identity;
        InverseInertiaLocal = default;
    }

    private readonly int _regionCountX, _regionCountZ;

    // ---------------------------------------------------------------- voxel access (local frame)

    public bool IsInBounds(int x, int y, int z) => (uint)x < (uint)SizeX && (uint)y < (uint)SizeY && (uint)z < (uint)SizeZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel GetVoxel(int x, int y, int z)
    {
        if (!IsInBounds(x, y, z)) return Voxel.Air;
        VoxelChunk chunk = _chunks[((y >> 4) * _chunksZ + (z >> 4)) * _chunksX + (x >> 4)];
        return chunk.GetVoxel(x & (VoxelChunk.SizeX - 1), y & (VoxelChunk.SizeY - 1), z & (VoxelChunk.SizeZ - 1));
    }

    /// <summary>
    /// Writes one voxel in local coordinates (building on the deck, or a hull breach). Updates mass, centre of mass,
    /// inertia and the buoyancy region of the column. Returns false outside the grid or when nothing changes.
    /// </summary>
    public bool SetVoxel(int x, int y, int z, in Voxel voxel)
    {
        if (!IsInBounds(x, y, z)) return false;
        Voxel old = GetVoxel(x, y, z);
        VoxelChunk chunk = _chunks[((y >> 4) * _chunksZ + (z >> 4)) * _chunksX + (x >> 4)];
        if (!chunk.SetVoxel(x & (VoxelChunk.SizeX - 1), y & (VoxelChunk.SizeY - 1), z & (VoxelChunk.SizeZ - 1), in voxel))
            return false;

        if (old.IsSolid) Accumulate(x, y, z, -DensityOf(old.Material));
        if (voxel.IsSolid) Accumulate(x, y, z, DensityOf(voxel.Material));
        _solidCount += (voxel.IsSolid ? 1 : 0) - (old.IsSolid ? 1 : 0);
        EditVersion++;
        UpdateDerivedMass();
        RebuildRegion(RegionOf(x, z));
        _contactPointsDirty = true;
        return true;
    }

    /// <summary>Fills a local box (inclusive bounds) with one voxel. Build helper for hulls and decks.</summary>
    public void Fill(int x0, int y0, int z0, int x1, int y1, int z1, in Voxel voxel)
    {
        for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    SetVoxel(x, y, z, in voxel);
    }

    /// <summary>Material density for Law X mass, kg/m³ (one voxel = 1 m³).</summary>
    public static float DensityOf(MaterialId material) => MaterialRegistry.GetProperties(material).SolidDensity;

    private void Accumulate(int x, int y, int z, double m)
    {
        double px = x + 0.5, py = y + 0.5, pz = z + 0.5;
        _mass += m;
        _momentX += m * px;
        _momentY += m * py;
        _momentZ += m * pz;
        _sxx += m * px * px;
        _syy += m * py * py;
        _szz += m * pz * pz;
        _sxy += m * px * py;
        _sxz += m * px * pz;
        _syz += m * py * pz;
    }

    private void UpdateDerivedMass()
    {
        if (_solidCount == 0 || _mass <= 0.0)
        {
            _mass = 0; _momentX = _momentY = _momentZ = 0;
            _sxx = _syy = _szz = _sxy = _sxz = _syz = 0;
            CenterOfMassLocal = Vector3.Zero;
            InertiaLocal = Matrix4x4.Identity;
            InverseInertiaLocal = default;
            return;
        }

        ComputeInertia(_mass, _momentX, _momentY, _momentZ, _sxx, _syy, _szz, _sxy, _sxz, _syz, out Vector3 com, out Matrix4x4 inertia);
        CenterOfMassLocal = com;
        InertiaLocal = inertia;
        InverseInertiaLocal = Matrix4x4.Invert(inertia, out Matrix4x4 inv) ? inv : default;
    }

    private static void ComputeInertia(
        double m, double mx, double my, double mz,
        double sxx, double syy, double szz, double sxy, double sxz, double syz,
        out Vector3 com, out Matrix4x4 inertia)
    {
        double cx = mx / m, cy = my / m, cz = mz / m;
        double self = m * CubeSelfInertiaFactor;
        // Second moments about the centre of mass (parallel axis theorem).
        double xx = sxx - m * cx * cx, yy = syy - m * cy * cy, zz = szz - m * cz * cz;
        double xy = sxy - m * cx * cy, xz = sxz - m * cx * cz, yz = syz - m * cy * cz;
        double ixx = yy + zz + self, iyy = xx + zz + self, izz = xx + yy + self;
        com = new Vector3((float)cx, (float)cy, (float)cz);
        inertia = new Matrix4x4(
            (float)ixx, (float)-xy, (float)-xz, 0f,
            (float)-xy, (float)iyy, (float)-yz, 0f,
            (float)-xz, (float)-yz, (float)izz, 0f,
            0f, 0f, 0f, 1f);
    }

    /// <summary>
    /// Recomputes mass, centre of mass and inertia from all voxels (reference for tests and audits).
    /// </summary>
    public void RecomputeMassPropertiesFull(out float massKg, out Vector3 centerOfMassLocal, out Matrix4x4 inertiaLocal)
    {
        double m = 0, mx = 0, my = 0, mz = 0, sxx = 0, syy = 0, szz = 0, sxy = 0, sxz = 0, syz = 0;
        for (int y = 0; y < SizeY; y++)
            for (int z = 0; z < SizeZ; z++)
                for (int x = 0; x < SizeX; x++)
                {
                    Voxel v = GetVoxel(x, y, z);
                    if (!v.IsSolid) continue;
                    double d = DensityOf(v.Material);
                    double px = x + 0.5, py = y + 0.5, pz = z + 0.5;
                    m += d; mx += d * px; my += d * py; mz += d * pz;
                    sxx += d * px * px; syy += d * py * py; szz += d * pz * pz;
                    sxy += d * px * py; sxz += d * px * pz; syz += d * py * pz;
                }

        massKg = (float)m;
        if (m <= 0.0)
        {
            centerOfMassLocal = Vector3.Zero;
            inertiaLocal = Matrix4x4.Identity;
            return;
        }
        ComputeInertia(m, mx, my, mz, sxx, syy, szz, sxy, sxz, syz, out centerOfMassLocal, out inertiaLocal);
    }

    // ---------------------------------------------------------------- buoyancy regions

    private int RegionOf(int x, int z)
    {
        int ix = Math.Min(_regionCountX - 1, x * _regionCountX / SizeX);
        int iz = Math.Min(_regionCountZ - 1, z * _regionCountZ / SizeZ);
        // Integer region bounds can round differently from this division: correct by one step.
        while (ix > 0 && x < _regionX0[ix]) ix--;
        while (ix < _regionCountX - 1 && x >= _regionX1[ix]) ix++;
        int r = iz * _regionCountX + ix;
        while (iz > 0 && z < _regionZ0[r]) { iz--; r = iz * _regionCountX + ix; }
        while (iz < _regionCountZ - 1 && z >= _regionZ1[r]) { iz++; r = iz * _regionCountX + ix; }
        return r;
    }

    /// <summary>
    /// A watertight column is a column with at least one solid voxel. It displaces water from its lowest solid
    /// voxel up to the hull top. A hole in the bottom of a column raises its bottom; an empty column floods.
    /// </summary>
    private void RebuildRegion(int r)
    {
        int columns = 0, bottomSum = 0, top = 0;
        for (int z = _regionZ0[r]; z < _regionZ1[r]; z++)
            for (int x = _regionX0[r]; x < _regionX1[r]; x++)
            {
                int lowest = -1, highest = -1;
                for (int y = 0; y < SizeY; y++)
                {
                    if (!GetVoxel(x, y, z).IsSolid) continue;
                    if (lowest < 0) lowest = y;
                    highest = y;
                }
                if (lowest < 0) continue;
                columns++;
                bottomSum += lowest;
                if (highest + 1 > top) top = highest + 1;
            }
        _regionColumns[r] = columns;
        _regionBottomSum[r] = bottomSum;
        _regionTop[r] = top;
    }

    /// <summary>Top of the hull (highest solid voxel + 1) in local Y, m.</summary>
    public int HullTopLocal
    {
        get
        {
            int top = 0;
            for (int r = 0; r < BuoyancySampleCount; r++) if (_regionTop[r] > top) top = _regionTop[r];
            return top;
        }
    }

    /// <summary>
    /// Returns sample <paramref name="index"/>: the local point at the mean bottom of its watertight columns,
    /// its footprint area (m²) and its displacing height up to the hull top (m).
    /// </summary>
    public void GetBuoyancySample(int index, int hullTop, out Vector3 localPoint, out float areaM2, out float heightM)
    {
        int columns = _regionColumns[index];
        areaM2 = columns;
        float cx = 0.5f * (_regionX0[index] + _regionX1[index]);
        float cz = 0.5f * (_regionZ0[index] + _regionZ1[index]);
        float bottom = columns > 0 ? (float)_regionBottomSum[index] / columns : 0f;
        localPoint = new Vector3(cx, bottom, cz);
        heightM = columns > 0 ? MathF.Max(0f, hullTop - bottom) : 0f;
    }

    // ---------------------------------------------------------------- hull contact points

    /// <summary>
    /// Contact points on the outer faces of the real hull voxels (a face with no solid neighbour), inset by
    /// <see cref="ContactSkin"/>: <c>n × n</c> points on each face, n = ⌈1 / spacing⌉. Empty grid cells (deck head room)
    /// have no points. Rebuilt on the first use after an edit (an edit may allocate; a step does not).
    /// </summary>
    private void RebuildContactPoints()
    {
        int n = _contactSubdivision;
        int count = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int y = 0; y < SizeY; y++)
                for (int z = 0; z < SizeZ; z++)
                    for (int x = 0; x < SizeX; x++)
                    {
                        if (!GetVoxel(x, y, z).IsSolid) continue;
                        for (int f = 0; f < 6; f++)
                        {
                            int axis = f >> 1, dir = (f & 1) == 0 ? -1 : 1;
                            int nx = x + (axis == 0 ? dir : 0), ny = y + (axis == 1 ? dir : 0), nz = z + (axis == 2 ? dir : 0);
                            if (GetVoxel(nx, ny, nz).IsSolid) continue;
                            for (int a = 0; a < n; a++)
                                for (int b = 0; b < n; b++)
                                {
                                    if (pass == 1)
                                    {
                                        float u = (a + 0.5f) / n, v = (b + 0.5f) / n;
                                        float plane = dir < 0 ? ContactSkin : 1f - ContactSkin;
                                        Vector3 p = axis switch
                                        {
                                            0 => new Vector3(x + plane, y + u, z + v),
                                            1 => new Vector3(x + u, y + plane, z + v),
                                            _ => new Vector3(x + u, y + v, z + plane),
                                        };
                                        _contactPoints[count] = p;
                                    }
                                    count++;
                                }
                        }
                    }
            if (pass == 0)
            {
                if (_contactPoints.Length < count) _contactPoints = new Vector3[count];
                count = 0;
            }
        }
        _contactCount = count;
        _contactPointsDirty = false;
    }

    // ---------------------------------------------------------------- transforms and kinematics

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 LocalToWorld(Vector3 local) => Position + Vector3.Transform(local, Orientation);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 WorldToLocal(Vector3 world) => Vector3.Transform(world - Position, Quaternion.Conjugate(Orientation));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 LocalDirectionToWorld(Vector3 local) => Vector3.Transform(local, Orientation);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 WorldDirectionToLocal(Vector3 world) => Vector3.Transform(world, Quaternion.Conjugate(Orientation));

    /// <summary>World point with the pose at the start of the tick.</summary>
    public Vector3 PreviousWorldToLocal(Vector3 world) => Vector3.Transform(world - PreviousPosition, Quaternion.Conjugate(PreviousOrientation));

    public Vector3 CenterOfMassWorld => LocalToWorld(CenterOfMassLocal);

    /// <summary>World velocity of the platform material at a world point: v + ω × r.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 PointVelocity(Vector3 worldPoint) => LinearVelocity + Vector3.Cross(AngularVelocity, worldPoint - CenterOfMassWorld);

    /// <summary>Stores the current pose as the pose at the start of the tick.</summary>
    public void BeginTick()
    {
        PreviousPosition = Position;
        PreviousOrientation = Orientation;
    }

    /// <summary>
    /// Moves the platform to a pose given by a driver (a walking crab body, a scripted test), for one 60 Hz tick.
    /// Linear and angular velocity come from the pose change, so riders get the correct carry velocity.
    /// </summary>
    public void MoveKinematic(Vector3 newPosition, Quaternion newOrientation)
    {
        Vector3 oldCom = CenterOfMassWorld;
        BeginTick();
        Quaternion q = Quaternion.Normalize(newOrientation);
        Position = newPosition;
        Orientation = q;
        LinearVelocity = (CenterOfMassWorld - oldCom) / SimulationConstants.FixedMicroDeltaTime;

        Quaternion dq = q * Quaternion.Conjugate(PreviousOrientation);
        if (dq.W < 0f) dq = new Quaternion(-dq.X, -dq.Y, -dq.Z, -dq.W);
        Vector3 axis = new(dq.X, dq.Y, dq.Z);
        float sinHalf = axis.Length();
        if (sinHalf < 1e-9f)
        {
            AngularVelocity = Vector3.Zero;
            return;
        }
        float angle = 2f * MathF.Atan2(sinHalf, dq.W);
        AngularVelocity = axis / sinHalf * (angle / SimulationConstants.FixedMicroDeltaTime);
    }
}
