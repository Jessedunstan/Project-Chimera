using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics.Destruction;

/// <summary>
/// Joint topology connecting two <see cref="DynamicVoxelCluster"/> bodies or anchoring a cluster to static terrain.
/// </summary>
public enum PhysicsJointType : byte
{
    WeldAnchor = 0,
    Hinge = 1,
    Axle = 2
}

/// <summary>
/// Single occupied voxel cell belonging to an active <see cref="DynamicVoxelCluster"/>.
/// Stored in a pre-allocated flat pool for 0-byte steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ClusterVoxelCell
{
    public short LocalX;
    public short LocalY;
    public short LocalZ;
    public MaterialId Material;
}

/// <summary>
/// Unified rigid body formed from a severed connected voxel component (Brickadia Destruction pattern).
/// Blittable unmanaged struct with zero heap references.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct DynamicVoxelCluster
{
    public int ClusterId;
    public uint Generation;
    public Vector3 Position;
    public Vector3 Velocity;
    public Quaternion Orientation;
    public Vector3 AngularVelocity;
    public Vector3 HalfExtents;
    public Vector3 InertiaDiagonal;
    public float MassKg;
    public float InvMass;
    public float LinearDamping;
    public float AngularDamping;
    public float SubmergedFraction01;
    public int CellStart;
    public int CellCount;
    public int GridOriginX;
    public int GridOriginY;
    public int GridOriginZ;
    public byte SleepTicks;
    public bool IsActive;
    public bool IsGrounded;
    public bool IsStaticAnchor;
    public bool IsSleeping;
}

/// <summary>
/// Breakable structural joint constraint (hinge, axle, or weld/anchor) connecting clusters or world ground.
/// Snaps realistically when shear force or impact impulse exceeds material/fastener thresholds.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct PhysicsJointConstraint
{
    public int JointId;
    public int ClusterA;
    public int ClusterB; // -1 = anchored to static world terrain
    public PhysicsJointType Type;
    public Vector3 LocalAnchorA;
    public Vector3 LocalAnchorB;
    public Vector3 AxisLocal;
    public float Stiffness;
    public float BreakShearForceN;
    public float BreakImpactImpulseNs;
    public float CurrentShearForceN;
    public float LastImpactImpulseNs;
    public float StressRatio01;
    public bool IsBroken;
    public bool IsActive;
}

/// <summary>
/// Unmanaged debris particle emitted when voxels shatter or joints snap.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct DebrisParticle
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 AngularVelocity;
    public Quaternion Orientation;
    public MaterialId Material;
    public float ScaleMeters;
    public float MassKg;
    public float AgeSeconds;
    public float MaxLifetimeSeconds;
    public bool WasInFluid;
    public bool IsActive;
}

/// <summary>
/// Fixed-capacity unmanaged ring-buffer pool for fractured voxel debris with gravity, bounce, and water buoyancy.
/// Zero heap allocations during steady-state simulation ticks.
/// </summary>
public sealed class DebrisParticlePool
{
    public const int DefaultCapacity = 512;
    private const float GravityMs2 = 9.81f;
    private const float WaterDensityKgM3 = 1000.0f;

    private readonly DebrisParticle[] _particles;
    private int _writeCursor;
    private int _activeCount;

    public int Capacity => _particles.Length;
    public int ActiveCount => _activeCount;
    public ReadOnlySpan<DebrisParticle> Particles => _particles;

    public DebrisParticlePool(int capacity = DefaultCapacity)
    {
        int cap = Math.Clamp(capacity, 32, 4096);
        _particles = new DebrisParticle[cap];
    }

    public void Clear()
    {
        Array.Clear(_particles, 0, _particles.Length);
        _writeCursor = 0;
        _activeCount = 0;
    }

    public void Spawn(
        Vector3 position,
        Vector3 velocity,
        Vector3 angularVelocity,
        MaterialId material,
        float scaleMeters = 0.25f,
        float maxLifetimeSeconds = 12.0f)
    {
        ref DebrisParticle slot = ref _particles[_writeCursor];
        _writeCursor = (_writeCursor + 1) % _particles.Length;

        float density = MathF.Max(250.0f, MaterialRegistry.GetProperties(material).SolidDensity);
        float s = Math.Clamp(scaleMeters, 0.08f, 0.9f);

        slot.Position = position;
        slot.Velocity = velocity;
        slot.AngularVelocity = angularVelocity;
        slot.Orientation = Quaternion.Identity;
        slot.Material = material;
        slot.ScaleMeters = s;
        slot.MassKg = MathF.Max(0.25f, density * s * s * s);
        slot.AgeSeconds = 0.0f;
        slot.MaxLifetimeSeconds = Math.Clamp(maxLifetimeSeconds, 1.0f, 60.0f);
        slot.WasInFluid = false;
        slot.IsActive = true;
    }

    public void StepTick(IVoxelVolume? world, float seaLevelY, float dt = SimulationConstants.FixedMicroDeltaTime)
    {
        float safeDt = Math.Clamp(dt, 1e-4f, 0.05f);
        int active = 0;

        for (int i = 0; i < _particles.Length; i++)
        {
            ref DebrisParticle p = ref _particles[i];
            if (!p.IsActive) continue;

            p.AgeSeconds += safeDt;
            if (p.AgeSeconds >= p.MaxLifetimeSeconds)
            {
                p.IsActive = false;
                continue;
            }

            float radius = p.ScaleMeters * 0.5f;
            float density = MathF.Max(250.0f, MaterialRegistry.GetProperties(p.Material).SolidDensity);

            bool inWater = false;
            if (world != null)
            {
                int cx = (int)MathF.Floor(p.Position.X);
                int cy = (int)MathF.Floor(p.Position.Y);
                int cz = (int)MathF.Floor(p.Position.Z);
                Voxel v = world.GetVoxel(cx, cy, cz);
                if (v.IsFluid && v.Material == MaterialId.LiquidWater)
                {
                    inWater = true;
                }
            }
            if (!inWater && p.Position.Y < seaLevelY)
            {
                inWater = true;
            }

            float netAccelY = -GravityMs2;
            if (inWater)
            {
                // Archimedes buoyant acceleration: g * (rho_fluid / rho_solid - 1)
                float buoyancyFactor = WaterDensityKgM3 / density;
                netAccelY = GravityMs2 * (buoyancyFactor - 1.0f);
                p.Velocity *= MathF.Max(0.0f, 1.0f - 3.5f * safeDt);
                p.AngularVelocity *= MathF.Max(0.0f, 1.0f - 3.0f * safeDt);
                p.WasInFluid = true;
            }
            else
            {
                p.Velocity *= MathF.Max(0.0f, 1.0f - 0.15f * safeDt);
            }

            p.Velocity.Y += netAccelY * safeDt;
            Vector3 nextPos = p.Position + p.Velocity * safeDt;

            if (world != null)
            {
                int nx = (int)MathF.Floor(nextPos.X);
                int ny = (int)MathF.Floor(nextPos.Y - radius);
                int nz = (int)MathF.Floor(nextPos.Z);
                if (world.GetVoxel(nx, ny, nz).IsSolid && p.Velocity.Y < 0.0f)
                {
                    nextPos.Y = ny + 1.0f + radius;
                    p.Velocity.Y = -p.Velocity.Y * 0.36f;
                    p.Velocity.X *= 0.72f;
                    p.Velocity.Z *= 0.72f;
                    p.AngularVelocity *= 0.65f;
                    if (MathF.Abs(p.Velocity.Y) < 0.25f) p.Velocity.Y = 0.0f;
                }
                else
                {
                    int bodyY = (int)MathF.Floor(nextPos.Y);
                    if (world.GetVoxel(nx, bodyY, nz).IsSolid)
                    {
                        p.Velocity.X = -p.Velocity.X * 0.35f;
                        p.Velocity.Z = -p.Velocity.Z * 0.35f;
                        nextPos.X = p.Position.X;
                        nextPos.Z = p.Position.Z;
                    }
                }
            }

            p.Position = nextPos;
            float angSpeed = p.AngularVelocity.Length();
            if (angSpeed > 1e-4f)
            {
                Quaternion dq = Quaternion.CreateFromAxisAngle(p.AngularVelocity / angSpeed, angSpeed * safeDt);
                p.Orientation = Quaternion.Normalize(dq * p.Orientation);
            }

            active++;
        }

        _activeCount = active;
    }

    public int CopyActive(Span<DebrisParticle> destination)
    {
        int written = 0;
        for (int i = 0; i < _particles.Length && written < destination.Length; i++)
        {
            if (_particles[i].IsActive)
            {
                destination[written++] = _particles[i];
            }
        }
        return written;
    }
}

/// <summary>
/// Pure C# Brickadia-style Structural Connectivity &amp; Dynamic Cluster Collapse Engine:
/// - Pre-allocated local voxel grid + BFS connectivity queue (0-byte steady-state GC).
/// - Splits severed components into unified <see cref="DynamicVoxelCluster"/> rigid bodies with
///   center-of-mass, inertia tensor, damping, water buoyancy, and swept voxel/Hero collision.
/// - Solves breakable <see cref="PhysicsJointConstraint"/>s (weld, hinge, axle) with realistic
///   shear and impact overload snapping.
/// - Emits fractured micro-debris into a fixed-capacity unmanaged <see cref="DebrisParticlePool"/>.
/// </summary>
public sealed class DynamicClusterCollapseEngine
{
    public const int MaxGridX = 16;
    public const int MaxGridY = 16;
    public const int MaxGridZ = 16;
    public const int MaxGridCells = MaxGridX * MaxGridY * MaxGridZ;

    public const int MaxClusters = 64;
    public const int MaxClusterCells = 4096;
    public const int MaxJoints = 128;
    private const int MaxComponentsPerSplit = 64;

    private const float GravityMs2 = 9.81f;
    private const float WaterDensityKgM3 = 1000.0f;

    // Pre-allocated local connectivity grid
    private readonly MaterialId[] _gridMaterials = new MaterialId[MaxGridCells];
    private readonly ushort[] _gridHp = new ushort[MaxGridCells];
    private readonly ushort[] _gridMaxHp = new ushort[MaxGridCells];
    private int _gridOriginX;
    private int _gridOriginY;
    private int _gridOriginZ;
    private int _gridSizeX = MaxGridX;
    private int _gridSizeY = MaxGridY;
    private int _gridSizeZ = MaxGridZ;

    // Pre-allocated BFS scratch buffers (zero heap allocation in StepTick / split)
    private readonly int[] _bfsQueue = new int[MaxGridCells];
    private readonly byte[] _visited = new byte[MaxGridCells];
    private readonly byte[] _componentLabels = new byte[MaxGridCells];
    private readonly int[] _compCellCounts = new int[MaxComponentsPerSplit];
    private readonly Vector3[] _compComSums = new Vector3[MaxComponentsPerSplit];
    private readonly float[] _compMassSums = new float[MaxComponentsPerSplit];
    private readonly Vector3[] _compMins = new Vector3[MaxComponentsPerSplit];
    private readonly Vector3[] _compMaxs = new Vector3[MaxComponentsPerSplit];

    // Pre-allocated dynamic rigid-body cluster, cell, and joint pools
    private readonly DynamicVoxelCluster[] _clusters = new DynamicVoxelCluster[MaxClusters];
    private readonly ClusterVoxelCell[] _clusterCells = new ClusterVoxelCell[MaxClusterCells];
    private readonly PhysicsJointConstraint[] _joints = new PhysicsJointConstraint[MaxJoints];
    private int _clusterCellWriteHead;
    private int _nextClusterId = 1;
    private int _nextJointId = 1;
    private uint _generationCounter = 1;

    public DebrisParticlePool DebrisPool { get; } = new(DebrisParticlePool.DefaultCapacity);

    public int ActiveClusterCount { get; private set; }
    public int ActiveJointCount { get; private set; }
    public int BrokenJointCount { get; private set; }
    public int SplitEventCount { get; private set; }
    public int GridOriginX => _gridOriginX;
    public int GridOriginY => _gridOriginY;
    public int GridOriginZ => _gridOriginZ;

    public ReadOnlySpan<DynamicVoxelCluster> Clusters => _clusters;
    public ReadOnlySpan<ClusterVoxelCell> ClusterCells => _clusterCells;
    public ReadOnlySpan<PhysicsJointConstraint> Joints => _joints;

    public void Reset(int originX = 0, int originY = 0, int originZ = 0, int sizeX = MaxGridX, int sizeY = MaxGridY, int sizeZ = MaxGridZ)
    {
        Array.Clear(_gridMaterials, 0, _gridMaterials.Length);
        Array.Clear(_gridHp, 0, _gridHp.Length);
        Array.Clear(_gridMaxHp, 0, _gridMaxHp.Length);
        Array.Clear(_clusters, 0, _clusters.Length);
        Array.Clear(_clusterCells, 0, _clusterCells.Length);
        Array.Clear(_joints, 0, _joints.Length);
        DebrisPool.Clear();

        _gridOriginX = originX;
        _gridOriginY = originY;
        _gridOriginZ = originZ;
        _gridSizeX = Math.Clamp(sizeX, 1, MaxGridX);
        _gridSizeY = Math.Clamp(sizeY, 1, MaxGridY);
        _gridSizeZ = Math.Clamp(sizeZ, 1, MaxGridZ);
        _clusterCellWriteHead = 0;
        ActiveClusterCount = 0;
        ActiveJointCount = 0;
        BrokenJointCount = 0;
        SplitEventCount = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GridIndex(int x, int y, int z) => (y * _gridSizeZ + z) * _gridSizeX + x;

    public void SetLocalVoxel(int lx, int ly, int lz, MaterialId material)
    {
        if ((uint)lx >= (uint)_gridSizeX || (uint)ly >= (uint)_gridSizeY || (uint)lz >= (uint)_gridSizeZ) return;
        int idx = GridIndex(lx, ly, lz);
        _gridMaterials[idx] = material;
        if (material == MaterialId.None)
        {
            _gridHp[idx] = 0;
            _gridMaxHp[idx] = 0;
        }
        else
        {
            ushort hp = ComputeMaterialHp(material);
            _gridHp[idx] = hp;
            _gridMaxHp[idx] = hp;
        }
    }

    public MaterialId GetLocalVoxel(int lx, int ly, int lz)
    {
        if ((uint)lx >= (uint)_gridSizeX || (uint)ly >= (uint)_gridSizeY || (uint)lz >= (uint)_gridSizeZ)
            return MaterialId.None;
        return _gridMaterials[GridIndex(lx, ly, lz)];
    }

    public void LoadLocalGridFromWorld(IVoxelVolume world, int originX, int originY, int originZ, int sizeX, int sizeY, int sizeZ)
    {
        ArgumentNullException.ThrowIfNull(world);
        Reset(originX, originY, originZ, sizeX, sizeY, sizeZ);

        for (int y = 0; y < _gridSizeY; y++)
        {
            for (int z = 0; z < _gridSizeZ; z++)
            {
                for (int x = 0; x < _gridSizeX; x++)
                {
                    Voxel v = world.GetVoxel(originX + x, originY + y, originZ + z);
                    if (v.IsSolid)
                    {
                        SetLocalVoxel(x, y, z, v.Material);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Directly spawns an intact <see cref="DynamicVoxelCluster"/> from a span of local cells
    /// (e.g., an auto-converted vehicle/limb segment or detached structural block).
    /// </summary>
    public int SpawnCluster(
        ReadOnlySpan<ClusterVoxelCell> cells,
        Vector3 worldCenterOffset,
        Vector3 initialVelocity,
        bool isStaticAnchor = false)
    {
        if (cells.IsEmpty) return -1;

        int slotIdx = FindFreeClusterSlot();
        if (slotIdx < 0) return -1;

        if (_clusterCellWriteHead + cells.Length > _clusterCells.Length)
        {
            CompactClusterCells();
            if (_clusterCellWriteHead + cells.Length > _clusterCells.Length) return -1;
        }

        int start = _clusterCellWriteHead;
        float totalMass = 0.0f;
        Vector3 weightedSum = Vector3.Zero;
        Vector3 minC = new(float.MaxValue);
        Vector3 maxC = new(float.MinValue);

        for (int i = 0; i < cells.Length; i++)
        {
            ClusterVoxelCell c = cells[i];
            if (c.Material == MaterialId.None) continue;
            _clusterCells[_clusterCellWriteHead++] = c;
            float m = GetVoxelMassKg(c.Material);
            Vector3 p = new(c.LocalX, c.LocalY, c.LocalZ);
            weightedSum += p * m;
            totalMass += m;
            minC = Vector3.Min(minC, p - new Vector3(0.5f));
            maxC = Vector3.Max(maxC, p + new Vector3(0.5f));
        }

        int written = _clusterCellWriteHead - start;
        if (written == 0) return -1;

        Vector3 localCom = weightedSum / MathF.Max(1.0f, totalMass);
        Vector3 inertia = Vector3.Zero;
        for (int i = start; i < _clusterCellWriteHead; i++)
        {
            ref ClusterVoxelCell cell = ref _clusterCells[i];
            Vector3 rel = new Vector3(cell.LocalX, cell.LocalY, cell.LocalZ) - localCom;
            // Re-center cell offsets around cluster center of mass
            cell.LocalX = (short)MathF.Round(rel.X);
            cell.LocalY = (short)MathF.Round(rel.Y);
            cell.LocalZ = (short)MathF.Round(rel.Z);

            float m = GetVoxelMassKg(cell.Material);
            inertia.X += m * (rel.Y * rel.Y + rel.Z * rel.Z + (1.0f / 6.0f));
            inertia.Y += m * (rel.X * rel.X + rel.Z * rel.Z + (1.0f / 6.0f));
            inertia.Z += m * (rel.X * rel.X + rel.Y * rel.Y + (1.0f / 6.0f));
        }

        int id = _nextClusterId++;
        _clusters[slotIdx] = new DynamicVoxelCluster
        {
            ClusterId = id,
            Generation = _generationCounter++,
            Position = worldCenterOffset + localCom,
            Velocity = initialVelocity,
            Orientation = Quaternion.Identity,
            AngularVelocity = Vector3.Zero,
            HalfExtents = Vector3.Max(new Vector3(0.5f), (maxC - minC) * 0.5f),
            InertiaDiagonal = Vector3.Max(new Vector3(10.0f), inertia),
            MassKg = MathF.Max(1.0f, totalMass),
            InvMass = isStaticAnchor ? 0.0f : 1.0f / MathF.Max(1.0f, totalMass),
            LinearDamping = 0.04f,
            AngularDamping = 0.08f,
            CellStart = start,
            CellCount = written,
            GridOriginX = _gridOriginX,
            GridOriginY = _gridOriginY,
            GridOriginZ = _gridOriginZ,
            IsActive = true,
            IsStaticAnchor = isStaticAnchor,
            IsGrounded = isStaticAnchor
        };

        RecountActive();
        return id;
    }

    public int AddJoint(
        int clusterA,
        int clusterB,
        PhysicsJointType type,
        Vector3 worldAnchor,
        Vector3 axisLocal,
        float breakShearForceN = 28000.0f,
        float breakImpactImpulseNs = 6500.0f,
        float stiffness = 0.85f)
    {
        int idxA = FindClusterIndexById(clusterA);
        if (idxA < 0) return -1;
        int idxB = clusterB >= 0 ? FindClusterIndexById(clusterB) : -1;

        for (int i = 0; i < _joints.Length; i++)
        {
            if (!_joints[i].IsActive)
            {
                Vector3 localA = Vector3.Transform(worldAnchor - _clusters[idxA].Position, Quaternion.Conjugate(_clusters[idxA].Orientation));
                Vector3 localB = idxB >= 0
                    ? Vector3.Transform(worldAnchor - _clusters[idxB].Position, Quaternion.Conjugate(_clusters[idxB].Orientation))
                    : worldAnchor;

                int jid = _nextJointId++;
                _joints[i] = new PhysicsJointConstraint
                {
                    JointId = jid,
                    ClusterA = clusterA,
                    ClusterB = clusterB,
                    Type = type,
                    LocalAnchorA = localA,
                    LocalAnchorB = localB,
                    AxisLocal = axisLocal.LengthSquared() > 1e-6f ? Vector3.Normalize(axisLocal) : Vector3.UnitZ,
                    Stiffness = Math.Clamp(stiffness, 0.05f, 1.0f),
                    BreakShearForceN = MathF.Max(100.0f, breakShearForceN),
                    BreakImpactImpulseNs = MathF.Max(50.0f, breakImpactImpulseNs),
                    IsActive = true,
                    IsBroken = false
                };
                RecountActive();
                return jid;
            }
        }

        return -1;
    }

    public int ApplyKineticImpact(
        IVoxelVolume? world,
        Vector3 impactPointWorld,
        Vector3 impulseNs,
        float radiusMeters = 1.5f,
        ulong microTickIndex = 0)
    {
        float mag = impulseNs.Length();
        if (mag <= 1e-3f) return 0;
        return ApplyBlastDamage(world, impactPointWorld, radiusMeters, mag * 2.5f, microTickIndex);
    }

    /// <summary>
    /// Applies spherical blast damage to the local grid (and optionally carves <paramref name="world"/>),
    /// emits debris, and splits any severed structural components into <see cref="DynamicVoxelCluster"/>s.
    /// </summary>
    public int ApplyBlastDamage(
        IVoxelVolume? world,
        Vector3 blastCenterWorld,
        float radiusMeters,
        float blastEnergyJoules,
        ulong microTickIndex)
    {
        float safeRadius = Math.Clamp(radiusMeters, 0.5f, 16.0f);
        float rSq = safeRadius * safeRadius;
        int destroyed = 0;

        for (int y = 0; y < _gridSizeY; y++)
        {
            for (int z = 0; z < _gridSizeZ; z++)
            {
                for (int x = 0; x < _gridSizeX; x++)
                {
                    int idx = GridIndex(x, y, z);
                    MaterialId mat = _gridMaterials[idx];
                    if (mat == MaterialId.None) continue;

                    Vector3 cellCenter = new(_gridOriginX + x + 0.5f, _gridOriginY + y + 0.5f, _gridOriginZ + z + 0.5f);
                    Vector3 delta = cellCenter - blastCenterWorld;
                    float distSq = delta.LengthSquared();
                    if (distSq > rSq) continue;

                    float falloff = 1.0f - MathF.Sqrt(distSq) / safeRadius;
                    ushort dmg = (ushort)Math.Clamp((int)(blastEnergyJoules * 0.04f * falloff), 1, ushort.MaxValue);
                    if (_gridHp[idx] <= dmg)
                    {
                        _gridMaterials[idx] = MaterialId.None;
                        _gridHp[idx] = 0;
                        destroyed++;

                        if (world != null)
                        {
                            world.SetVoxel(_gridOriginX + x, _gridOriginY + y, _gridOriginZ + z, Voxel.Air);
                        }

                        Vector3 dir = distSq > 1e-4f ? Vector3.Normalize(delta) : Vector3.UnitY;
                        float speed = 4.0f + 10.0f * falloff;
                        Vector3 spin = DeterministicSpin(microTickIndex, x, y, z);
                        DebrisPool.Spawn(cellCenter, dir * speed + new Vector3(0.0f, 3.2f, 0.0f), spin, mat, 0.28f);
                    }
                    else
                    {
                        _gridHp[idx] -= dmg;
                    }
                }
            }
        }

        // Apply blast overpressure & impact overload to active clusters and joints
        for (int i = 0; i < _clusters.Length; i++)
        {
            ref DynamicVoxelCluster c = ref _clusters[i];
            if (!c.IsActive || c.IsStaticAnchor) continue;
            Vector3 d = c.Position - blastCenterWorld;
            float dist = MathF.Max(0.75f, d.Length());
            if (dist <= safeRadius * 2.5f)
            {
                Vector3 dir = d / dist;
                float impulseMag = (blastEnergyJoules * 0.35f) / (dist * dist);
                c.Velocity += (dir * impulseMag + Vector3.UnitY * (impulseMag * 0.35f)) * c.InvMass;
                c.AngularVelocity += Vector3.Cross(dir, Vector3.UnitY) * MathF.Min(6.0f, impulseMag * 0.002f);
                c.IsSleeping = false;
                c.SleepTicks = 0;
            }
        }

        for (int j = 0; j < _joints.Length; j++)
        {
            ref PhysicsJointConstraint jt = ref _joints[j];
            if (!jt.IsActive || jt.IsBroken) continue;
            Vector3 anchorW = GetJointWorldAnchor(in jt);
            float dist = MathF.Max(0.5f, Vector3.Distance(anchorW, blastCenterWorld));
            if (dist <= safeRadius * 2.0f)
            {
                float impactNs = (blastEnergyJoules * 0.45f) / (dist * dist);
                jt.LastImpactImpulseNs = MathF.Max(jt.LastImpactImpulseNs, impactNs);
                if (impactNs >= jt.BreakImpactImpulseNs)
                {
                    BreakJoint(ref jt, anchorW, microTickIndex);
                }
            }
        }

        EvaluateConnectivityAndSplit(world, blastCenterWorld, blastEnergyJoules * 0.25f, microTickIndex);
        return destroyed;
    }

    /// <summary>
    /// Zero-allocation BFS connectivity check over the local voxel grid.
    /// Seeds from ground-anchored cells (resting on solid <paramref name="world"/> or <c>ly == 0</c>),
    /// then detaches every unsupported connected component into an independent <see cref="DynamicVoxelCluster"/>.
    /// </summary>
    public int EvaluateConnectivityAndSplit(
        IVoxelVolume? world,
        Vector3 impulseOriginWorld,
        float impulseMagnitudeNs,
        ulong microTickIndex = 0)
    {
        int totalCells = _gridSizeX * _gridSizeY * _gridSizeZ;
        Array.Clear(_visited, 0, totalCells);
        Array.Clear(_componentLabels, 0, totalCells);

        int qHead = 0;
        int qTail = 0;

        // 1. Seed BFS from ground-supported cells
        for (int y = 0; y < _gridSizeY; y++)
        {
            for (int z = 0; z < _gridSizeZ; z++)
            {
                for (int x = 0; x < _gridSizeX; x++)
                {
                    int idx = GridIndex(x, y, z);
                    if (_gridMaterials[idx] == MaterialId.None) continue;

                    bool anchored = y == 0 && (world == null || world.GetVoxel(_gridOriginX + x, _gridOriginY - 1, _gridOriginZ + z).IsSolid);
                    if (!anchored && world != null)
                    {
                        // Also treat cells resting on solid terrain outside the bottom face as supported
                        if (world.GetVoxel(_gridOriginX + x, _gridOriginY + y - 1, _gridOriginZ + z).IsSolid &&
                            (y == 0 || _gridMaterials[GridIndex(x, y - 1, z)] == MaterialId.None))
                        {
                            anchored = true;
                        }
                    }

                    if (anchored)
                    {
                        _visited[idx] = 1;
                        _bfsQueue[qTail++] = idx;
                    }
                }
            }
        }

        // Propagate ground support via 6-neighbor flood fill
        while (qHead < qTail)
        {
            int cur = _bfsQueue[qHead++];
            DecodeIndex(cur, out int cx, out int cy, out int cz);
            TryEnqueueNeighbor(cx + 1, cy, cz, ref qTail, 1, 0);
            TryEnqueueNeighbor(cx - 1, cy, cz, ref qTail, 1, 0);
            TryEnqueueNeighbor(cx, cy + 1, cz, ref qTail, 1, 0);
            TryEnqueueNeighbor(cx, cy - 1, cz, ref qTail, 1, 0);
            TryEnqueueNeighbor(cx, cy, cz + 1, ref qTail, 1, 0);
            TryEnqueueNeighbor(cx, cy, cz - 1, ref qTail, 1, 0);
        }

        // 2. Discover disconnected unsupported components
        int componentCount = 0;
        for (int i = 0; i < totalCells; i++)
        {
            if (_gridMaterials[i] == MaterialId.None || _visited[i] != 0) continue;
            if (componentCount >= MaxComponentsPerSplit - 1) break;

            byte compId = (byte)(++componentCount);
            _compCellCounts[compId] = 0;
            _compComSums[compId] = Vector3.Zero;
            _compMassSums[compId] = 0.0f;
            _compMins[compId] = new Vector3(float.MaxValue);
            _compMaxs[compId] = new Vector3(float.MinValue);

            qHead = 0;
            qTail = 0;
            _visited[i] = 2;
            _componentLabels[i] = compId;
            _bfsQueue[qTail++] = i;

            while (qHead < qTail)
            {
                int cur = _bfsQueue[qHead++];
                DecodeIndex(cur, out int cx, out int cy, out int cz);
                MaterialId mat = _gridMaterials[cur];
                float m = GetVoxelMassKg(mat);
                Vector3 wp = new(_gridOriginX + cx + 0.5f, _gridOriginY + cy + 0.5f, _gridOriginZ + cz + 0.5f);

                _compCellCounts[compId]++;
                _compComSums[compId] += wp * m;
                _compMassSums[compId] += m;
                _compMins[compId] = Vector3.Min(_compMins[compId], wp - new Vector3(0.5f));
                _compMaxs[compId] = Vector3.Max(_compMaxs[compId], wp + new Vector3(0.5f));

                TryEnqueueNeighbor(cx + 1, cy, cz, ref qTail, 2, compId);
                TryEnqueueNeighbor(cx - 1, cy, cz, ref qTail, 2, compId);
                TryEnqueueNeighbor(cx, cy + 1, cz, ref qTail, 2, compId);
                TryEnqueueNeighbor(cx, cy - 1, cz, ref qTail, 2, compId);
                TryEnqueueNeighbor(cx, cy, cz + 1, ref qTail, 2, compId);
                TryEnqueueNeighbor(cx, cy, cz - 1, ref qTail, 2, compId);
            }
        }

        if (componentCount == 0) return 0;

        // 3. Convert each severed component into a DynamicVoxelCluster (or DebrisParticle if 1 cell)
        int spawnedClusters = 0;
        for (byte comp = 1; comp <= componentCount; comp++)
        {
            int count = _compCellCounts[comp];
            if (count <= 0) continue;

            float mass = MathF.Max(1.0f, _compMassSums[comp]);
            Vector3 com = _compComSums[comp] / mass;

            if (count == 1)
            {
                // Single loose voxel breaks directly into debris particle
                for (int i = 0; i < totalCells; i++)
                {
                    if (_componentLabels[i] != comp) continue;
                    DecodeIndex(i, out int cx, out int cy, out int cz);
                    MaterialId mat = _gridMaterials[i];
                    _gridMaterials[i] = MaterialId.None;
                    _gridHp[i] = 0;
                    if (world != null) world.SetVoxel(_gridOriginX + cx, _gridOriginY + cy, _gridOriginZ + cz, Voxel.Air);
                    Vector3 push = com - impulseOriginWorld;
                    Vector3 vel = push.LengthSquared() > 1e-4f ? Vector3.Normalize(push) * 4.5f : new Vector3(0.0f, 1.5f, 0.0f);
                    DebrisPool.Spawn(com, vel, DeterministicSpin(microTickIndex, cx, cy, cz), mat, 0.45f);
                    break;
                }
                continue;
            }

            int slotIdx = FindFreeClusterSlot();
            if (slotIdx < 0) break;

            if (_clusterCellWriteHead + count > _clusterCells.Length)
            {
                CompactClusterCells();
                if (_clusterCellWriteHead + count > _clusterCells.Length) break;
            }

            int start = _clusterCellWriteHead;
            Vector3 inertia = Vector3.Zero;

            for (int i = 0; i < totalCells; i++)
            {
                if (_componentLabels[i] != comp) continue;
                DecodeIndex(i, out int cx, out int cy, out int cz);
                MaterialId mat = _gridMaterials[i];
                _gridMaterials[i] = MaterialId.None;
                _gridHp[i] = 0;
                if (world != null) world.SetVoxel(_gridOriginX + cx, _gridOriginY + cy, _gridOriginZ + cz, Voxel.Air);

                Vector3 wp = new(_gridOriginX + cx + 0.5f, _gridOriginY + cy + 0.5f, _gridOriginZ + cz + 0.5f);
                Vector3 rel = wp - com;
                _clusterCells[_clusterCellWriteHead++] = new ClusterVoxelCell
                {
                    LocalX = (short)MathF.Round(rel.X),
                    LocalY = (short)MathF.Round(rel.Y),
                    LocalZ = (short)MathF.Round(rel.Z),
                    Material = mat
                };

                float m = GetVoxelMassKg(mat);
                inertia.X += m * (rel.Y * rel.Y + rel.Z * rel.Z + (1.0f / 6.0f));
                inertia.Y += m * (rel.X * rel.X + rel.Z * rel.Z + (1.0f / 6.0f));
                inertia.Z += m * (rel.X * rel.X + rel.Y * rel.Y + (1.0f / 6.0f));
            }

            Vector3 dir = com - impulseOriginWorld;
            float dist = MathF.Max(0.8f, dir.Length());
            Vector3 initVel = (dir / dist) * (impulseMagnitudeNs / MathF.Max(80.0f, mass));
            Vector3 initSpin = Vector3.Cross(dir / dist, Vector3.UnitY) * MathF.Min(3.5f, impulseMagnitudeNs * 0.0005f);

            _clusters[slotIdx] = new DynamicVoxelCluster
            {
                ClusterId = _nextClusterId++,
                Generation = _generationCounter++,
                Position = com,
                Velocity = initVel,
                Orientation = Quaternion.Identity,
                AngularVelocity = initSpin,
                HalfExtents = Vector3.Max(new Vector3(0.5f), (_compMaxs[comp] - _compMins[comp]) * 0.5f),
                InertiaDiagonal = Vector3.Max(new Vector3(12.0f), inertia),
                MassKg = mass,
                InvMass = 1.0f / mass,
                LinearDamping = 0.04f,
                AngularDamping = 0.08f,
                CellStart = start,
                CellCount = _clusterCellWriteHead - start,
                GridOriginX = _gridOriginX,
                GridOriginY = _gridOriginY,
                GridOriginZ = _gridOriginZ,
                IsActive = true
            };

            spawnedClusters++;
            SplitEventCount++;
        }

        RecountActive();
        return spawnedClusters;
    }

    public void StepTick(IVoxelVolume? world, float seaLevelY, ulong microTickIndex)
    {
        StepTick(world, seaLevelY, microTickIndex, Vector3.Zero, Vector3.Zero, out _);
    }

    /// <summary>
    /// Advances all active <see cref="DynamicVoxelCluster"/>s, breakable <see cref="PhysicsJointConstraint"/>s,
    /// and <see cref="DebrisParticlePool"/> by one fixed 60 Hz micro-tick. Zero heap allocations.
    /// </summary>
    public void StepTick(
        IVoxelVolume? world,
        float seaLevelY,
        ulong microTickIndex,
        Vector3 heroFeetPos,
        Vector3 heroHalfExtents,
        out Vector3 heroPushDelta)
    {
        const float dt = SimulationConstants.FixedMicroDeltaTime;
        heroPushDelta = Vector3.Zero;

        // 1. Integrate forces (gravity + Archimedes buoyancy + damping) on active clusters
        for (int i = 0; i < _clusters.Length; i++)
        {
            ref DynamicVoxelCluster c = ref _clusters[i];
            if (!c.IsActive || c.IsStaticAnchor || c.IsSleeping) continue;

            float submerged = SampleClusterBuoyancy(in c, world, seaLevelY, out float avgFluidDensity);
            c.SubmergedFraction01 = submerged;

            float effectiveGravity = GravityMs2;
            if (submerged > 0.0f)
            {
                float clusterDensity = MathF.Max(200.0f, c.MassKg / MathF.Max(1.0f, c.CellCount));
                effectiveGravity *= 1.0f - (avgFluidDensity * submerged / clusterDensity);
                c.Velocity *= MathF.Max(0.0f, 1.0f - (2.4f * submerged) * dt);
                c.AngularVelocity *= MathF.Max(0.0f, 1.0f - (2.0f * submerged) * dt);
            }

            c.Velocity.Y -= effectiveGravity * dt;
            c.Velocity *= MathF.Max(0.0f, 1.0f - c.LinearDamping * dt);
            c.AngularVelocity *= MathF.Max(0.0f, 1.0f - c.AngularDamping * dt);
        }

        // 2. Solve PhysicsJointConstraints and snap overloaded joints
        SolveJoints(dt, microTickIndex);

        // 3. Integrate poses, resolve VoxelWorld collision, and enforce Hero physical contact
        bool hasHero = heroHalfExtents.X > 0.01f && heroHalfExtents.Y > 0.01f;
        Vector3 heroCenter = heroFeetPos + new Vector3(0.0f, heroHalfExtents.Y, 0.0f);

        for (int i = 0; i < _clusters.Length; i++)
        {
            ref DynamicVoxelCluster c = ref _clusters[i];
            if (!c.IsActive || c.IsStaticAnchor || c.IsSleeping) continue;

            c.Position += c.Velocity * dt;
            float angSpeed = c.AngularVelocity.Length();
            if (angSpeed > 1e-4f)
            {
                Quaternion dq = Quaternion.CreateFromAxisAngle(c.AngularVelocity / angSpeed, angSpeed * dt);
                c.Orientation = Quaternion.Normalize(dq * c.Orientation);
            }

            ResolveClusterWorldCollision(ref c, world);

            if (hasHero)
            {
                Vector3 delta = heroCenter - c.Position;
                Vector3 overlap = (heroHalfExtents + c.HalfExtents) - new Vector3(MathF.Abs(delta.X), MathF.Abs(delta.Y), MathF.Abs(delta.Z));
                if (overlap.X > 0.0f && overlap.Y > 0.0f && overlap.Z > 0.0f)
                {
                    if (overlap.X <= overlap.Y && overlap.X <= overlap.Z)
                    {
                        float s = delta.X >= 0.0f ? 1.0f : -1.0f;
                        heroPushDelta.X += s * overlap.X * 0.5f;
                        c.Velocity.X -= s * 1.2f;
                    }
                    else if (overlap.Z <= overlap.Y)
                    {
                        float s = delta.Z >= 0.0f ? 1.0f : -1.0f;
                        heroPushDelta.Z += s * overlap.Z * 0.5f;
                        c.Velocity.Z -= s * 1.2f;
                    }
                    else
                    {
                        float s = delta.Y >= 0.0f ? 1.0f : -1.0f;
                        heroPushDelta.Y += s * overlap.Y * 0.5f;
                        c.Velocity.Y -= s * 0.8f;
                    }
                }
            }

            if (c.IsGrounded && c.Velocity.LengthSquared() < 0.0025f && c.AngularVelocity.LengthSquared() < 0.0025f)
            {
                c.SleepTicks++;
                if (c.SleepTicks >= 45)
                {
                    c.Velocity = Vector3.Zero;
                    c.AngularVelocity = Vector3.Zero;
                    c.IsSleeping = true;
                }
            }
            else
            {
                c.SleepTicks = 0;
            }
        }

        // 4. Step fixed-capacity unmanaged DebrisParticlePool
        DebrisPool.StepTick(world, seaLevelY, dt);
        RecountActive();
    }

    public int CopyActiveClusters(Span<DynamicVoxelCluster> destination)
    {
        int written = 0;
        for (int i = 0; i < _clusters.Length && written < destination.Length; i++)
        {
            if (_clusters[i].IsActive) destination[written++] = _clusters[i];
        }
        return written;
    }

    public int CopyActiveJoints(Span<PhysicsJointConstraint> destination)
    {
        int written = 0;
        for (int i = 0; i < _joints.Length && written < destination.Length; i++)
        {
            if (_joints[i].IsActive) destination[written++] = _joints[i];
        }
        return written;
    }

    private void SolveJoints(float dt, ulong microTickIndex)
    {
        for (int j = 0; j < _joints.Length; j++)
        {
            ref PhysicsJointConstraint jt = ref _joints[j];
            if (!jt.IsActive || jt.IsBroken) continue;

            int idxA = FindClusterIndexById(jt.ClusterA);
            if (idxA < 0)
            {
                jt.IsActive = false;
                continue;
            }

            int idxB = jt.ClusterB >= 0 ? FindClusterIndexById(jt.ClusterB) : -1;
            ref DynamicVoxelCluster a = ref _clusters[idxA];

            Vector3 anchorAWorld = a.Position + Vector3.Transform(jt.LocalAnchorA, a.Orientation);
            Vector3 anchorBWorld = idxB >= 0
                ? _clusters[idxB].Position + Vector3.Transform(jt.LocalAnchorB, _clusters[idxB].Orientation)
                : jt.LocalAnchorB;

            Vector3 error = anchorBWorld - anchorAWorld;
            float invMassSum = a.InvMass + (idxB >= 0 ? _clusters[idxB].InvMass : 0.0f);
            if (invMassSum <= 1e-6f) continue;

            Vector3 correctionImpulse = (error / dt) * (jt.Stiffness / invMassSum) * dt;
            float shearForceN = correctionImpulse.Length() / dt;
            jt.CurrentShearForceN = shearForceN;
            jt.StressRatio01 = Math.Clamp(shearForceN / jt.BreakShearForceN, 0.0f, 1.5f);

            if (shearForceN >= jt.BreakShearForceN)
            {
                BreakJoint(ref jt, (anchorAWorld + anchorBWorld) * 0.5f, microTickIndex);
                continue;
            }

            Vector3 posCorr = error * jt.Stiffness;
            if (!a.IsStaticAnchor)
            {
                float wA = a.InvMass / invMassSum;
                a.Position += posCorr * wA;
                a.Velocity += (posCorr * wA) / dt * 0.35f;
                Vector3 rA = anchorAWorld - a.Position;
                a.AngularVelocity += Vector3.Cross(rA, posCorr * wA) * 0.15f;
            }
            if (idxB >= 0 && !_clusters[idxB].IsStaticAnchor)
            {
                ref DynamicVoxelCluster b = ref _clusters[idxB];
                float wB = b.InvMass / invMassSum;
                b.Position -= posCorr * wB;
                b.Velocity -= (posCorr * wB) / dt * 0.35f;
                Vector3 rB = anchorBWorld - b.Position;
                b.AngularVelocity -= Vector3.Cross(rB, posCorr * wB) * 0.15f;
            }

            // Hinge & Axle angular axis constraints
            if (jt.Type == PhysicsJointType.Hinge || jt.Type == PhysicsJointType.Axle)
            {
                Vector3 worldAxis = Vector3.Normalize(Vector3.Transform(jt.AxisLocal, a.Orientation));
                if (!a.IsStaticAnchor)
                {
                    float proj = Vector3.Dot(a.AngularVelocity, worldAxis);
                    Vector3 axial = worldAxis * proj;
                    Vector3 perp = a.AngularVelocity - axial;
                    float damp = jt.Type == PhysicsJointType.Axle ? 0.92f : 0.75f;
                    a.AngularVelocity = axial + perp * (1.0f - damp);
                }
            }
            else if (jt.Type == PhysicsJointType.WeldAnchor && !a.IsStaticAnchor)
            {
                a.AngularVelocity *= 0.65f;
            }
        }
    }

    private void BreakJoint(ref PhysicsJointConstraint jt, Vector3 worldPos, ulong microTickIndex)
    {
        jt.IsBroken = true;
        jt.StressRatio01 = 1.0f;
        BrokenJointCount++;

        for (int s = 0; s < 4; s++)
        {
            Vector3 spin = DeterministicSpin(microTickIndex + (ulong)s, (int)worldPos.X, (int)worldPos.Y, s);
            Vector3 vel = spin * 0.6f + new Vector3(0.0f, 1.8f, 0.0f);
            DebrisPool.Spawn(worldPos, vel, spin, MaterialId.MetalIron, 0.18f, 8.0f);
        }
    }

    private void ResolveClusterWorldCollision(ref DynamicVoxelCluster c, IVoxelVolume? world)
    {
        if (world == null)
        {
            if (c.Position.Y - c.HalfExtents.Y < 0.0f)
            {
                c.Position.Y = c.HalfExtents.Y;
                if (c.Velocity.Y < 0.0f) c.Velocity.Y = -c.Velocity.Y * 0.25f;
                c.Velocity.X *= 0.78f;
                c.Velocity.Z *= 0.78f;
                c.IsGrounded = true;
            }
            return;
        }

        c.IsGrounded = false;
        int end = Math.Min(_clusterCells.Length, c.CellStart + c.CellCount);
        for (int idx = c.CellStart; idx < end; idx++)
        {
            ref readonly ClusterVoxelCell cell = ref _clusterCells[idx];
            Vector3 local = new(cell.LocalX, cell.LocalY, cell.LocalZ);
            Vector3 worldCell = c.Position + Vector3.Transform(local, c.Orientation);

            int wx = (int)MathF.Floor(worldCell.X);
            int wy = (int)MathF.Floor(worldCell.Y - 0.5f);
            int wz = (int)MathF.Floor(worldCell.Z);

            if (world.GetVoxel(wx, wy, wz).IsSolid)
            {
                float penY = (wy + 1.0f) - (worldCell.Y - 0.5f);
                if (penY > 0.0f && penY < 1.25f)
                {
                    c.Position.Y += penY;
                    if (c.Velocity.Y < 0.0f)
                    {
                        float impactImpulse = MathF.Abs(c.Velocity.Y) * c.MassKg;
                        if (impactImpulse > 1800.0f)
                        {
                            DebrisPool.Spawn(worldCell, new Vector3(0.0f, 1.5f, 0.0f), Vector3.One * 2.5f, cell.Material, 0.22f);
                        }
                        c.Velocity.Y = MathF.Abs(c.Velocity.Y) > 1.2f ? -c.Velocity.Y * 0.22f : 0.0f;
                    }
                    c.Velocity.X *= 0.80f;
                    c.Velocity.Z *= 0.80f;
                    c.AngularVelocity *= 0.82f;
                    c.IsGrounded = true;
                }
            }
        }
    }

    private float SampleClusterBuoyancy(in DynamicVoxelCluster c, IVoxelVolume? world, float seaLevelY, out float fluidDensity)
    {
        fluidDensity = WaterDensityKgM3;
        if (c.CellCount <= 0) return 0.0f;

        int submergedCells = 0;
        int end = Math.Min(_clusterCells.Length, c.CellStart + c.CellCount);
        for (int i = c.CellStart; i < end; i++)
        {
            ref readonly ClusterVoxelCell cell = ref _clusterCells[i];
            Vector3 wp = c.Position + Vector3.Transform(new Vector3(cell.LocalX, cell.LocalY, cell.LocalZ), c.Orientation);
            bool inFluid = wp.Y < seaLevelY;
            if (!inFluid && world != null)
            {
                Voxel v = world.GetVoxel((int)MathF.Floor(wp.X), (int)MathF.Floor(wp.Y), (int)MathF.Floor(wp.Z));
                if (v.IsFluid) inFluid = true;
            }
            if (inFluid) submergedCells++;
        }

        return submergedCells / (float)c.CellCount;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void TryEnqueueNeighbor(int x, int y, int z, ref int qTail, byte visitMark, byte compLabel)
    {
        if ((uint)x >= (uint)_gridSizeX || (uint)y >= (uint)_gridSizeY || (uint)z >= (uint)_gridSizeZ) return;
        int nIdx = GridIndex(x, y, z);
        if (_visited[nIdx] != 0 || _gridMaterials[nIdx] == MaterialId.None) return;
        _visited[nIdx] = visitMark;
        _componentLabels[nIdx] = compLabel;
        _bfsQueue[qTail++] = nIdx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DecodeIndex(int idx, out int x, out int y, out int z)
    {
        int layer = _gridSizeX * _gridSizeZ;
        y = idx / layer;
        int rem = idx - (y * layer);
        z = rem / _gridSizeX;
        x = rem - (z * _gridSizeX);
    }

    private Vector3 GetJointWorldAnchor(in PhysicsJointConstraint jt)
    {
        int idxA = FindClusterIndexById(jt.ClusterA);
        if (idxA >= 0)
        {
            return _clusters[idxA].Position + Vector3.Transform(jt.LocalAnchorA, _clusters[idxA].Orientation);
        }
        return jt.LocalAnchorB;
    }

    private int FindFreeClusterSlot()
    {
        for (int i = 0; i < _clusters.Length; i++)
        {
            if (!_clusters[i].IsActive) return i;
        }
        return -1;
    }

    private int FindClusterIndexById(int clusterId)
    {
        for (int i = 0; i < _clusters.Length; i++)
        {
            if (_clusters[i].IsActive && _clusters[i].ClusterId == clusterId) return i;
        }
        return -1;
    }

    private void CompactClusterCells()
    {
        int write = 0;
        for (int i = 0; i < _clusters.Length; i++)
        {
            ref DynamicVoxelCluster c = ref _clusters[i];
            if (!c.IsActive || c.CellCount <= 0) continue;
            if (c.CellStart != write)
            {
                for (int k = 0; k < c.CellCount; k++)
                {
                    _clusterCells[write + k] = _clusterCells[c.CellStart + k];
                }
                c.CellStart = write;
            }
            write += c.CellCount;
        }
        _clusterCellWriteHead = write;
    }

    private void RecountActive()
    {
        int clusters = 0;
        for (int i = 0; i < _clusters.Length; i++)
        {
            if (_clusters[i].IsActive) clusters++;
        }
        int joints = 0;
        for (int i = 0; i < _joints.Length; i++)
        {
            if (_joints[i].IsActive && !_joints[i].IsBroken) joints++;
        }
        ActiveClusterCount = clusters;
        ActiveJointCount = joints;
    }

    private static float GetVoxelMassKg(MaterialId mat)
    {
        float d = MaterialRegistry.GetProperties(mat).SolidDensity;
        return d > 10.0f ? d : 1800.0f;
    }

    private static ushort ComputeMaterialHp(MaterialId mat)
    {
        float yield = MaterialRegistry.GetProperties(mat).ShearFracture;
        return (ushort)Math.Clamp((int)(yield / 2500.0f) + 40, 25, 1200);
    }

    private static Vector3 DeterministicSpin(ulong tick, int x, int y, int z)
    {
        uint h = (uint)(tick * 2654435761UL) ^ (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791);
        float sx = ((h & 0xFF) / 255.0f - 0.5f) * 8.0f;
        float sy = (((h >> 8) & 0xFF) / 255.0f - 0.5f) * 8.0f;
        float sz = (((h >> 16) & 0xFF) / 255.0f - 0.5f) * 8.0f;
        return new Vector3(sx, sy, sz);
    }
}
