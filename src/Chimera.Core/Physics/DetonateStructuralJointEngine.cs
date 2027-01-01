using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Contracts;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

public enum StructuralJointType : byte
{
    Hinge = 0,              // Barn doors, shutters, gates (strong shear along pin, weak blast tear-out)
    MortiseTenonTimber = 1, // Wooden beams, trusses, framing (flexes under bending, snaps under high torque)
    MasonryMortar = 2,      // Stone/brick walls (high compression, brittle tension/shear)
    SteelBolt = 3,          // High-tensile structural anchor
    Nail = 4                // Plank end-fastener (pulls out before dry wood snaps, letting planks fly intact!)
}

/// <summary>
/// Unmanaged Detonate-style architectural rigid body component (barn door, 1x4x40 plank, beam, stone pillar)
/// using Flyweight Copy-on-Write semantics: HasCustomMicroDamage == false means zero custom micro-voxel
/// divergence from the shared archetype until directly carved or smashed.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct StructuralBody
{
    public int Id;
    public Vector3 Position;
    public Vector3 Velocity;
    public Quaternion Orientation;
    public Vector3 AngularVelocity;
    public Vector3 HalfExtents;
    public Vector3 PrimaryNormal; // Used for blast/wind overpressure surface-area integration
    public Vector3 GrainAxis;     // Wood fiber / strata orientation along long axis
    public float BaseMassKg;
    public float Moisture01;            // [0..1] Continuous moisture slider (damp wood loses bending yield strength)
    public float MaxFlexMomentNm;       // Euler-Bernoulli mid-span bending failure threshold (N*m)
    public float CenterFlexStressRatio; // Live bending stress ratio M / M_yield (1.0 = mid-plank snap!)
    public MaterialId Material;
    public bool IsStaticAnchor;
    public bool IsActive;
    public bool IsSupportedByGraph;
    public bool WasInFluid;
    public bool HasSplitFromFlex;
    public bool HasCustomMicroDamage;   // Flyweight Copy-on-Write flag (false = untouched archetype)
    public int InitialMicroVoxelCount;  // Exact isotropic cell count at creation (e.g. 160 for 4x1x40 plank, 512 for 1m block)
    public int MicroVoxelCount;
    public uint BodyGeneration;         // Incremented on spawn / ring-recycle so presenters never serve stale meshes
    public byte SleepTicks;
    public bool IsSleeping;
    public bool IsMinedBigChunk;
    public SheathPropArchetype SheathArchetype;
    public float SheathCurvature01;
    public IsotropicMicroVoxelGrid MicroGrid;

    public readonly float EffectiveMassKg =>
        MathF.Max(0.5f, BaseMassKg * (InitialMicroVoxelCount > 0 ? MicroVoxelCount / (float)InitialMicroVoxelCount : 1.0f));

    /// <summary>
    /// Continuous moisture-degraded bending yield moment (Crimson Desert damp-timber warping/weakening).
    /// Dry wood (0.0) keeps 100% strength; saturated wood (1.0) drops smoothly to 42% strength.
    /// </summary>
    public readonly float EffectiveFlexMomentNm =>
        MaxFlexMomentNm * (1.0f - 0.58f * Math.Clamp(Moisture01, 0.0f, 1.0f));

    /// <summary>
    /// Projected panel area facing a blast wave direction for realistic Detonate-style overpressure ripping.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float ComputeExposedAreaM2(Vector3 blastDirectionNormalized)
    {
        float wx = HalfExtents.X * 2.0f;
        float wy = HalfExtents.Y * 2.0f;
        float wz = HalfExtents.Z * 2.0f;
        Vector3 worldNormal = Vector3.Transform(PrimaryNormal, Orientation);
        float faceDot = MathF.Abs(Vector3.Dot(worldNormal, blastDirectionNormalized));
        float mainPanelArea = MathF.Max(wx * wy, MathF.Max(wy * wz, wx * wz));
        float crossSectionFloor = MathF.Min(wx * wy, MathF.Min(wy * wz, wx * wz));
        return crossSectionFloor + (mainPanelArea - crossSectionFloor) * faceDot;
    }
}

/// <summary>
/// Breakable Detonate-style structural joint connecting two bodies with real tension, shear, and bending limits.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct StructuralJoint
{
    public int BodyA;
    public int BodyB;
    public Vector3 AnchorWorldPos;
    public StructuralJointType Type;
    public float MaxTensileForceN;
    public float MaxShearForceN;
    public float MaxBendingTorqueNm;
    public float LastStressRatio;
    public bool IsBroken;
}

/// <summary>
/// Tiered debris particle emitted when micro-voxels shatter on high-energy impact or blast carving.
/// Consumed directly by Godot MultiMeshInstance3D (zero rigid-body solver cost).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct MicroDebrisParticle
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 AngularVelocity;
    public Vector3 HalfExtents;
    public Quaternion Orientation;
    public MaterialId Material;
    public DebrisFractureShape ShapeKind;
    public float ScaleMeters;
    public float MassKg;
    public float CompressionStrain01;
    public float AgeSeconds;
    public byte SleepTicks;
    public bool IsActive;
    public bool IsSleeping;
    public bool WasInFluid;
    public bool IsOversizedBigChunk;
}

/// <summary>
/// Unmanaged read-only fluid splash event emitted when a blasted structural body or 12.5cm debris
/// plunges into water or magma. Consumed by Godot presentation to trigger splash particles.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct FluidSplashEvent
{
    public Vector3 Position;
    public float ImpactSpeed;
    public float VolumeM3;
    public bool IsMagma;
}

/// <summary>
/// Hybrid Detonate (Wildebeest Games) x Teardown (Tuxedo Labs) Structural Destruction & Micro-Voxel Physics Engine.
/// - Detonate layer: Real gravity load-bearing stress graph, breakable joints/hinges, and blast shockwave
///   overpressure integration (rips intact barn doors off hinges and snaps overloaded beams under weight).
/// - Teardown layer: 64-byte Copy-on-Write 8x8x8 (12.5cm) micro-voxel carving + bitwise flood-fill shatter
///   when flying bodies slam into terrain or sustain direct explosive trauma.
/// Zero steady-state heap allocations; pure C# Model-View isolated.
/// </summary>
public sealed partial class DetonateStructuralJointEngine : ISimulationTickable
{
    public const float GravityMs2 = 9.81f;
    public const float FixedDeltaSeconds = 1.0f / 60.0f;
    private const int HashTableSize = 4096;
    private const int HashMask = HashTableSize - 1;
    private const int CompactedChunkRingCapacity = 512;
    private const int MaxArchivedDebris = 4096;
    private const int MaxArchivedBodies = 256;

    private readonly ContiguousBuffer<StructuralBody> _bodies;
    private readonly ContiguousBuffer<StructuralJoint> _joints;
    private readonly MicroDebrisParticle[] _debris;
    private readonly FluidSplashEvent[] _splashEvents = new FluidSplashEvent[64];
    private readonly object _splashLock = new();
    private readonly int[] _bfsQueue;
    private readonly bool[] _visited;
    private readonly float[] _accumulatedLoadN;
    private readonly (int X, int Y, int Z)[] _treeBfsQueue = new (int, int, int)[256];
    private readonly System.Collections.Generic.HashSet<(int X, int Y, int Z)> _treeVisited = new(256);

    // Phase 3A/3B pre-allocated zero-GC solver, spatial hash, compaction & archive buffers
    private readonly ContactConstraint[] _contacts;
    private readonly int[] _hashHeads = new int[HashTableSize];
    private readonly int[] _hashNext;
    private readonly int[] _largeBodyIndices;
    private readonly bool[] _bodySupported;
    private readonly bool[] _debrisSupported;
    private readonly float[] _debrisPeakImpactSpeed;
    private readonly byte[] _debrisShatteredThisTick;
    private readonly CompactedChunkCoord[] _compactedChunks = new CompactedChunkCoord[CompactedChunkRingCapacity];
    private readonly ArchivedDebrisRecord[] _archivedDebris = new ArchivedDebrisRecord[MaxArchivedDebris];
    private readonly ArchivedBodyRecord[] _archivedBodies = new ArchivedBodyRecord[MaxArchivedBodies];

    private int _bodyCount;
    private int _jointCount;
    private int _debrisCursor;
    private int _debrisCompactCursor;
    private int _splashCount;
    private int _contactCount;
    private int _largeBodyCount;
    private int _compactedChunkHead;
    private int _compactedChunkCount;
    private int _archivedDebrisCursor;
    private int _archivedBodyCursor;
    private float _groundPlaneY;
    private uint _bodyGenerationCounter;
    private VoxelWorld? _boundVoxelWorld;
    private IVoxelVolume? _lastStepWorld;
    private UnifiedPotentialField? _unifiedField;
    private CausalFluxBus? _fluxBus;
    private ulong _currentMicroTick;
    private Vector3 _observerPosition;
    private bool _hasObserverPosition;

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> for routing blast and joint detachment impulses.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? field) => _unifiedField = field;

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for emitting <see cref="CausalFluxKind.KineticShockwave"/> quanta.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? bus) => _fluxBus = bus;

    private ulong ResolveEmitTick() =>
        _unifiedField != null ? Math.Max(_currentMicroTick, _unifiedField.CurrentMicroTick) : _currentMicroTick;

    private void EmitBlastImpulseToFieldAndBus(Vector3 blastOrigin, float peakOverpressurePa, float fireballRadiusMeters)
    {
        if (!float.IsFinite(blastOrigin.X) || !float.IsFinite(blastOrigin.Y) || !float.IsFinite(blastOrigin.Z))
            return;
        if (!float.IsFinite(peakOverpressurePa) || peakOverpressurePa <= 0.0f)
            return;

        if (_unifiedField != null)
        {
            int bx = (int)MathF.Floor(blastOrigin.X);
            int by = (int)MathF.Floor(blastOrigin.Y);
            int bz = (int)MathF.Floor(blastOrigin.Z);
            float damageDelta = Math.Clamp(peakOverpressurePa / 2_000_000.0f, 0.0f, 0.5f);
            float waveKick = Math.Clamp(peakOverpressurePa / 25_000.0f, 0.05f, 20.0f);
            _unifiedField.AddElasticStress(bx, by, bz, peakOverpressurePa, damageDelta, waveKick);
            _unifiedField.AccumulateStressImpulse(bx, by, bz, peakOverpressurePa * 0.14f);
            _unifiedField.AddCrustalImpulse(bx, bz, peakOverpressurePa * 0.25f, Math.Clamp(peakOverpressurePa / 50_000.0f, 0.05f, 10.0f));
        }

        if (_fluxBus != null)
        {
            float safeRadius = float.IsFinite(fireballRadiusMeters) ? Math.Clamp(fireballRadiusMeters * 2.5f, 4.0f, 64.0f) : 12.0f;
            float shockMag = Math.Clamp(peakOverpressurePa / 50_000.0f, 0.25f, 10.0f);
            _fluxBus.Emit(CausalFluxQuantum.Create(
                blastOrigin,
                shockMag,
                safeRadius,
                ResolveEmitTick(),
                CausalFluxKind.KineticShockwave,
                sourcePillarId: 12));
        }
    }

    private void EmitJointDetachmentImpulse(in StructuralJoint joint, float impulseNs)
    {
        if (_unifiedField == null && _fluxBus == null)
            return;
        if (!float.IsFinite(joint.AnchorWorldPos.X) || !float.IsFinite(joint.AnchorWorldPos.Y) || !float.IsFinite(joint.AnchorWorldPos.Z))
            return;

        float safeImpulse = float.IsFinite(impulseNs) && impulseNs > 0.0f ? impulseNs : 100.0f;

        if (_unifiedField != null)
        {
            int ax = (int)MathF.Floor(joint.AnchorWorldPos.X);
            int ay = (int)MathF.Floor(joint.AnchorWorldPos.Y);
            int az = (int)MathF.Floor(joint.AnchorWorldPos.Z);
            float stressPa = MathF.Max(1000.0f, MathF.Max(joint.MaxShearForceN, joint.MaxTensileForceN));
            float waveKick = Math.Clamp(safeImpulse * 0.002f, 0.05f, 10.0f);
            _unifiedField.AddElasticStress(ax, ay, az, stressPa, deltaFractureDamage01: 0.25f, deltaWaveImpulse: waveKick);
            _unifiedField.AccumulateStressImpulse(ax, ay, az, safeImpulse);
        }

        if (_fluxBus != null)
        {
            float mag = Math.Clamp(safeImpulse * 0.001f, 0.15f, 5.0f);
            _fluxBus.Emit(CausalFluxQuantum.Create(
                joint.AnchorWorldPos,
                mag,
                8.0f,
                ResolveEmitTick(),
                CausalFluxKind.KineticShockwave,
                sourcePillarId: 12));
        }
    }

    public int BodyCount => _bodyCount;
    public int JointCount => _jointCount;
    public int BrokenJointCount { get; private set; }
    public int TotalMicroVoxelsCarved { get; private set; }
    public int ActiveDebrisCount { get; private set; }
    public int SleepingDebrisCount { get; private set; }
    public int ArchivedDebrisCount { get; private set; }
    public int TotalDebrisMergedCount { get; private set; }
    public int TotalDebrisCompactedCount { get; private set; }
    public int TotalBrittleShatters { get; private set; }
    public int LastContactCount { get; private set; }
    public int MicroMeshRevision { get; private set; }
    public int TotalFluidSplashes { get; private set; }
    public int TotalTerrainBounces { get; private set; }
    public int CenterFlexSplitCount { get; private set; }
    public int IntactPlanksDetachedCount { get; private set; }
    public int CustomMicroDamageBodyCount { get; private set; }
    public int ShatteredSheathPropCount { get; private set; }
    public long WorldVoxelsMutatedCount { get; private set; }

    // Live Rankine Vortex Tornado state (0-alloc pure C# aerodynamics)
    public bool IsTornadoActive { get; private set; }
    public Vector3 TornadoPosition { get; private set; }
    public Vector3 TornadoSweepVelocity { get; private set; }
    public float TornadoCoreRadiusM { get; private set; } = 3.8f;
    public float TornadoPeakWindMs { get; private set; } = 74.0f;
    public float TornadoUpdraftMs { get; private set; } = 36.0f;
    private float _tornadoElapsedSeconds;
    private float _tornadoMaxDurationSeconds = 18.0f;
    private uint _tornadoRunCounter;
    private uint _deckSpawnCounter;

    public ReadOnlySpan<StructuralBody> Bodies => _bodies.AsReadOnlySpan().Slice(0, _bodyCount);
    public ReadOnlySpan<StructuralJoint> Joints => _joints.AsReadOnlySpan().Slice(0, _jointCount);
    public ReadOnlySpan<MicroDebrisParticle> Debris => _debris.AsSpan();

    public DetonateStructuralJointEngine(
        int maxBodies = 256,
        int maxJoints = 512,
        int maxDebris = 2048,
        float groundPlaneY = 0.0f)
    {
        _bodies = new ContiguousBuffer<StructuralBody>(maxBodies) { Count = maxBodies };
        _joints = new ContiguousBuffer<StructuralJoint>(maxJoints) { Count = maxJoints };
        _debris = new MicroDebrisParticle[maxDebris];
        _bfsQueue = new int[maxBodies];
        _visited = new bool[maxBodies];
        _accumulatedLoadN = new float[maxBodies];
        _contacts = new ContactConstraint[Math.Max(2048, maxBodies * 8 + maxDebris * 2)];
        _hashNext = new int[maxBodies + maxDebris];
        _largeBodyIndices = new int[maxBodies];
        _bodySupported = new bool[maxBodies];
        _debrisSupported = new bool[maxDebris];
        _debrisPeakImpactSpeed = new float[maxDebris];
        _debrisShatteredThisTick = new byte[maxDebris];
        _groundPlaneY = groundPlaneY;
        Array.Fill(_hashHeads, -1);
    }

    public void SetGroundPlaneY(float y) => _groundPlaneY = y;

    public void Clear()
    {
        _bodyCount = 0;
        _jointCount = 0;
        BrokenJointCount = 0;
        TotalMicroVoxelsCarved = 0;
        ActiveDebrisCount = 0;
        SleepingDebrisCount = 0;
        ArchivedDebrisCount = 0;
        TotalDebrisMergedCount = 0;
        TotalDebrisCompactedCount = 0;
        TotalBrittleShatters = 0;
        LastContactCount = 0;
        CenterFlexSplitCount = 0;
        IntactPlanksDetachedCount = 0;
        CustomMicroDamageBodyCount = 0;
        ShatteredSheathPropCount = 0;
        IsTornadoActive = false;
        _tornadoElapsedSeconds = 0.0f;
        MicroMeshRevision++;
        _debrisCursor = 0;
        _debrisCompactCursor = 0;
        _contactCount = 0;
        _largeBodyCount = 0;
        _compactedChunkHead = 0;
        _compactedChunkCount = 0;
        _archivedDebrisCursor = 0;
        _archivedBodyCursor = 0;
        Array.Clear(_debris);
        Array.Clear(_archivedDebris);
        Array.Clear(_archivedBodies);
        Array.Fill(_hashHeads, -1);
    }

    public int AddBody(
        Vector3 position,
        Vector3 halfExtents,
        Vector3 primaryNormal,
        float massKg,
        MaterialId material,
        bool isStaticAnchor = false)
    {
        if (_bodyCount >= _bodies.Capacity) return -1;
        int id = _bodyCount++;
        var grid = IsotropicMicroVoxelGrid.CreateFullForExtents(halfExtents);
        int cellCount = grid.TotalCapacity;
        float resolvedMass = massKg > 0f ? massKg : ComputeAuthoritativeMassKg(halfExtents, material, moisture01: 0f);

        _bodies[id] = new StructuralBody
        {
            Id = id,
            Position = position,
            Velocity = Vector3.Zero,
            Orientation = Quaternion.Identity,
            AngularVelocity = Vector3.Zero,
            HalfExtents = halfExtents,
            PrimaryNormal = primaryNormal.LengthSquared() > 1e-6f ? Vector3.Normalize(primaryNormal) : Vector3.UnitZ,
            GrainAxis = InferLongAxis(halfExtents),
            BaseMassKg = MathF.Max(1.0f, resolvedMass),
            Moisture01 = 0.0f,
            MaxFlexMomentNm = ComputeAuthoritativeFlexMomentNm(halfExtents, material),
            CenterFlexStressRatio = 0.0f,
            Material = material,
            IsStaticAnchor = isStaticAnchor,
            IsActive = true,
            IsSupportedByGraph = isStaticAnchor,
            HasSplitFromFlex = false,
            HasCustomMicroDamage = false,
            InitialMicroVoxelCount = cellCount,
            MicroVoxelCount = cellCount,
            BodyGeneration = ++_bodyGenerationCounter,
            MicroGrid = grid
        };
        if (_bodyCount < 0) { } // no-op anchor
        return id;
    }

    /// <summary>
    /// Phase 5A: Spawns a dynamic or anchored hybrid AAA sheath + destructible micro-voxel body.
    /// </summary>
    public int SpawnSheathPropBody(
        SheathPropArchetype archetype,
        Vector3 worldCenterPos,
        Quaternion orientation,
        Vector3 initialVelocity,
        MaterialId materialOverride = MaterialId.None,
        bool isStaticAnchor = false)
    {
        if (archetype == SheathPropArchetype.None) return -1;

        HybridSheathProfile prof = HybridSheathVoxelRegistry.GetProfile(archetype);
        IsotropicMicroVoxelGrid isoGrid = HybridSheathVoxelRegistry.BuildMicroGrid(archetype);
        int popCount = isoGrid.PopCount();
        if (popCount <= 0) return -1;

        int id;
        if (_bodyCount < _bodies.Capacity)
        {
            id = _bodyCount++;
        }
        else
        {
            id = -1;
            for (int i = 0; i < _bodies.Capacity; i++)
            {
                if (!_bodies[i].IsStaticAnchor)
                {
                    id = i;
                    break;
                }
            }
            if (id < 0) return -1;
        }

        MaterialId mat = materialOverride != MaterialId.None ? materialOverride : prof.DefaultMaterial;
        Vector3 halfExt = prof.HalfExtents;
        float baseMassKg = ComputeAuthoritativeMassKg(halfExt, mat, 0.0f);

        _bodies[id] = new StructuralBody
        {
            Id = id,
            Position = worldCenterPos,
            Velocity = initialVelocity,
            Orientation = orientation == default ? Quaternion.Identity : Quaternion.Normalize(orientation),
            AngularVelocity = Vector3.Zero,
            HalfExtents = halfExt,
            PrimaryNormal = Vector3.UnitY,
            GrainAxis = Vector3.UnitY,
            BaseMassKg = baseMassKg,
            Moisture01 = 0.0f,
            MaxFlexMomentNm = ComputeAuthoritativeFlexMomentNm(halfExt, mat),
            CenterFlexStressRatio = 0.0f,
            Material = mat,
            IsStaticAnchor = isStaticAnchor,
            IsActive = true,
            IsSupportedByGraph = isStaticAnchor,
            HasSplitFromFlex = false,
            HasCustomMicroDamage = false,
            InitialMicroVoxelCount = popCount,
            MicroVoxelCount = popCount,
            BodyGeneration = ++_bodyGenerationCounter,
            SheathArchetype = archetype,
            SheathCurvature01 = prof.SheathCurvature01,
            MicroGrid = isoGrid
        };
        MicroMeshRevision++;
        return id;
    }

    public int AddPlankBody(
        Vector3 position,
        Vector3 halfExtents,
        Vector3 primaryNormal,
        Vector3 grainAxis,
        float massKg,
        MaterialId material,
        float moisture01,
        float maxFlexMomentNm = 0f)
    {
        float m01 = Math.Clamp(moisture01, 0.0f, 1.0f);
        float authMass = massKg > 0f ? massKg : ComputeAuthoritativeMassKg(halfExtents, material, m01);
        int id = AddBody(position, halfExtents, primaryNormal, authMass, material, isStaticAnchor: false);
        if (id < 0) return -1;
        _bodies[id].GrainAxis = grainAxis.LengthSquared() > 1e-6f ? Vector3.Normalize(grainAxis) : Vector3.UnitZ;
        _bodies[id].Moisture01 = m01;
        _bodies[id].MaxFlexMomentNm = maxFlexMomentNm > 0f
            ? MathF.Max(50.0f, maxFlexMomentNm)
            : ComputeAuthoritativeFlexMomentNm(halfExtents, material);
        return id;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 InferLongAxis(Vector3 halfExtents)
    {
        if (halfExtents.X >= halfExtents.Y && halfExtents.X >= halfExtents.Z) return Vector3.UnitX;
        if (halfExtents.Y >= halfExtents.Z) return Vector3.UnitY;
        return Vector3.UnitZ;
    }

    /// <summary>
    /// Computes authoritative body mass (kg) strictly from MaterialRegistry.GetProperties(material).SolidDensity
    /// multiplied by exact 3D volume (m^3), plus absorbed water mass for moist organic timber.
    /// Zero hardcoded material ternaries.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeAuthoritativeMassKg(Vector3 halfExtents, MaterialId material, float moisture01 = 0f)
    {
        var props = MaterialRegistry.GetProperties(material);
        float density = MathF.Max(100.0f, props.SolidDensity);
        float volumeM3 = (halfExtents.X * 2.0f) * (halfExtents.Y * 2.0f) * (halfExtents.Z * 2.0f);
        float dryMass = volumeM3 * density;
        // Organic woods absorb up to ~25% of their pore volume in water when saturated
        float waterAbsorptionMass = MaterialRegistry.IsWood(material)
            ? volumeM3 * 1000.0f * 0.25f * Math.Clamp(moisture01, 0.0f, 1.0f)
            : 0.0f;
        return MathF.Max(0.5f, dryMass + waterAbsorptionMass);
    }

    /// <summary>
    /// Computes authoritative Euler-Bernoulli bending yield moment (N*m) strictly from MaterialRegistry
    /// (TensileYield &amp; CompressiveYield) and rectangular beam section modulus Z = b * h^2 / 6.
    /// Works universally for ALL registered materials (WoodOak, WoodPine, WoodRedwood, WoodTowerCap, rocks, metals).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeAuthoritativeFlexMomentNm(Vector3 halfExtents, MaterialId material)
    {
        var props = MaterialRegistry.GetProperties(material);
        float wx = halfExtents.X * 2.0f;
        float wy = halfExtents.Y * 2.0f;
        float wz = halfExtents.Z * 2.0f;
        float h = MathF.Min(wx, MathF.Min(wy, wz));
        float maxDim = MathF.Max(wx, MathF.Max(wy, wz));
        float b = MathF.Max(0.08f, wx + wy + wz - h - maxDim);
        float sectionModulus = (b * h * h) / 6.0f;

        // Authoritative flexural stress from geometric mean of DF TensileYield and CompressiveYield (kPa -> Pa)
        const float EffectiveTimberFlitchFactor = 0.055f; // Effective notched/layered timber bearing fraction of gross section modulus
        float tensileKpa = MathF.Max(500.0f, props.TensileYield);
        float compressiveKpa = MathF.Max(500.0f, props.CompressiveYield);
        float flexuralYieldPa = MathF.Sqrt(tensileKpa * compressiveKpa) * 1000.0f;
        return MathF.Max(350.0f, flexuralYieldPa * sectionModulus * EffectiveTimberFlitchFactor);
    }

    /// <summary>
    /// Derives authoritative fastener joint capacities (N, N, N*m) from MaterialRegistry ShearYield &amp; TensileYield,
    /// sized for authentic SolidDensity * Volume structural timber loads (SF >= 1.5 under static gravity,
    /// clean nail rip-out vs bolted mid-span flex snap under EF4 tornado &amp; blast loads).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (float MaxTensileN, float MaxShearN, float MaxTorqueNm) ComputeAuthoritativeJointStrength(
        MaterialId material,
        StructuralJointType type)
    {
        var props = MaterialRegistry.GetProperties(material);
        // RawMaterialProperties.ShearYield and TensileYield are in kPa (Oak = 10,000 kPa and 90,000 kPa)
        float shearKpa = MathF.Max(1000.0f, props.ShearYield);
        float tensileKpa = MathF.Max(2000.0f, props.TensileYield);
        float shearScale = shearKpa / 10000.0f;     // Dimensionless ratio normalized to Oak (10,000 kPa = 10 MPa)
        float tensileScale = tensileKpa / 90000.0f; // Dimensionless ratio normalized to Oak (90,000 kPa = 90 MPa)
        float matFactor = 0.55f * shearScale + 0.45f * tensileScale;

        return type switch
        {
            StructuralJointType.Nail => (2600f * matFactor, 4200f * matFactor, 5400f * matFactor),
            StructuralJointType.Hinge => (5200f * matFactor, 4800f * matFactor, 3600f * matFactor),
            StructuralJointType.MortiseTenonTimber => (42000f * matFactor, 38000f * matFactor, 44000f * matFactor),
            StructuralJointType.MasonryMortar => (14000f * matFactor, 12500f * matFactor, 11000f * matFactor),
            StructuralJointType.SteelBolt => (16500f * matFactor, 15000f * matFactor, 18000f * matFactor),
            _ => (4500f * matFactor, 4500f * matFactor, 4000f * matFactor)
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsWetFluidVoxel(in Voxel v) =>
        v.IsFluid || v.Material == MaterialId.LiquidWater;

    /// <summary>
    /// Samples authentic real-world moisture [0..1] directly from VoxelWorld cell sliders,
    /// 6-neighbor fluid adjacency (rivers/lakes/seepage), and live ambient weather humidity/rainfall.
    /// Zero fake loop-index moisture!
    /// </summary>
    public static float SampleWorldMoisture01(IVoxelVolume? world, Vector3 worldPos, float ambientWeatherMoisture01 = 0.0f)
    {
        float moisture = Math.Clamp(ambientWeatherMoisture01, 0.0f, 1.0f);
        if (world == null) return moisture;

        int vx = (int)MathF.Floor(worldPos.X);
        int vy = (int)MathF.Floor(worldPos.Y);
        int vz = (int)MathF.Floor(worldPos.Z);

        // Sample cell itself + ground directly beneath + 4 horizontal neighbors
        Voxel center = world.GetVoxel(vx, vy, vz);
        if (IsWetFluidVoxel(in center)) return 1.0f;
        moisture = MathF.Max(moisture, center.Sliders.MoistureSlider);

        Voxel below = world.GetVoxel(vx, vy - 1, vz);
        if (IsWetFluidVoxel(in below)) return 0.95f;
        moisture = MathF.Max(moisture, below.Sliders.MoistureSlider * 0.92f);

        for (int i = 0; i < 4; i++)
        {
            int nx = vx + (i == 0 ? 1 : i == 1 ? -1 : 0);
            int nz = vz + (i == 2 ? 1 : i == 3 ? -1 : 0);
            Voxel nb = world.GetVoxel(nx, vy, nz);
            if (IsWetFluidVoxel(in nb)) moisture = MathF.Max(moisture, 0.88f);
            else moisture = MathF.Max(moisture, nb.Sliders.MoistureSlider * 0.75f);
        }

        return Math.Clamp(moisture, 0.0f, 1.0f);
    }

    public int AddJoint(
        int bodyA,
        int bodyB,
        Vector3 anchorWorldPos,
        StructuralJointType type,
        float maxTensileForceN,
        float maxShearForceN,
        float maxBendingTorqueNm)
    {
        if (_jointCount >= _joints.Capacity) return -1;
        if ((uint)bodyA >= (uint)_bodyCount || (uint)bodyB >= (uint)_bodyCount) return -1;

        int idx = _jointCount++;
        _joints[idx] = new StructuralJoint
        {
            BodyA = bodyA,
            BodyB = bodyB,
            AnchorWorldPos = anchorWorldPos,
            Type = type,
            MaxTensileForceN = MathF.Max(1.0f, maxTensileForceN),
            MaxShearForceN = MathF.Max(1.0f, maxShearForceN),
            MaxBendingTorqueNm = MathF.Max(1.0f, maxBendingTorqueNm),
            LastStressRatio = 0.0f,
            IsBroken = false
        };
        return idx;
    }

    /// <summary>
    /// Detonate-style Explosive Blast Wave:
    /// 1. Integrates directional shockwave overpressure over each body's exposed surface area.
    /// 2. Transfers force & lever-arm torque into connected joints (ripping hinged barn doors cleanly off!).
    /// 3. Carves Teardown-style 12.5cm micro-voxels on bodies inside the high-energy fireball core.
    /// </summary>
    public int ApplyBlastShockwave(Vector3 blastOrigin, float peakOverpressurePa, float fireballRadiusMeters, IVoxelVolume? world = null)
    {
        int newlyBrokenJoints = 0;

        EmitBlastImpulseToFieldAndBus(blastOrigin, peakOverpressurePa, fireballRadiusMeters);

        for (int i = 0; i < _bodyCount; i++)
        {
            ref var body = ref _bodies[i];
            if (!body.IsActive) continue;

            Vector3 toBody = body.Position - blastOrigin;
            float dist = toBody.Length();
            Vector3 dir = dist > 1e-4f ? toBody / dist : Vector3.UnitY;

            // Inverse-square shockwave pressure attenuation (Detonate blast physics)
            float pressurePa = peakOverpressurePa / (1.0f + dist * dist * 0.45f);
            float exposedArea = body.ComputeExposedAreaM2(dir);
            float blastForceN = pressurePa * exposedArea;

            // Check & stress all unbroken joints attached to this body
            for (int j = 0; j < _jointCount; j++)
            {
                ref var joint = ref _joints[j];
                if (joint.IsBroken) continue;
                if (joint.BodyA != i && joint.BodyB != i) continue;

                Vector3 leverArm = body.Position - joint.AnchorWorldPos;
                float torqueNm = Vector3.Cross(leverArm, dir * blastForceN).Length();

                float shearRatio = blastForceN / joint.MaxShearForceN;
                float tensileRatio = (blastForceN * 0.85f) / joint.MaxTensileForceN;
                float torqueRatio = torqueNm / joint.MaxBendingTorqueNm;
                float peakRatio = MathF.Max(shearRatio, MathF.Max(tensileRatio, torqueRatio));
                joint.LastStressRatio = MathF.Max(joint.LastStressRatio, peakRatio);

                if (peakRatio >= 1.0f)
                {
                    joint.IsBroken = true;
                    BrokenJointCount++;
                    newlyBrokenJoints++;
                    EmitJointDetachmentImpulse(in joint, blastForceN * 0.14f);
                }
            }

            // Inside fireball core: carve true isotropic 12.5cm micro-voxels & spawn debris
            if (dist <= fireballRadiusMeters + body.HalfExtents.Length())
            {
                Quaternion invRot = Quaternion.Inverse(body.Orientation);
                Vector3 localHitMeters = Vector3.Transform(blastOrigin - body.Position, invRot);
                float carveRadiusM = Math.Clamp(fireballRadiusMeters - dist * 0.45f, 0.25f, 0.95f);
                int carved = body.MicroGrid.CarveSphereMeters(localHitMeters, carveRadiusM);
                if (carved > 0)
                {
                    if (!body.HasCustomMicroDamage)
                    {
                        body.HasCustomMicroDamage = true;
                        CustomMicroDamageBodyCount++;
                    }
                    body.MicroVoxelCount = body.MicroGrid.PopCount();
                    TotalMicroVoxelsCarved += carved;
                    MicroMeshRevision++;
                    EmitDebrisBurst(body.Position, dir * (blastForceN / (body.EffectiveMassKg * 45.0f)), body.Material, Math.Min(carved, 18));
                }
            }

            // Apply kinetic impulse to non-static bodies (or newly detached doors/beams!)
            if (!body.IsStaticAnchor)
            {
                body.IsSleeping = false;
                body.SleepTicks = 0;
                // Friedlander positive-phase shock duration ~0.14s for high-explosive blast front
                float impulseNs = blastForceN * 0.14f;
                Vector3 deltaV = dir * (impulseNs / body.EffectiveMassKg);
                // Add slight upward lift from ground-reflected Mach stem
                deltaV.Y += MathF.Min(6.5f, deltaV.Length() * 0.22f);
                body.Velocity += deltaV;

                // Asymmetric spin torque from offset center-of-mass & hinge tear-off
                Vector3 comOffset = body.MicroGrid.ComputeLocalCenterOfMass() + new Vector3(0.08f, -0.05f, 0.04f);
                Vector3 angularKick = Vector3.Cross(comOffset, deltaV) * 4.5f;
                body.AngularVelocity += angularKick;
            }
        }

        // Immediately propagate structural support & break overloaded cantilevers
        newlyBrokenJoints += EvaluateStructuralIntegrityGraph();

        // Universally apply blast overpressure & fireball carving to VoxelWorld wood (trees, timber shelters, player builds)
        if (world != null)
        {
            newlyBrokenJoints += ApplyBlastToVoxelWorldWood(world, blastOrigin, peakOverpressurePa, fireballRadiusMeters);
        }

        WakeDebrisNear(blastOrigin, MathF.Max(fireballRadiusMeters * 2.5f, 4.0f));

        return newlyBrokenJoints;
    }

    /// <summary>
    /// Detonate Structural Support Solver:
    /// Propagates real gravity weight & cantilever bending torque across unbroken joints.
    /// Eliminates vanilla Teardown's "1-voxel floating skyscraper" flaw!
    /// </summary>
    public int EvaluateStructuralIntegrityGraph()
    {
        int brokenThisPass = 0;

        for (int pass = 0; pass < 3; pass++)
        {
            Array.Clear(_visited, 0, _bodyCount);
            Array.Clear(_accumulatedLoadN, 0, _bodyCount);

            int head = 0, tail = 0;
            for (int i = 0; i < _bodyCount; i++)
            {
                _bodies[i].IsSupportedByGraph = _bodies[i].IsStaticAnchor;
                if (_bodies[i].IsStaticAnchor && _bodies[i].IsActive)
                {
                    _visited[i] = true;
                    _bfsQueue[tail++] = i;
                }
            }

            // BFS reachability from grounded static anchors
            while (head < tail)
            {
                int u = _bfsQueue[head++];
                for (int j = 0; j < _jointCount; j++)
                {
                    ref readonly var joint = ref _joints[j];
                    if (joint.IsBroken) continue;

                    int v = joint.BodyA == u ? joint.BodyB : (joint.BodyB == u ? joint.BodyA : -1);
                    if (v >= 0 && !_visited[v] && _bodies[v].IsActive)
                    {
                        _visited[v] = true;
                        _bodies[v].IsSupportedByGraph = true;
                        _bfsQueue[tail++] = v;
                    }
                }
            }

            // Evaluate cantilevered weight & torque on every surviving joint
            bool snappedAny = false;
            for (int j = 0; j < _jointCount; j++)
            {
                ref var joint = ref _joints[j];
                if (joint.IsBroken) continue;

                ref readonly var a = ref _bodies[joint.BodyA];
                ref readonly var b = ref _bodies[joint.BodyB];

                // Compute gravitational load carried by the non-anchor side
                float supportedWeightN = 0f;
                float leverLengthM = 0f;
                if (a.IsStaticAnchor && !b.IsStaticAnchor)
                {
                    supportedWeightN = b.EffectiveMassKg * GravityMs2;
                    leverLengthM = Vector3.Distance(b.Position, joint.AnchorWorldPos);
                }
                else if (b.IsStaticAnchor && !a.IsStaticAnchor)
                {
                    supportedWeightN = a.EffectiveMassKg * GravityMs2;
                    leverLengthM = Vector3.Distance(a.Position, joint.AnchorWorldPos);
                }
                else if (!a.IsStaticAnchor && !b.IsStaticAnchor)
                {
                    supportedWeightN = (a.EffectiveMassKg + b.EffectiveMassKg) * 0.5f * GravityMs2;
                    leverLengthM = Vector3.Distance(a.Position, b.Position) * 0.5f;
                }

                // Count remaining intact joints supporting the dynamic body to distribute load realistically
                int dynId = !b.IsStaticAnchor ? joint.BodyB : joint.BodyA;
                int supportCount = CountIntactJointsForBody(dynId);
                float loadShareN = supportedWeightN / MathF.Max(1.0f, supportCount);
                float cantileverTorqueNm = loadShareN * leverLengthM;

                float ratio = MathF.Max(loadShareN / joint.MaxShearForceN, cantileverTorqueNm / joint.MaxBendingTorqueNm);
                joint.LastStressRatio = MathF.Max(joint.LastStressRatio, ratio);

                if (ratio >= 1.0f)
                {
                    joint.IsBroken = true;
                    BrokenJointCount++;
                    brokenThisPass++;
                    snappedAny = true;
                    EmitJointDetachmentImpulse(in joint, loadShareN * FixedDeltaSeconds);
                }
            }

            if (!snappedAny) break;
        }

        return brokenThisPass;
    }

    /// <summary>
    /// Spawns a classic Detonate Showcase Barn (anchored masonry foundation + timber frame +
    /// roof truss + hinged double barn doors) directly inside the simulation for instant testing!
    /// </summary>
    public (int LeftDoorId, int RightDoorId, int RoofTrussId) SpawnShowcaseBarn(Vector3 baseOrigin, IVoxelVolume? world = null, float ambientWeatherMoisture01 = 0f)
    {
        // All masses & fastener limits derived strictly from MaterialRegistry (zero hardcoded magic numbers)
        int leftPillar = AddBody(baseOrigin + new Vector3(-2.0f, 1.5f, 0f), new Vector3(0.375f, 1.5f, 0.375f), Vector3.UnitZ, massKg: 0f, MaterialId.RockGranite, isStaticAnchor: true);
        int rightPillar = AddBody(baseOrigin + new Vector3(2.0f, 1.5f, 0f), new Vector3(0.375f, 1.5f, 0.375f), Vector3.UnitZ, massKg: 0f, MaterialId.RockGranite, isStaticAnchor: true);

        // Redwood timber lintel beam spanning both pillars
        var lintelJoint = ComputeAuthoritativeJointStrength(MaterialId.WoodRedwood, StructuralJointType.MortiseTenonTimber);
        int lintel = AddBody(baseOrigin + new Vector3(0f, 3.25f, 0f), new Vector3(2.375f, 0.25f, 0.375f), Vector3.UnitZ, massKg: 0f, MaterialId.WoodRedwood, isStaticAnchor: false);
        _bodies[lintel].Moisture01 = SampleWorldMoisture01(world, _bodies[lintel].Position, ambientWeatherMoisture01);
        AddJoint(leftPillar, lintel, baseOrigin + new Vector3(-2.0f, 3.0f, 0f), StructuralJointType.MortiseTenonTimber, lintelJoint.MaxTensileN, lintelJoint.MaxShearN, lintelJoint.MaxTorqueNm);
        AddJoint(rightPillar, lintel, baseOrigin + new Vector3(2.0f, 3.0f, 0f), StructuralJointType.MortiseTenonTimber, lintelJoint.MaxTensileN, lintelJoint.MaxShearN, lintelJoint.MaxTorqueNm);

        // Pine roof truss sized cleanly for exact 12.5cm isotropic micro-voxels (40 x 6 x 16 = 3,840 <= 4,096)
        var trussJoint = ComputeAuthoritativeJointStrength(MaterialId.WoodPine, StructuralJointType.MortiseTenonTimber);
        int roofTruss = AddBody(baseOrigin + new Vector3(0f, 3.875f, 0f), new Vector3(2.5f, 0.375f, 1.0f), Vector3.UnitY, massKg: 0f, MaterialId.WoodPine, isStaticAnchor: false);
        _bodies[roofTruss].Moisture01 = SampleWorldMoisture01(world, _bodies[roofTruss].Position, ambientWeatherMoisture01);
        AddJoint(lintel, roofTruss, baseOrigin + new Vector3(-1.2f, 3.5f, 0f), StructuralJointType.MortiseTenonTimber, trussJoint.MaxTensileN, trussJoint.MaxShearN, trussJoint.MaxTorqueNm);
        AddJoint(lintel, roofTruss, baseOrigin + new Vector3(1.2f, 3.5f, 0f), StructuralJointType.MortiseTenonTimber, trussJoint.MaxTensileN, trussJoint.MaxShearN, trussJoint.MaxTorqueNm);

        // Left & Right Hinged Oak Barn Doors (14 x 22 x 1 = 308 exact isotropic 12.5cm micro-voxels each)
        var hingeLimits = ComputeAuthoritativeJointStrength(MaterialId.WoodOak, StructuralJointType.Hinge);
        int leftDoor = AddBody(baseOrigin + new Vector3(-0.95f, 1.45f, 0.1f), new Vector3(0.875f, 1.375f, 0.0625f), Vector3.UnitZ, massKg: 0f, MaterialId.WoodOak, isStaticAnchor: false);
        _bodies[leftDoor].Moisture01 = SampleWorldMoisture01(world, _bodies[leftDoor].Position, ambientWeatherMoisture01);
        AddJoint(leftPillar, leftDoor, baseOrigin + new Vector3(-1.6f, 2.2f, 0.1f), StructuralJointType.Hinge, hingeLimits.MaxTensileN, hingeLimits.MaxShearN, hingeLimits.MaxTorqueNm);
        AddJoint(leftPillar, leftDoor, baseOrigin + new Vector3(-1.6f, 0.7f, 0.1f), StructuralJointType.Hinge, hingeLimits.MaxTensileN, hingeLimits.MaxShearN, hingeLimits.MaxTorqueNm);

        int rightDoor = AddBody(baseOrigin + new Vector3(0.95f, 1.45f, 0.1f), new Vector3(0.875f, 1.375f, 0.0625f), Vector3.UnitZ, massKg: 0f, MaterialId.WoodOak, isStaticAnchor: false);
        _bodies[rightDoor].Moisture01 = SampleWorldMoisture01(world, _bodies[rightDoor].Position, ambientWeatherMoisture01);
        AddJoint(rightPillar, rightDoor, baseOrigin + new Vector3(1.6f, 2.2f, 0.1f), StructuralJointType.Hinge, hingeLimits.MaxTensileN, hingeLimits.MaxShearN, hingeLimits.MaxTorqueNm);
        AddJoint(rightPillar, rightDoor, baseOrigin + new Vector3(1.6f, 0.7f, 0.1f), StructuralJointType.Hinge, hingeLimits.MaxTensileN, hingeLimits.MaxShearN, hingeLimits.MaxTorqueNm);

        EvaluateStructuralIntegrityGraph();
        return (leftDoor, rightDoor, roofTruss);
    }

    /// <summary>
    /// Spawns a Commander Top-Down Build Mode Timber Floor Deck consisting of 2 anchored joists
    /// and 10 individual exact 1x4x40 (0.125m x 0.5m x 5.0m = 160 isotropic 12.5cm micro-voxels) planks
    /// spanning ALL 4 authoritative registered game woods (WoodOak, WoodPine, WoodRedwood, WoodTowerCap).
    /// All masses, bending yields, and fastener limits derive directly from MaterialRegistry, and
    /// moisture is sampled strictly from real VoxelWorld sliders / fluid adjacency / ambient weather.
    /// </summary>
    public (int FirstPlankId, int PlankCount) SpawnCommanderPlankDeck(
        Vector3 baseOrigin,
        IVoxelVolume? world = null,
        float ambientWeatherMoisture01 = 0.0f)
    {
        // Anchored north & south floor joists supporting the 5.0m plank span (exact 12.5cm multiples)
        int southJoist = AddBody(
            baseOrigin + new Vector3(0f, 0.375f, -2.375f),
            new Vector3(3.0f, 0.375f, 0.25f),
            Vector3.UnitY, massKg: 0f, MaterialId.WoodOak, isStaticAnchor: true);

        int northJoist = AddBody(
            baseOrigin + new Vector3(0f, 0.375f, 2.375f),
            new Vector3(3.0f, 0.375f, 0.25f),
            Vector3.UnitY, massKg: 0f, MaterialId.WoodOak, isStaticAnchor: true);

        int firstPlankId = -1;
        const int plankCount = 10;
        const float plankSpacingX = 0.54f; // 0.50m plank width + 4cm visible board seam
        uint deckSeed = ++_deckSpawnCounter;

        // Cycle across ALL 4 authoritative registered game woods
        ReadOnlySpan<MaterialId> allGameWoods = stackalloc MaterialId[]
        {
            MaterialId.WoodOak,
            MaterialId.WoodRedwood,
            MaterialId.WoodPine,
            MaterialId.WoodTowerCap
        };

        for (int p = 0; p < plankCount; p++)
        {
            float px = (p - (plankCount - 1) * 0.5f) * plankSpacingX;
            Vector3 plankPos = baseOrigin + new Vector3(px, 0.8125f, 0f);
            // Exact 4 x 1 x 40 = 160 isotropic 12.5cm micro-voxels: 0.5m wide (X), 0.125m thick (Y), 5.0m long (Z)
            var halfExtents = new Vector3(0.25f, 0.0625f, 2.50f);

            MaterialId mat = allGameWoods[p % allGameWoods.Length];

            // Deterministic natural timber knot & nail-bite variation (zero canned runs)
            uint h = (deckSeed * 2654435761u) ^ ((uint)(p + 1) * 2246822519u);
            h ^= h >> 13;
            h *= 3266489917u;
            float knotFactor = 0.86f + ((h & 0xFF) / 255.0f) * 0.28f;
            float nailGrip = 0.88f + (((h >> 8) & 0xFF) / 255.0f) * 0.24f;

            // Real world moisture sampled strictly from VoxelWorld sliders, fluid neighbors, and ambient weather!
            float realMoisture = SampleWorldMoisture01(world, plankPos, ambientWeatherMoisture01);
            float authFlexNm = ComputeAuthoritativeFlexMomentNm(halfExtents, mat) * knotFactor;

            int plankId = AddPlankBody(
                plankPos,
                halfExtents,
                primaryNormal: Vector3.UnitY,
                grainAxis: Vector3.UnitZ,
                massKg: 0f, // Computed strictly from MaterialRegistry.SolidDensity * Volume + absorbed water!
                material: mat,
                moisture01: realMoisture,
                maxFlexMomentNm: authFlexNm);

            if (firstPlankId < 0) firstPlankId = plankId;

            bool isBolted = p is >= 4 and <= 6;
            StructuralJointType jType = isBolted ? StructuralJointType.SteelBolt : StructuralJointType.Nail;
            var jLimits = ComputeAuthoritativeJointStrength(mat, jType);

            AddJoint(southJoist, plankId, plankPos + new Vector3(0f, -0.0625f, -2.375f), jType, jLimits.MaxTensileN * nailGrip, jLimits.MaxShearN * nailGrip, jLimits.MaxTorqueNm * nailGrip);
            AddJoint(northJoist, plankId, plankPos + new Vector3(0f, -0.0625f, 2.375f), jType, jLimits.MaxTensileN * nailGrip, jLimits.MaxShearN * nailGrip, jLimits.MaxTorqueNm * nailGrip);
        }

        EvaluateStructuralIntegrityGraph();
        return (firstPlankId, plankCount);
    }

    /// <summary>
    /// Starts a live sweeping Rankine Vortex Tornado across the simulation.
    /// </summary>
    public void StartTornado(
        Vector3 startPosition,
        Vector3 sweepVelocityMs,
        float coreRadiusM = 3.8f,
        float peakWindSpeedMs = 74.0f,
        float updraftSpeedMs = 36.0f,
        float durationSeconds = 18.0f)
    {
        TornadoPosition = startPosition;
        TornadoSweepVelocity = sweepVelocityMs;
        TornadoCoreRadiusM = MathF.Max(1.0f, coreRadiusM);
        TornadoPeakWindMs = MathF.Max(10.0f, peakWindSpeedMs);
        TornadoUpdraftMs = MathF.Max(5.0f, updraftSpeedMs);
        _tornadoElapsedSeconds = 0.0f;
        _tornadoMaxDurationSeconds = MathF.Max(1.0f, durationSeconds);
        _tornadoRunCounter++;
        IsTornadoActive = true;
    }

    public void StopTornado() => IsTornadoActive = false;

    /// <summary>
    /// Exact Oriented Bounding Box (OBB) raycast against all active structural bodies (decks, planks,
    /// joists, barn doors, and fallen debris on the ground). Zero heap allocation.
    /// </summary>
    public bool RaycastStructuralBody(
        Vector3 rayOrigin,
        Vector3 rayDirNormalized,
        float maxDistance,
        out int hitBodyId,
        out Vector3 hitWorldPos,
        out Vector3 hitWorldNormal,
        out float hitDistance)
    {
        hitBodyId = -1;
        hitWorldPos = Vector3.Zero;
        hitWorldNormal = Vector3.UnitY;
        hitDistance = maxDistance;

        for (int i = 0; i < _bodyCount; i++)
        {
            ref readonly var b = ref _bodies[i];
            if (!b.IsActive || b.MicroVoxelCount <= 0) continue;

            // Transform ray into body's local OBB space
            Quaternion invRot = Quaternion.Inverse(b.Orientation);
            Vector3 localOrigin = Vector3.Transform(rayOrigin - b.Position, invRot);
            Vector3 localDir = Vector3.Transform(rayDirNormalized, invRot);

            float tMin = 0.0f;
            float tMax = hitDistance;
            Vector3 localNormal = Vector3.UnitY;
            bool missed = false;

            for (int axis = 0; axis < 3; axis++)
            {
                float o = axis == 0 ? localOrigin.X : (axis == 1 ? localOrigin.Y : localOrigin.Z);
                float d = axis == 0 ? localDir.X : (axis == 1 ? localDir.Y : localDir.Z);
                float h = axis == 0 ? b.HalfExtents.X : (axis == 1 ? b.HalfExtents.Y : b.HalfExtents.Z);
                // Add tiny 3cm tactile pick margin for thin 12.5cm planks lying on slopes
                h += 0.03f;

                if (MathF.Abs(d) < 1e-6f)
                {
                    if (o < -h || o > h) { missed = true; break; }
                }
                else
                {
                    float invD = 1.0f / d;
                    float t1 = (-h - o) * invD;
                    float t2 = (h - o) * invD;
                    float sign = -1.0f;
                    if (t1 > t2)
                    {
                        (t1, t2) = (t2, t1);
                        sign = 1.0f;
                    }
                    if (t1 > tMin)
                    {
                        tMin = t1;
                        localNormal = axis == 0 ? new Vector3(sign, 0, 0)
                                    : (axis == 1 ? new Vector3(0, sign, 0) : new Vector3(0, 0, sign));
                    }
                    if (t2 < tMax) tMax = t2;
                    if (tMin > tMax) { missed = true; break; }
                }
            }

            if (!missed && tMin >= 0.0f && tMin < hitDistance)
            {
                hitDistance = tMin;
                hitBodyId = i;
                hitWorldPos = rayOrigin + rayDirNormalized * tMin;
                hitWorldNormal = Vector3.Normalize(Vector3.Transform(localNormal, b.Orientation));
            }
        }

        return hitBodyId >= 0;
    }

    /// <summary>
    /// Applies a direct player Pickaxe / Axe / Dagger strike to ANY structural body (intact nailed/bolted plank,
    /// barn door, joist, OR fallen plank on the ground!).
    /// - Transfers strike force & torque to fasteners (snapping bolts/nails/hinges).
    /// - Carves 12.5cm MicroVoxelBrick8x8x8 voxels along the plank's grain axis right at the hit point.
    /// - Splits long planks into 2 cohesive halves, or completely shatters smaller fallen boards into splinters!
    /// - Applies physical knockback impulse so hitting loose fallen planks sends them skittering!
    /// </summary>
    public bool ApplyPlayerToolStrike(
        int bodyId,
        Vector3 hitWorldPos,
        Vector3 strikeDirNormalized,
        float impactForceN,
        out int carvedVoxels,
        out bool bodySplit,
        out bool bodyShattered)
    {
        carvedVoxels = 0;
        bodySplit = false;
        bodyShattered = false;

        if ((uint)bodyId >= (uint)_bodyCount) return false;
        ref var body = ref _bodies[bodyId];
        if (!body.IsActive || body.MicroVoxelCount <= 0) return false;

        // 1. Transform world hit position into exact local metric coordinates of IsotropicMicroVoxelGrid
        Quaternion invRot = Quaternion.Inverse(body.Orientation);
        Vector3 localHitMeters = Vector3.Transform(hitWorldPos - body.Position, invRot);

        // 2. Carve authentic isotropic 12.5cm micro-voxels along the material's grain/cleavage axis
        var matProps = MaterialRegistry.GetProperties(body.Material);
        float shearResistanceFactor = Math.Clamp(matProps.ShearYield / 10000.0f, 0.55f, 2.2f);
        float moistureSoften = MaterialRegistry.IsWood(body.Material) ? (1.0f + 0.35f * body.Moisture01) : 1.0f;
        float carveRadiusMeters = Math.Clamp((0.30f / MathF.Sqrt(shearResistanceFactor)) * moistureSoften, 0.18f, 0.45f);

        carvedVoxels = body.MicroGrid.CarveAnisotropicMeters(localHitMeters, body.GrainAxis, carveRadiusMeters, anisotropyRatio: 1.85f);
        if (carvedVoxels <= 0)
        {
            carvedVoxels = body.MicroGrid.CarveSphereMeters(Vector3.Zero, MathF.Max(carveRadiusMeters, body.MicroGrid.VoxelSizeMeters * 1.6f));
        }

        if (carvedVoxels > 0)
        {
            if (!body.HasCustomMicroDamage)
            {
                body.HasCustomMicroDamage = true;
                CustomMicroDamageBodyCount++;
            }
            body.MicroVoxelCount = body.MicroGrid.PopCount();
            TotalMicroVoxelsCarved += carvedVoxels;
            EmitDebrisBurst(hitWorldPos, -strikeDirNormalized * 2.2f + Vector3.UnitY * 1.8f, body.Material, Math.Min(carvedVoxels, 14));
        }

        // 3. Stress & snap attached fasteners (so players can ALWAYS break bolted/nailed planks or hinges!)
        int jointsBroken = 0;
        float fillFrac = body.InitialMicroVoxelCount > 0 ? body.MicroVoxelCount / (float)body.InitialMicroVoxelCount : 0f;
        for (int j = 0; j < _jointCount; j++)
        {
            ref var joint = ref _joints[j];
            if (joint.IsBroken) continue;
            if (joint.BodyA != bodyId && joint.BodyB != bodyId) continue;

            float distToJoint = Vector3.Distance(hitWorldPos, joint.AnchorWorldPos);
            float leverageBoost = 1.0f + MathF.Min(2.5f, distToJoint * 0.5f);
            float effectiveStrikeN = impactForceN * leverageBoost;
            joint.LastStressRatio += effectiveStrikeN / MathF.Max(500.0f, joint.MaxShearForceN);

            if (joint.LastStressRatio >= 1.0f || fillFrac < 0.65f)
            {
                joint.IsBroken = true;
                BrokenJointCount++;
                jointsBroken++;
                EmitJointDetachmentImpulse(in joint, effectiveStrikeN * FixedDeltaSeconds);
            }
        }

        // Even anchored joists/pillars yield when chopped below 45% isotropic voxel integrity!
        if (body.IsStaticAnchor && fillFrac < 0.45f)
        {
            body.IsStaticAnchor = false;
            body.IsSupportedByGraph = false;
            for (int j = 0; j < _jointCount; j++)
            {
                if (!_joints[j].IsBroken && (_joints[j].BodyA == bodyId || _joints[j].BodyB == bodyId))
                {
                    _joints[j].IsBroken = true;
                    BrokenJointCount++;
                    jointsBroken++;
                    EmitJointDetachmentImpulse(in _joints[j], impactForceN * FixedDeltaSeconds);
                }
            }
        }

        // 4. Split long plank OR Phase 5 sheath prop cleanly into 2 exact isotropic halves when chopped, OR shatter small/brittle piece!
        float spanLengthM = MathF.Max(body.HalfExtents.X, MathF.Max(body.HalfExtents.Y, body.HalfExtents.Z)) * 2.0f;
        bool isSheathProp = body.SheathArchetype != SheathPropArchetype.None;
        if (isSheathProp && impactForceN >= 250f)
        {
            var sheathProf = HybridSheathVoxelRegistry.GetProfile(body.SheathArchetype);
            var fracProf = MaterialFractureProfile.FromMaterial(body.Material);
            if (sheathProf.IsBrittleShatter || fracProf.ShapeKind == DebrisFractureShape.BrittleShatter)
            {
                int shards = Math.Clamp(body.MicroVoxelCount / 2, 12, 32);
                EmitDebrisBurst(body.Position, strikeDirNormalized * 2.4f + Vector3.UnitY * 2.6f, body.Material, shards);
                TotalMicroVoxelsCarved += body.MicroVoxelCount;
                body.MicroVoxelCount = 0;
                body.IsActive = false;
                bodyShattered = true;
                ShatteredSheathPropCount++;
                MicroMeshRevision++;
                return true;
            }
        }

        if (!body.IsStaticAnchor && !body.HasSplitFromFlex &&
            ((spanLengthM >= 1.8f && fillFrac <= 0.90f) || (isSheathProp && fillFrac <= 0.85f && body.MicroVoxelCount >= 16)))
        {
            bodySplit = SplitPlankAtCenterFlex(bodyId, strikeDirNormalized + Vector3.UnitY * 0.6f, MathF.Max(impactForceN, 3200f));
            if (bodySplit) CenterFlexSplitCount++;
        }
        else if (fillFrac <= 0.55f || body.MicroVoxelCount <= 12)
        {
            int finalChips = Math.Clamp(body.MicroVoxelCount / 3, 10, 28);
            EmitDebrisBurst(body.Position, strikeDirNormalized * 2.5f + Vector3.UnitY * 2.8f, body.Material, finalChips);
            TotalMicroVoxelsCarved += body.MicroVoxelCount;
            body.MicroVoxelCount = 0;
            body.IsActive = false;
            bodyShattered = true;
        }
        else if (!body.IsStaticAnchor)
        {
            // Detached / loosened body gets real physical knockback & tumbling spin when struck!
            if (jointsBroken > 0 || !body.IsSupportedByGraph)
            {
                body.IsSupportedByGraph = false;
                Vector3 kick = strikeDirNormalized * (impactForceN * 0.04f / body.EffectiveMassKg);
                kick.Y += 1.6f;
                body.Velocity += kick;
                body.AngularVelocity += Vector3.Cross(hitWorldPos - body.Position, kick) * 2.5f;
            }
        }

        EvaluateStructuralIntegrityGraph();
        body.IsSleeping = false;
        body.SleepTicks = 0;
        WakeDebrisNear(hitWorldPos, 2.0f);
        MicroMeshRevision++;
        return true;
    }

    /// <summary>
    /// Solid OBB-vs-Hero capsule/AABB collision resolver (zero heap allocations).
    /// Prevents the player from walking through decks, planks, joists, barn doors, or fallen debris:
    /// - Lets the player step onto and stand solidly ON TOP of the plank deck and joists (sets IsGrounded = true).
    /// - Blocks walking horizontally through walls, doors, and thick beams.
    /// - Nudges loose fallen planks gently when the player's boots bump against them!
    /// </summary>
    public bool ResolveHeroCollision(
        ref Vector3 heroFeetPos,
        ref Vector3 heroVelocity,
        ref bool isGrounded,
        float heroRadius = 0.30f,
        float heroHeight = 1.75f)
    {
        bool collidedAny = false;
        Vector3 heroCenter = heroFeetPos + new Vector3(0f, heroHeight * 0.5f, 0f);
        float heroHalfH = heroHeight * 0.5f;

        for (int i = 0; i < _bodyCount; i++)
        {
            ref var b = ref _bodies[i];
            if (!b.IsActive || b.MicroVoxelCount <= 0) continue;

            // Fast broad-phase sphere reject
            float maxExtent = b.HalfExtents.Length() + heroHeight;
            if (Vector3.DistanceSquared(heroCenter, b.Position) > maxExtent * maxExtent) continue;

            // Transform hero center into body local OBB space
            Quaternion invRot = Quaternion.Inverse(b.Orientation);
            Vector3 localCenter = Vector3.Transform(heroCenter - b.Position, invRot);

            // Compute hero's effective half-extents projected into the body's local frame
            Vector3 localUp = Vector3.Transform(Vector3.UnitY, invRot);
            float heroProjX = heroRadius + MathF.Abs(localUp.X) * (heroHalfH - heroRadius);
            float heroProjY = heroRadius + MathF.Abs(localUp.Y) * (heroHalfH - heroRadius);
            float heroProjZ = heroRadius + MathF.Abs(localUp.Z) * (heroHalfH - heroRadius);

            float overlapX = (b.HalfExtents.X + heroProjX) - MathF.Abs(localCenter.X);
            if (overlapX <= 0f) continue;
            float overlapY = (b.HalfExtents.Y + heroProjY) - MathF.Abs(localCenter.Y);
            if (overlapY <= 0f) continue;
            float overlapZ = (b.HalfExtents.Z + heroProjZ) - MathF.Abs(localCenter.Z);
            if (overlapZ <= 0f) continue;

            // Find minimum penetration axis in body local space
            Vector3 localPush;
            if (overlapY <= overlapX && overlapY <= overlapZ)
            {
                localPush = new Vector3(0f, localCenter.Y >= 0f ? overlapY : -overlapY, 0f);
            }
            else if (overlapX <= overlapZ)
            {
                localPush = new Vector3(localCenter.X >= 0f ? overlapX : -overlapX, 0f, 0f);
            }
            else
            {
                localPush = new Vector3(0f, 0f, localCenter.Z >= 0f ? overlapZ : -overlapZ);
            }

            Vector3 worldPush = Vector3.Transform(localPush, b.Orientation);
            float pushLen = worldPush.Length();
            if (pushLen < 1e-5f) continue;
            Vector3 pushNormal = worldPush / pushLen;

            // Automatic smooth step-up onto decks & fallen planks (<= 0.52m high relative to feet!)
            float obbTopY = b.Position.Y
                + MathF.Abs(Vector3.Transform(new Vector3(b.HalfExtents.X, 0, 0), b.Orientation).Y)
                + MathF.Abs(Vector3.Transform(new Vector3(0, b.HalfExtents.Y, 0), b.Orientation).Y)
                + MathF.Abs(Vector3.Transform(new Vector3(0, 0, b.HalfExtents.Z), b.Orientation).Y);

            float stepHeightNeeded = obbTopY - heroFeetPos.Y;
            if (pushNormal.Y > 0.55f || (stepHeightNeeded > 0.0f && stepHeightNeeded <= 0.52f && heroVelocity.Y <= 0.5f))
            {
                // Stand solidly ON TOP of the plank deck, joist, or fallen board!
                heroFeetPos.Y = MathF.Max(heroFeetPos.Y, obbTopY);
                if (heroVelocity.Y < 0f) heroVelocity.Y = 0f;
                isGrounded = true;
            }
            else
            {
                // Solid horizontal pushout so player NEVER ghosts through doors, walls, or tilted planks
                heroFeetPos += worldPush;
                float vn = Vector3.Dot(heroVelocity, pushNormal);
                if (vn < 0f) heroVelocity -= pushNormal * vn;

                // If bumping a loose lightweight fallen plank on the ground, kick it gently forward!
                if (!b.IsStaticAnchor && !b.IsSupportedByGraph && b.EffectiveMassKg < 90.0f)
                {
                    Vector3 nudge = new Vector3(-pushNormal.X, 0.15f, -pushNormal.Z) * 1.4f;
                    b.Velocity += nudge * FixedDeltaSeconds * 12.0f;
                }
            }

            heroCenter = heroFeetPos + new Vector3(0f, heroHeight * 0.5f, 0f);
            collidedAny = true;
        }

        return collidedAny;
    }

    /// <summary>
    /// Executes one 60Hz Rankine Vortex aerodynamic & structural stress step (0-byte GC).
    /// - Evaluates real aerodynamic wind pressure q = 0.5 * rho_air * v^2 over exposed plank area.
    /// - Tests end-nail pullout shear vs. Euler-Bernoulli mid-span bending moment (M = F*L/8 or F*L/2 cantilever).
    /// - Weakly nailed dry planks rip free intact (1x4x40) and swirl upward; damp or bolted planks
    ///   exceed EffectiveFlexMomentNm and snap cleanly at mid-span into two cohesive half-planks!
    /// </summary>
    public int ApplyTornadoVortexStep(
        Vector3 vortexCenter,
        float coreRadiusM,
        float peakWindSpeedMs,
        float updraftSpeedMs)
    {
        const float airDensityKgM3 = 1.225f;
        int structuralEvents = 0;
        int initialBodyCount = _bodyCount; // Snapshot count so newly split halves integrate on next tick

        for (int i = 0; i < initialBodyCount; i++)
        {
            ref var body = ref _bodies[i];
            if (!body.IsActive || body.IsStaticAnchor) continue;

            // Horizontal distance from tornado funnel centerline
            float dx = body.Position.X - vortexCenter.X;
            float dz = body.Position.Z - vortexCenter.Z;
            float r = MathF.Sqrt(dx * dx + dz * dz);
            if (r > coreRadiusM * 4.5f) continue;

            // Rankine Vortex velocity profile with multi-harmonic turbulent eddies (zero canned identical runs!)
            float rNorm = r / MathF.Max(0.5f, coreRadiusM);
            float gustWave = 1.0f + 0.24f * MathF.Sin(_tornadoElapsedSeconds * 5.7f + i * 1.618f + _tornadoRunCounter * 2.3f)
                                  + 0.14f * MathF.Cos(_tornadoElapsedSeconds * 9.3f - r * 0.8f);
            float swirlSpeed = (r <= coreRadiusM
                ? peakWindSpeedMs * (0.35f + 0.65f * rNorm)
                : peakWindSpeedMs / MathF.Max(1.0f, rNorm)) * gustWave;

            // Updraft peaks near the eyewall (r ≈ coreRadiusM)
            float eyewallFactor = MathF.Exp(-0.45f * (rNorm - 0.85f) * (rNorm - 0.85f));
            float localUpdraft = updraftSpeedMs * (0.4f + 0.6f * eyewallFactor);

            Vector3 radialOut = r > 1e-3f ? new Vector3(dx / r, 0f, dz / r) : Vector3.UnitX;
            Vector3 tangent = new Vector3(-radialOut.Z, 0f, radialOut.X); // Counter-clockwise swirl
            // Inward suction pressure pulling debris into the funnel
            Vector3 windVel = tangent * swirlSpeed - radialOut * (swirlSpeed * 0.28f) + Vector3.UnitY * localUpdraft;

            Vector3 relWind = windVel - body.Velocity;
            float relSpeed = relWind.Length();
            if (relSpeed < 1.0f) continue;

            Vector3 windDir = relWind / relSpeed;
            float dynamicPressurePa = 0.5f * airDensityKgM3 * relSpeed * relSpeed;
            float exposedArea = body.ComputeExposedAreaM2(windDir);
            float aerodynamicForceN = dynamicPressurePa * exposedArea * 1.35f; // Flat-board drag/lift Cd ≈ 1.35

            if (body.IsSupportedByGraph)
            {
                int intactJoints = CountIntactJointsForBody(i);
                float spanLengthM = MathF.Max(body.HalfExtents.X, MathF.Max(body.HalfExtents.Y, body.HalfExtents.Z)) * 2.0f;

                // 1. Evaluate Euler-Bernoulli mid-span bending moment BEFORE/WHILE nails strain
                // Uniform load across 2-end pinned plank: M = F*L/8; single-end cantilever: M = F*L/2
                float momentDivisor = intactJoints >= 2 ? 8.0f : 2.0f;
                float midSpanMomentNm = (aerodynamicForceN * spanLengthM) / momentDivisor;
                float effectiveYieldNm = MathF.Max(50.0f, body.EffectiveFlexMomentNm);
                body.CenterFlexStressRatio = midSpanMomentNm / effectiveYieldNm;

                // 2. Check end fasteners (nails / bolts / hinges) first to see if weakest link pulls out intact
                int jointsBrokenHere = 0;
                float forcePerJoint = aerodynamicForceN / MathF.Max(1.0f, intactJoints);
                for (int j = 0; j < _jointCount; j++)
                {
                    ref var joint = ref _joints[j];
                    if (joint.IsBroken) continue;
                    if (joint.BodyA != i && joint.BodyB != i) continue;

                    float pulloutRatio = forcePerJoint / joint.MaxTensileForceN;
                    float shearRatio = (forcePerJoint * 0.9f) / joint.MaxShearForceN;
                    float jointStress = MathF.Max(pulloutRatio, shearRatio);
                    joint.LastStressRatio = MathF.Max(joint.LastStressRatio, jointStress);

                    if (jointStress >= 1.0f)
                    {
                        joint.IsBroken = true;
                        BrokenJointCount++;
                        jointsBrokenHere++;
                        structuralEvents++;
                        EmitJointDetachmentImpulse(in joint, forcePerJoint * FixedDeltaSeconds);
                    }
                }

                int remainingJoints = CountIntactJointsForBody(i);

                // 3. If ALL nails pulled out before center flex hit 1.0 -> plank lifts WHOLE & INTACT!
                if (jointsBrokenHere > 0 && remainingJoints == 0)
                {
                    body.IsSupportedByGraph = false;
                    IntactPlanksDetachedCount++;
                    Vector3 liftKick = windDir * (aerodynamicForceN * FixedDeltaSeconds * 3.5f / body.EffectiveMassKg);
                    liftKick.Y = MathF.Max(liftKick.Y, 4.5f);
                    body.Velocity += liftKick;
                    body.AngularVelocity += Vector3.Cross(body.GrainAxis, windDir) * 3.2f;
                    continue;
                }

                // 4. If bolts/nails held (or 1 end stayed pinned!) and center bending exceeded yield -> SNAP IN HALF!
                if (body.CenterFlexStressRatio >= 1.0f && !body.HasSplitFromFlex && spanLengthM >= 1.8f)
                {
                    if (SplitPlankAtCenterFlex(i, windDir, aerodynamicForceN))
                    {
                        CenterFlexSplitCount++;
                        structuralEvents++;
                    }
                }
            }
            else
            {
                // Free-flying plank/beam caught inside the swirling Rankine tornado vortex!
                // Broad-face aerodynamic lift + eyewall Bernoulli updraft sustains authentic 140-220kg timber beams aloft
                float mass = body.EffectiveMassKg;
                Vector3 accel = windDir * ((aerodynamicForceN * 2.25f) / mass);
                accel.Y += (0.5f * airDensityKgM3 * localUpdraft * localUpdraft * exposedArea * 2.6f) / mass;
                // Clamp extreme acceleration to keep 60Hz integration rock-solid
                float accelMag = accel.Length();
                if (accelMag > 65.0f) accel *= (65.0f / accelMag);

                body.Velocity += accel * FixedDeltaSeconds;
                // Natural tumbling torque induced by vortex wind shear along plank grain
                Vector3 swirlTorque = Vector3.Cross(Vector3.Transform(body.GrainAxis, body.Orientation), windDir) * 2.4f;
                body.AngularVelocity += swirlTorque * FixedDeltaSeconds;
                if (body.AngularVelocity.LengthSquared() > 64.0f)
                    body.AngularVelocity = Vector3.Normalize(body.AngularVelocity) * 8.0f;
            }
        }

        if (structuralEvents > 0)
        {
            EvaluateStructuralIntegrityGraph();
            MicroMeshRevision++;
        }

        return structuralEvents;
    }

    /// <summary>
    /// Snaps a flexed plank cleanly at mid-span along its GrainAxis into TWO cohesive half-planks
    /// (e.g. 1x4x40 -> two 1x4x20 rigid bodies) instead of exploding into 160 loose cubes!
    /// Re-wires any surviving end joints to their respective halves and emits grain splinters at the break.
    /// </summary>
    private bool SplitPlankAtCenterFlex(int bodyIndex, Vector3 windDir, float aerodynamicForceN)
    {
        if (_bodyCount >= _bodies.Capacity) return false;

        ref var orig = ref _bodies[bodyIndex];
        Vector3 worldGrain = Vector3.Transform(orig.GrainAxis, orig.Orientation);
        if (worldGrain.LengthSquared() < 1e-6f) worldGrain = Vector3.UnitZ;
        else worldGrain = Vector3.Normalize(worldGrain);

        // Halve the dimension aligned with the plank's grain axis AND split the true IsotropicMicroVoxelGrid!
        Vector3 halfExt = orig.HalfExtents;
        float quarterLen;
        int splitAxis;
        if (MathF.Abs(orig.GrainAxis.X) >= MathF.Abs(orig.GrainAxis.Y) && MathF.Abs(orig.GrainAxis.X) >= MathF.Abs(orig.GrainAxis.Z))
        {
            splitAxis = 0;
            quarterLen = halfExt.X * 0.5f;
            halfExt.X *= 0.5f;
        }
        else if (MathF.Abs(orig.GrainAxis.Y) >= MathF.Abs(orig.GrainAxis.Z))
        {
            splitAxis = 1;
            quarterLen = halfExt.Y * 0.5f;
            halfExt.Y *= 0.5f;
        }
        else
        {
            splitAxis = 2;
            quarterLen = halfExt.Z * 0.5f;
            halfExt.Z *= 0.5f;
        }

        if (!orig.MicroGrid.SplitAtMidpoint(splitAxis, out var negGrid, out var posGrid))
        {
            negGrid = IsotropicMicroVoxelGrid.CreateFullForExtents(halfExt);
            posGrid = negGrid;
        }

        Vector3 breakPoint = orig.Position;
        Vector3 negCenter = breakPoint - worldGrain * quarterLen;
        Vector3 posCenter = breakPoint + worldGrain * quarterLen;
        float halfMass = MathF.Max(1.0f, orig.BaseMassKg * 0.5f);

        // Spawn the positive-half cohesive isotropic plank
        int newId = _bodyCount++;
        _bodies[newId] = orig;
        _bodies[newId].Id = newId;
        _bodies[newId].Position = posCenter;
        _bodies[newId].HalfExtents = halfExt;
        _bodies[newId].BaseMassKg = halfMass;
        _bodies[newId].HasSplitFromFlex = true;
        _bodies[newId].CenterFlexStressRatio = 0.0f;
        _bodies[newId].IsSupportedByGraph = false;
        _bodies[newId].MicroGrid = posGrid;
        _bodies[newId].InitialMicroVoxelCount = posGrid.TotalCapacity;
        _bodies[newId].MicroVoxelCount = posGrid.PopCount();

        // Update original body to become the negative-half cohesive isotropic plank
        orig.Position = negCenter;
        orig.HalfExtents = halfExt;
        orig.BaseMassKg = halfMass;
        orig.HasSplitFromFlex = true;
        orig.CenterFlexStressRatio = 0.0f;
        orig.IsSupportedByGraph = false;
        orig.MicroGrid = negGrid;
        orig.InitialMicroVoxelCount = negGrid.TotalCapacity;
        orig.MicroVoxelCount = negGrid.PopCount();

        // Release/break joints attached to this plank so both snapped halves fly dramatically out of the deck
        for (int j = 0; j < _jointCount; j++)
        {
            ref var joint = ref _joints[j];
            if (joint.IsBroken) continue;
            if (joint.BodyA == bodyIndex || joint.BodyB == bodyIndex)
            {
                joint.IsBroken = true;
                BrokenJointCount++;
                EmitJointDetachmentImpulse(in joint, aerodynamicForceN * FixedDeltaSeconds);
            }
        }

        // Apply crisp outward-and-upward snap velocity + opposite spin to each half!
        float kickMag = Math.Clamp(aerodynamicForceN * 0.0022f, 3.5f, 14.0f);
        Vector3 upLift = windDir * kickMag + Vector3.UnitY * 4.0f;
        Vector3 spinAxis = Vector3.Cross(worldGrain, Vector3.UnitY);
        if (spinAxis.LengthSquared() < 1e-4f) spinAxis = Vector3.UnitX;
        else spinAxis = Vector3.Normalize(spinAxis);

        orig.Velocity += upLift - worldGrain * 1.4f;
        orig.AngularVelocity += spinAxis * 4.2f;
        _bodies[newId].Velocity += upLift + worldGrain * 1.4f;
        _bodies[newId].AngularVelocity -= spinAxis * 4.2f;

        // Emit a crisp burst of 12.5cm wood splinters right at the mid-span fracture line!
        EmitDebrisBurst(breakPoint, upLift * 0.7f, orig.Material, count: 10);
        TotalMicroVoxelsCarved += 10;
        return true;
    }

    public void StepMicroTick(ulong microTickIndex) => StepMicroTick(microTickIndex, world: null, ambientWeatherMoisture01: 0.0f);

    public void StepMicroTick(ulong microTickIndex, IVoxelVolume? world) => StepMicroTick(microTickIndex, world, ambientWeatherMoisture01: 0.0f);

    /// <summary>
    /// Advances all detached structural bodies and 12.5cm micro-voxel debris by one discrete 60Hz tick.
    /// Continuously couples ALL wood structures to real VoxelWorld moisture &amp; weather rainfall,
    /// rips exposed VoxelWorld wood blocks during active tornadoes, and runs Archimedean buoyancy with 0-byte GC.
    /// </summary>
    public void StepMicroTick(ulong microTickIndex, IVoxelVolume? world, float ambientWeatherMoisture01)
    {
        _currentMicroTick = microTickIndex;

        // 0. Advance active Rankine Vortex Tornado sweep & stress real VoxelWorld wood structures
        if (IsTornadoActive)
        {
            _tornadoElapsedSeconds += FixedDeltaSeconds;
            TornadoPosition += TornadoSweepVelocity * FixedDeltaSeconds;
            ApplyTornadoVortexStep(TornadoPosition, TornadoCoreRadiusM, TornadoPeakWindMs, TornadoUpdraftMs);
            if (world != null && (microTickIndex % 6 == 0))
            {
                ApplyWorldWoodTornadoStress(world, TornadoPosition, TornadoCoreRadiusM, TornadoPeakWindMs, ambientWeatherMoisture01);
            }
            if (_tornadoElapsedSeconds >= _tornadoMaxDurationSeconds)
            {
                IsTornadoActive = false;
            }
        }

        // 0b. Continuously synchronize real world moisture onto ALL wood bodies (0.5Hz cadence = 0 overhead)
        IVoxelVolume? activeWorld = world ?? _boundVoxelWorld;
        _lastStepWorld = activeWorld;
        if (activeWorld != null && (microTickIndex % 30 == 0))
        {
            for (int i = 0; i < _bodyCount; i++)
            {
                ref var b = ref _bodies[i];
                if (!b.IsActive || !MaterialRegistry.IsWood(b.Material)) continue;
                float targetMoisture = SampleWorldMoisture01(activeWorld, b.Position, ambientWeatherMoisture01);
                // Smooth capillary absorption / evaporative drying (zero sudden snaps)
                b.Moisture01 += (targetMoisture - b.Moisture01) * 0.15f;
            }
        }

        StepBodiesAndDebrisSolver(activeWorld);
    }

    /// <summary>
    /// Thread-safe zero-allocation drain of pending fluid splash events for Godot particle presentation.
    /// </summary>
    public int DrainFluidSplashEvents(Span<FluidSplashEvent> destination)
    {
        lock (_splashLock)
        {
            int count = Math.Min(_splashCount, destination.Length);
            for (int i = 0; i < count; i++)
            {
                destination[i] = _splashEvents[i];
            }
            _splashCount = 0;
            return count;
        }
    }

    private void RecordFluidSplash(Vector3 position, float impactSpeed, float volumeM3, bool isMagma)
    {
        TotalFluidSplashes++;
        lock (_splashLock)
        {
            if (_splashCount < _splashEvents.Length)
            {
                _splashEvents[_splashCount++] = new FluidSplashEvent
                {
                    Position = position,
                    ImpactSpeed = impactSpeed,
                    VolumeM3 = volumeM3,
                    IsMagma = isMagma
                };
            }
        }
    }

    private void ResolveBodyVoxelWorldCollision(ref StructuralBody body, Vector3 prevPos, IVoxelVolume world)
    {
        int cx = (int)MathF.Floor(body.Position.X);
        int cz = (int)MathF.Floor(body.Position.Z);
        int midY = (int)MathF.Floor(body.Position.Y);

        // 1. Horizontal wall collision against solid stone buildings / cliffs
        float horizRadius = MathF.Min(0.45f, MathF.Max(body.HalfExtents.X, body.HalfExtents.Z));
        if (MathF.Abs(body.Velocity.X) > 0.05f)
        {
            int wallX = (int)MathF.Floor(body.Position.X + MathF.Sign(body.Velocity.X) * horizRadius);
            if (world.GetVoxel(wallX, midY, cz).IsSolid)
            {
                float slamSpeed = MathF.Abs(body.Velocity.X);
                body.Position.X = prevPos.X;
                body.Velocity.X = -body.Velocity.X * 0.35f;
                body.AngularVelocity *= 0.72f;
                TotalTerrainBounces++;
                TryShatterBodyOnImpact(ref body, slamSpeed);
            }
        }

        if (MathF.Abs(body.Velocity.Z) > 0.05f)
        {
            int wallZ = (int)MathF.Floor(body.Position.Z + MathF.Sign(body.Velocity.Z) * horizRadius);
            if (world.GetVoxel(cx, midY, wallZ).IsSolid)
            {
                float slamSpeed = MathF.Abs(body.Velocity.Z);
                body.Position.Z = prevPos.Z;
                body.Velocity.Z = -body.Velocity.Z * 0.35f;
                body.AngularVelocity *= 0.72f;
                TotalTerrainBounces++;
                TryShatterBodyOnImpact(ref body, slamSpeed);
            }
        }

        // 2. Vertical sloping terrain floor resolution using TRUE rotated OBB vertical extent + plank endpoints!
        // Prevents rotated 5m planks from stabbing halfway into sloped hills.
        float obbHalfY = MathF.Abs(Vector3.Transform(new Vector3(body.HalfExtents.X, 0, 0), body.Orientation).Y)
                       + MathF.Abs(Vector3.Transform(new Vector3(0, body.HalfExtents.Y, 0), body.Orientation).Y)
                       + MathF.Abs(Vector3.Transform(new Vector3(0, 0, body.HalfExtents.Z), body.Orientation).Y);

        Vector3 worldGrain = Vector3.Transform(body.GrainAxis, body.Orientation);
        float halfLen = MathF.Max(body.HalfExtents.X, MathF.Max(body.HalfExtents.Y, body.HalfExtents.Z));

        // Sample ground under center AND both ends of elongated planks
        float bestSurfaceY = float.MinValue;
        int bestVx = cx, bestVy = (int)MathF.Floor(body.Position.Y - obbHalfY), bestVz = cz;

        for (int s = -1; s <= 1; s++)
        {
            Vector3 samplePt = s == 0 ? body.Position : body.Position + worldGrain * (s * halfLen * 0.85f);
            int sx = (int)MathF.Floor(samplePt.X);
            int sz = (int)MathF.Floor(samplePt.Z);
            float sampleBottomY = s == 0 ? (body.Position.Y - obbHalfY) : (samplePt.Y - body.HalfExtents.Y - 0.05f);
            int footVy = (int)MathF.Floor(sampleBottomY);

            if (world.GetVoxel(sx, footVy, sz).IsSolid)
            {
                int topSolidY = footVy;
                while (topSolidY < footVy + 3 && world.GetVoxel(sx, topSolidY + 1, sz).IsSolid)
                {
                    topSolidY++;
                }
                float surfY = topSolidY + 1.0f;
                float reqCenterY = s == 0
                    ? surfY + obbHalfY
                    : surfY + body.HalfExtents.Y - (samplePt.Y - body.Position.Y);
                if (reqCenterY > bestSurfaceY)
                {
                    bestSurfaceY = reqCenterY;
                    bestVx = sx;
                    bestVy = topSolidY;
                    bestVz = sz;
                }
            }
        }

        if (bestSurfaceY > float.MinValue && body.Position.Y < bestSurfaceY)
        {
            // Derive true local terrain normal from neighboring solid column heights
            float hPosX = SampleLocalColumnTop(world, bestVx + 1, bestVy, bestVz);
            float hNegX = SampleLocalColumnTop(world, bestVx - 1, bestVy, bestVz);
            float hPosZ = SampleLocalColumnTop(world, bestVx, bestVy, bestVz + 1);
            float hNegZ = SampleLocalColumnTop(world, bestVx, bestVy, bestVz - 1);

            Vector3 normal = Vector3.Normalize(new Vector3(-(hPosX - hNegX) * 0.5f, 1.0f, -(hPosZ - hNegZ) * 0.5f));
            float vn = Vector3.Dot(body.Velocity, normal);
            float impactSpeed = vn < 0f ? -vn : MathF.Abs(body.Velocity.Y);

            body.Position.Y = bestSurfaceY;

            // Smoothly flatten pitch/roll of resting planks toward the terrain slope normal so boards lie flat!
            Vector3 bodyUp = Vector3.Transform(body.PrimaryNormal, body.Orientation);
            if (Vector3.Dot(bodyUp, normal) < 0f) bodyUp = -bodyUp;
            Vector3 alignAxis = Vector3.Cross(bodyUp, normal);
            if (alignAxis.LengthSquared() > 1e-4f)
            {
                float alignSin = Math.Clamp(alignAxis.Length(), 0f, 1f);
                Quaternion flattenRot = Quaternion.CreateFromAxisAngle(Vector3.Normalize(alignAxis), MathF.Asin(alignSin) * 0.22f);
                body.Orientation = Quaternion.Normalize(flattenRot * body.Orientation);
            }

            if (vn < 0f)
            {
                Vector3 vNormal = normal * vn;
                Vector3 vTangent = body.Velocity - vNormal;
                body.Velocity = (vTangent * 0.74f) - (vNormal * 0.22f);

                Vector3 downhill = new Vector3(normal.X, 0f, normal.Z);
                if (downhill.LengthSquared() > 0.04f)
                {
                    body.Velocity += downhill * (GravityMs2 * FixedDeltaSeconds * 0.55f);
                    body.AngularVelocity *= 0.68f;
                }
                else
                {
                    body.AngularVelocity *= 0.55f;
                }
            }
            else
            {
                body.Velocity.X *= 0.74f;
                body.Velocity.Z *= 0.74f;
                body.AngularVelocity *= 0.55f;
            }

            TotalTerrainBounces++;
            TryShatterBodyOnImpact(ref body, impactSpeed);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SampleLocalColumnTop(IVoxelVolume world, int x, int refY, int z)
    {
        for (int dy = 2; dy >= -2; dy--)
        {
            if (world.GetVoxel(x, refY + dy, z).IsSolid)
            {
                return refY + dy + 1.0f;
            }
        }
        return refY - 2.0f;
    }

    public int WorldWoodBlocksDetachedCount { get; private set; }

    /// <summary>
    /// Universal World-Wide Wood Application: scans exposed VoxelWorld wood blocks (WoodOak, WoodPine,
    /// WoodRedwood, WoodTowerCap — trees, shelters, player-built timber) inside a tornado eyewall,
    /// evaluates MaterialRegistry shear yield degraded by real voxel MoistureSlider + ambient rain,
    /// and detaches weakened exposed wood blocks directly into live isotropic 12.5cm rigid bodies!
    /// Zero heap allocations.
    /// </summary>
    /// <summary>
    /// Samples real VoxelWorld wood structures (trees, cabins, bridges, player-built timber),
    /// evaluates MaterialRegistry shear yield (kPa -> Pa) degraded by real voxel MoistureSlider + ambient rain
    /// against aerodynamic canopy sail area &amp; lever-arm bending stress,
    /// detaches weakened wood blocks into live isotropic 12.5cm rigid bodies, and collapses orphaned upper trunks/canopies!
    /// Zero heap allocations.
    /// </summary>
    public int ApplyWorldWoodTornadoStress(
        IVoxelVolume world,
        Vector3 vortexCenter,
        float coreRadiusM,
        float peakWindSpeedMs,
        float ambientWeatherMoisture01 = 0.0f)
    {
        int detached = 0;
        int radiusCells = Math.Clamp((int)MathF.Ceiling(coreRadiusM), 2, 6);
        int cx = (int)MathF.Floor(vortexCenter.X);
        int cy = (int)MathF.Floor(vortexCenter.Y);
        int cz = (int)MathF.Floor(vortexCenter.Z);
        float dynamicPressurePa = 0.5f * 1.225f * peakWindSpeedMs * peakWindSpeedMs;
        const float BluffDragCoeff = 1.4f;
        // Root-collar / mortise-tenon neck section modulus S = pi * d^3 / 32 for d ~= 0.28m (~0.0022 m^3)
        const float EffectiveTrunkCoreSectionModulusM3 = 0.0022f;

        for (int dy = -8; dy <= 20 && detached < 4; dy++)
        {
            for (int dz = -radiusCells; dz <= radiusCells && detached < 4; dz++)
            {
                for (int dx = -radiusCells; dx <= radiusCells && detached < 4; dx++)
                {
                    if (dx * dx + dz * dz > radiusCells * radiusCells) continue;
                    int wx = cx + dx;
                    int wy = cy + dy;
                    int wz = cz + dz;

                    Voxel v = world.GetVoxel(wx, wy, wz);
                    if (!v.IsSolid || !MaterialRegistry.IsWood(v.Material)) continue;

                    // Count exposed faces (only wind-exposed wood catches aerodynamic uplift!)
                    int exposed = 0;
                    if (!world.GetVoxel(wx + 1, wy, wz).IsSolid) exposed++;
                    if (!world.GetVoxel(wx - 1, wy, wz).IsSolid) exposed++;
                    if (!world.GetVoxel(wx, wy + 1, wz).IsSolid) exposed++;
                    if (!world.GetVoxel(wx, wy, wz + 1).IsSolid) exposed++;
                    if (!world.GetVoxel(wx, wy, wz - 1).IsSolid) exposed++;
                    if (exposed < 2) continue;

                    float moisture = SampleWorldMoisture01(world, new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f), ambientWeatherMoisture01);
                    var props = MaterialRegistry.GetProperties(v.Material);
                    // Convert RawMaterialProperties.ShearYield from kPa to Pa (1 kPa = 1000 Pa)
                    float effectiveShearPa = props.ShearYield * 1000.0f * (1.0f - 0.45f * moisture);

                    MeasureTreeSailAreaAndLever(world, wx, wy, wz, exposed, out float sailAreaM2, out float leverArmM);
                    float windForceN = dynamicPressurePa * BluffDragCoeff * sailAreaM2;
                    float bendingStressPa = (windForceN * leverArmM) / EffectiveTrunkCoreSectionModulusM3;

                    if (bendingStressPa >= effectiveShearPa)
                    {
                        UnifiedPotentialField.CommitConservativeVoxelSet(world, wx, wy, wz, Voxel.Air, _unifiedField);
                        WorldVoxelsMutatedCount++;

                        Vector3 worldCenter = new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                        Vector3 radial = worldCenter - vortexCenter;
                        radial.Y = 0f;
                        Vector3 tangent = radial.LengthSquared() > 1e-4f
                            ? Vector3.Normalize(new Vector3(-radial.Z, 0f, radial.X))
                            : Vector3.UnitX;

                        int id = SpawnDetachedMicroIslandBody(
                            worldCenter,
                            MicroVoxelBrick8x8x8.Full,
                            tangent * 8.5f + Vector3.UnitY * 9.0f,
                            v.Material,
                            moisture);
                        if (id >= 0)
                        {
                            WorldWoodBlocksDetachedCount++;
                            detached++;
                        }

                        // Collapse any orphaned upper trunk & canopy voxels so no floating tree tops remain
                        detached += CollapseOrphanedTreeComponents(world, wx, wy, wz, vortexCenter, tangent * 6.5f + Vector3.UnitY * 6.0f, moisture);
                    }
                }
            }
        }
        return detached;
    }

    private int ApplyBlastToVoxelWorldWood(IVoxelVolume world, Vector3 blastOrigin, float peakOverpressurePa, float fireballRadiusMeters)
    {
        int detached = 0;
        int radiusCells = Math.Clamp((int)MathF.Ceiling(MathF.Max(fireballRadiusMeters * 2.2f, 3.0f)), 2, 12);
        int cx = (int)MathF.Floor(blastOrigin.X);
        int cy = (int)MathF.Floor(blastOrigin.Y);
        int cz = (int)MathF.Floor(blastOrigin.Z);

        for (int dy = -radiusCells; dy <= radiusCells; dy++)
        {
            for (int dz = -radiusCells; dz <= radiusCells; dz++)
            {
                for (int dx = -radiusCells; dx <= radiusCells; dx++)
                {
                    int wx = cx + dx;
                    int wy = cy + dy;
                    int wz = cz + dz;
                    Vector3 cellCenter = new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                    Vector3 toCell = cellCenter - blastOrigin;
                    float distSq = toCell.LengthSquared();
                    float dist = MathF.Sqrt(distSq);
                    if (dist > radiusCells) continue;

                    Voxel v = world.GetVoxel(wx, wy, wz);
                    if (!v.IsSolid || !MaterialRegistry.IsWood(v.Material)) continue;

                    float moisture = SampleWorldMoisture01(world, cellCenter, 0.0f);
                    var props = MaterialRegistry.GetProperties(v.Material);
                    float effectiveShearPa = props.ShearYield * 1000.0f * (1.0f - 0.45f * moisture);
                    float pressurePa = peakOverpressurePa / (1.0f + distSq * 0.45f);
                    MeasureTreeSailAreaAndLever(world, wx, wy, wz, exposedFaces: 3, out float sailAreaM2, out float leverArmM);
                    const float EffectiveTrunkCoreSectionModulusM3 = 0.0022f; // Root-collar / mortise neck S = pi*d^3/32
                    float blastBendingStressPa = (pressurePa * sailAreaM2 * leverArmM) / EffectiveTrunkCoreSectionModulusM3;

                    // Within fireball core or where blast cantilever bending stress exceeds moisture-degraded yield (Pa)
                    bool insideFireball = dist <= fireballRadiusMeters;
                    if (!insideFireball && blastBendingStressPa < effectiveShearPa) continue;

                    UnifiedPotentialField.CommitConservativeVoxelSet(world, wx, wy, wz, Voxel.Air, _unifiedField);
                    WorldVoxelsMutatedCount++;

                    Vector3 dir = dist > 1e-4f ? toCell / dist : Vector3.UnitY;
                    float speed = Math.Clamp(pressurePa / 1200.0f, 3.5f, 16.0f);
                    if (insideFireball)
                    {
                        EmitDebrisBurst(cellCenter, dir * speed, v.Material, 8);
                    }
                    else
                    {
                        SpawnDetachedMicroIslandBody(cellCenter, MicroVoxelBrick8x8x8.Full, dir * speed + Vector3.UnitY * 2.5f, v.Material, moisture);
                    }
                    WorldWoodBlocksDetachedCount++;
                    detached++;

                    detached += CollapseOrphanedTreeComponents(world, wx, wy, wz, blastOrigin, dir * (speed * 0.65f), moisture);
                }
            }
        }
        return detached;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsTreeOrCanopyMaterial(MaterialId id) =>
        MaterialRegistry.IsWood(id) ||
        id is MaterialId.FloraLeaves or MaterialId.FloraNeedleLeaves or MaterialId.FloraSporeCap or MaterialId.FloraPlumpHelmet or MaterialId.FloraVine;

    private static void MeasureTreeSailAreaAndLever(
        IVoxelVolume world, int wx, int wy, int wz, int exposedFaces,
        out float sailAreaM2, out float leverArmM)
    {
        int upperColumn = 0;
        for (int h = 1; h <= 16; h++)
        {
            Voxel up = world.GetVoxel(wx, wy + h, wz);
            if (!up.IsSolid || !IsTreeOrCanopyMaterial(up.Material)) break;
            upperColumn++;
        }

        // Sample canopy width at the top of the column to capture crown sail area
        int canopyExtra = 0;
        if (upperColumn > 0)
        {
            int topY = wy + upperColumn;
            for (int cz = -2; cz <= 2; cz++)
            {
                for (int cx = -2; cx <= 2; cx++)
                {
                    if (cx == 0 && cz == 0) continue;
                    Voxel c = world.GetVoxel(wx + cx, topY, wz + cz);
                    if (c.IsSolid && IsTreeOrCanopyMaterial(c.Material)) canopyExtra++;
                }
            }
        }

        sailAreaM2 = 1.0f + 0.5f * exposedFaces + upperColumn * 1.25f + canopyExtra * 0.85f;
        leverArmM = MathF.Max(1.0f, 0.5f + upperColumn * 0.65f);
    }

    private int CollapseOrphanedTreeComponents(
        IVoxelVolume world,
        int severedX,
        int severedY,
        int severedZ,
        Vector3 forceOrigin,
        Vector3 launchVel,
        float moisture)
    {
        int collapsed = 0;
        // Check 6 neighbors (prioritizing upward trunk/canopy) for disconnected tree/flora components
        ReadOnlySpan<(int dx, int dy, int dz)> seeds = stackalloc (int, int, int)[]
        {
            (0, 1, 0), (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, -1, 0)
        };

        for (int s = 0; s < seeds.Length; s++)
        {
            int sx = severedX + seeds[s].dx;
            int sy = severedY + seeds[s].dy;
            int sz = severedZ + seeds[s].dz;
            Voxel sv = world.GetVoxel(sx, sy, sz);
            if (!sv.IsSolid || !IsTreeOrCanopyMaterial(sv.Material)) continue;

            _treeVisited.Clear();
            int head = 0;
            int tail = 0;
            _treeVisited.Add((sx, sy, sz));
            _treeBfsQueue[tail++] = (sx, sy, sz);
            bool grounded = false;

            while (head < tail && tail < _treeBfsQueue.Length)
            {
                var (vx, vy, vz) = _treeBfsQueue[head++];
                for (int n = 0; n < seeds.Length; n++)
                {
                    int nx = vx + seeds[n].dx;
                    int ny = vy + seeds[n].dy;
                    int nz = vz + seeds[n].dz;
                    if (_treeVisited.Contains((nx, ny, nz))) continue;

                    Voxel nv = world.GetVoxel(nx, ny, nz);
                    if (!nv.IsSolid) continue;

                    if (!IsTreeOrCanopyMaterial(nv.Material))
                    {
                        // Anchored to solid terrain/rock/soil/masonry
                        grounded = true;
                        break;
                    }

                    if (tail < _treeBfsQueue.Length)
                    {
                        _treeVisited.Add((nx, ny, nz));
                        _treeBfsQueue[tail++] = (nx, ny, nz);
                    }
                }
                if (grounded) break;
            }

            if (!grounded)
            {
                int spawnedFromComponent = 0;
                for (int i = 0; i < tail; i++)
                {
                    var (ox, oy, oz) = _treeBfsQueue[i];
                    Voxel ov = world.GetVoxel(ox, oy, oz);
                    if (!ov.IsSolid || !IsTreeOrCanopyMaterial(ov.Material)) continue;

                    UnifiedPotentialField.CommitConservativeVoxelSet(world, ox, oy, oz, Voxel.Air, _unifiedField);
                    WorldVoxelsMutatedCount++;

                    Vector3 cellPos = new Vector3(ox + 0.5f, oy + 0.5f, oz + 0.5f);
                    if (MaterialRegistry.IsWood(ov.Material) && spawnedFromComponent < 4)
                    {
                        int bid = SpawnDetachedMicroIslandBody(cellPos, MicroVoxelBrick8x8x8.Full, launchVel, ov.Material, moisture);
                        if (bid >= 0)
                        {
                            WorldWoodBlocksDetachedCount++;
                            spawnedFromComponent++;
                        }
                    }
                    else
                    {
                        EmitDebrisBurst(cellPos, launchVel * 0.7f, ov.Material, 4);
                    }
                    collapsed++;
                }
            }
        }

        return collapsed;
    }

    private void TryShatterBodyOnImpact(ref StructuralBody body, float impactSpeed)
    {
        if (body.SheathArchetype != SheathPropArchetype.None && body.MicroVoxelCount > 0)
        {
            var sheathProf = HybridSheathVoxelRegistry.GetProfile(body.SheathArchetype);
            var fracProf = MaterialFractureProfile.FromMaterial(body.Material);
            bool isBrittle = sheathProf.IsBrittleShatter || fracProf.ShapeKind == DebrisFractureShape.BrittleShatter;
            float impactEnergyJ = 0.5f * body.EffectiveMassKg * impactSpeed * impactSpeed;
            if (isBrittle && impactEnergyJ >= sheathProf.ShatterEnergyThresholdJ)
            {
                int shards = Math.Clamp(body.MicroVoxelCount / 2, 12, 32);
                EmitDebrisBurst(
                    body.Position,
                    new Vector3(body.Velocity.X * 0.45f, impactSpeed * 0.45f + 1.2f, body.Velocity.Z * 0.45f),
                    body.Material,
                    shards);
                TotalMicroVoxelsCarved += body.MicroVoxelCount;
                body.MicroVoxelCount = 0;
                body.IsActive = false;
                ShatteredSheathPropCount++;
                MicroMeshRevision++;
                return;
            }
        }

        if (impactSpeed > 4.5f && body.MicroVoxelCount > 12)
        {
            int carved = body.MicroGrid.CarveAnisotropicMeters(
                new Vector3(0f, -body.HalfExtents.Y * 0.6f, 0f),
                body.GrainAxis,
                0.28f,
                anisotropyRatio: 2.0f);
            if (carved > 0)
            {
                if (!body.HasCustomMicroDamage)
                {
                    body.HasCustomMicroDamage = true;
                    CustomMicroDamageBodyCount++;
                }
                body.MicroVoxelCount = body.MicroGrid.PopCount();
                TotalMicroVoxelsCarved += carved;
                MicroMeshRevision++;
                EmitDebrisBurst(body.Position, new Vector3(body.Velocity.X * 0.5f, impactSpeed * 0.35f, body.Velocity.Z * 0.5f), body.Material, Math.Min(carved, 12));
            }
        }
    }

    public void StepSimulationTick(ulong simulationTickIndex)
    {
        if (simulationTickIndex > _currentMicroTick)
            _currentMicroTick = simulationTickIndex;
        EvaluateStructuralIntegrityGraph();
    }

    public void StepMacroTick(ulong macroTickIndex) { }

    private int CountIntactJointsForBody(int bodyId)
    {
        int count = 0;
        for (int j = 0; j < _jointCount; j++)
        {
            if (!_joints[j].IsBroken && (_joints[j].BodyA == bodyId || _joints[j].BodyB == bodyId))
                count++;
        }
        return count;
    }

    /// <summary>
    /// Emits 12.5cm micro-voxel debris chips from terrain mining or fracture into the zero-alloc ring buffer.
    /// Rendered by Godot's single-draw-call MultiMeshInstance3D.
    /// </summary>
    public void EmitTerrainMicroDebris(Vector3 worldOrigin, Vector3 impulseVelocity, MaterialId material, int count)
    {
        int clamped = Math.Clamp(count, 0, 32);
        if (clamped <= 0) return;
        TotalMicroVoxelsCarved += clamped;
        EmitDebrisBurst(worldOrigin, impulseVelocity, material, clamped);
    }

    public void EmitTerrainMicroDebris(Vector3 worldOrigin, Vector3 impulseVelocity, MaterialId material, int count, Quaternion orientation)
    {
        int clamped = Math.Clamp(count, 0, 32);
        if (clamped <= 0) return;
        TotalMicroVoxelsCarved += clamped;
        EmitDebrisBurst(worldOrigin, impulseVelocity, material, clamped, orientation);
    }

    /// <summary>
    /// Spawns a detached dynamic OBB rigid body carrying a severed 8x8x8 micro-voxel island (13+ sub-voxels).
    /// Conserves mass via PopCount() and derives spin torque from ComputeLocalCenterOfMass().
    /// </summary>
    public int SpawnDetachedMicroIslandBody(
        Vector3 worldCellCenter,
        in MicroVoxelBrick8x8x8 islandBrick,
        Vector3 initialVelocity,
        MaterialId material,
        float moisture01 = 0.0f,
        bool isMinedBigChunk = false)
    {
        int popCount = islandBrick.PopCount();
        if (popCount <= 0) return -1;

        int id;
        if (_bodyCount < _bodies.Capacity)
        {
            id = _bodyCount++;
        }
        else
        {
            // Ring-recycle the oldest non-static dynamic body to guarantee bounded memory & 0 GC
            id = -1;
            for (int i = 0; i < _bodies.Capacity; i++)
            {
                if (!_bodies[i].IsStaticAnchor)
                {
                    id = i;
                    break;
                }
            }
            if (id < 0) return -1;
        }

        var halfExt = new Vector3(0.5f, 0.5f, 0.5f);
        var isoGrid = IsotropicMicroVoxelGrid.CreateFromBrick8x8x8(in islandBrick);
        Vector3 comOffset = isoGrid.ComputeLocalCenterOfMass();
        float m01 = Math.Clamp(moisture01, 0.0f, 1.0f);
        float baseMassKg = ComputeAuthoritativeMassKg(halfExt, material, m01);

        _bodies[id] = new StructuralBody
        {
            Id = id,
            Position = worldCellCenter + comOffset,
            Velocity = initialVelocity,
            Orientation = Quaternion.Identity,
            AngularVelocity = Vector3.Cross(comOffset + new Vector3(0.05f, 0.08f, -0.04f), initialVelocity + Vector3.UnitY * 1.5f) * 3.5f,
            HalfExtents = halfExt,
            PrimaryNormal = Vector3.UnitY,
            GrainAxis = Vector3.UnitY,
            BaseMassKg = baseMassKg,
            Moisture01 = m01,
            MaxFlexMomentNm = ComputeAuthoritativeFlexMomentNm(halfExt, material),
            CenterFlexStressRatio = 0.0f,
            Material = material,
            IsStaticAnchor = false,
            IsActive = true,
            IsSupportedByGraph = false,
            HasSplitFromFlex = false,
            HasCustomMicroDamage = popCount < isoGrid.TotalCapacity,
            InitialMicroVoxelCount = isoGrid.TotalCapacity,
            MicroVoxelCount = popCount,
            BodyGeneration = ++_bodyGenerationCounter,
            IsMinedBigChunk = isMinedBigChunk,
            MicroGrid = isoGrid
        };
        MicroMeshRevision++;
        return id;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsHardRockOreOrGemMaterial(MaterialId material)
    {
        if (material == MaterialId.None) return false;
        MaterialCategory cat = MaterialRegistry.GetCategory(material);
        return SmoothVoxelSdfEvaluator.IsRockCategory(cat) ||
               cat == MaterialCategory.Ore ||
               cat == MaterialCategory.Gem;
    }

    /// <summary>
    /// Builds a jagged/faceted 8x8x8 rock or crystal chunk brick on the stack (0-byte GC)
    /// for detached big chunks produced by mining hard stone, ores, and gems.
    /// </summary>
    public static MicroVoxelBrick8x8x8 CreateFacetedRockChunkBrick(MaterialId material)
    {
        MicroVoxelBrick8x8x8 brick = default;
        MaterialCategory cat = MaterialRegistry.GetCategory(material);
        bool isCrystal = cat == MaterialCategory.Gem || material == MaterialId.RockObsidian;
        float radiusSq = isCrystal ? 11.5f : 13.0f;

        for (int y = 1; y <= 6; y++)
        {
            float dy = y - 3.5f;
            for (int z = 1; z <= 6; z++)
            {
                float dz = z - 3.5f;
                for (int x = 1; x <= 6; x++)
                {
                    float dx = x - 3.5f;
                    float metric = isCrystal
                        ? (MathF.Abs(dx) + MathF.Abs(dy) + MathF.Abs(dz)) * 2.15f
                        : (dx * dx) + (dy * dy) + (dz * dz);
                    if (metric <= radiusSq)
                    {
                        brick.SetSubVoxel(x, y, z, true);
                    }
                }
            }
        }
        return brick;
    }

    /// <summary>
    /// Breaks out small orb-collectible micro-debris chunks and, for hard rock/ore/gem materials,
    /// spawns a breakable physical big chunk (<see cref="SpawnDetachedMicroIslandBody"/>) that the Collector Orb
    /// leaves for the player to collect directly or shatter with a pickaxe strike. Zero steady-state GC.
    /// </summary>
    public int EmitMinedChunksFromStrike(
        Vector3 worldOrigin,
        Vector3 strikeImpulseVelocity,
        MaterialId material,
        int smallChunkCount,
        bool spawnBigChunk,
        out int bigChunkBodyId,
        float moisture01 = 0.0f)
    {
        bigChunkBodyId = -1;
        int clampedSmall = Math.Clamp(smallChunkCount, 0, 32);
        if (clampedSmall > 0)
        {
            EmitTerrainMicroDebris(worldOrigin, strikeImpulseVelocity, material, clampedSmall);
        }

        if (spawnBigChunk && IsHardRockOreOrGemMaterial(material))
        {
            MicroVoxelBrick8x8x8 chunkBrick = CreateFacetedRockChunkBrick(material);
            Vector3 launchVel = new(
                strikeImpulseVelocity.X * 0.45f,
                MathF.Max(1.4f, strikeImpulseVelocity.Y + 1.4f),
                strikeImpulseVelocity.Z * 0.45f);
            bigChunkBodyId = SpawnDetachedMicroIslandBody(
                worldOrigin,
                in chunkBrick,
                launchVel,
                material,
                moisture01,
                isMinedBigChunk: true);
        }

        return clampedSmall;
    }

    public int CountActiveBigChunks()
    {
        int count = 0;
        for (int i = 0; i < _bodyCount; i++)
        {
            ref readonly StructuralBody b = ref _bodies[i];
            if (b.IsActive && !b.IsStaticAnchor && (b.IsMinedBigChunk || (b.MicroVoxelCount >= 13 && IsHardRockOreOrGemMaterial(b.Material))))
            {
                count++;
            }
        }
        return count;
    }

    public bool TryGetActiveBigChunk(int bodyId, out Vector3 position, out MaterialId material, out int microVoxelCount)
    {
        if ((uint)bodyId < (uint)_bodyCount)
        {
            ref readonly StructuralBody b = ref _bodies[bodyId];
            if (b.IsActive && !b.IsStaticAnchor && (b.IsMinedBigChunk || b.MicroVoxelCount >= 13))
            {
                position = b.Position;
                material = b.Material;
                microVoxelCount = b.MicroVoxelCount;
                return true;
            }
        }
        position = Vector3.Zero;
        material = MaterialId.None;
        microVoxelCount = 0;
        return false;
    }

    public int FindNearestBigChunk(Vector3 origin, float maxRadiusMeters, out Vector3 chunkPosition, out MaterialId material)
    {
        float bestDistSq = maxRadiusMeters * maxRadiusMeters;
        int bestId = -1;
        chunkPosition = Vector3.Zero;
        material = MaterialId.None;

        for (int i = 0; i < _bodyCount; i++)
        {
            ref readonly StructuralBody b = ref _bodies[i];
            if (!b.IsActive || b.IsStaticAnchor) continue;
            if (!b.IsMinedBigChunk && (b.MicroVoxelCount < 13 || !IsHardRockOreOrGemMaterial(b.Material))) continue;

            float dSq = Vector3.DistanceSquared(origin, b.Position);
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                bestId = i;
                chunkPosition = b.Position;
                material = b.Material;
            }
        }

        return bestId;
    }

    /// <summary>
    /// Lets the player pick up a detached big rock/ore/gem chunk directly into <see cref="MaterialBagOfHolding"/>.
    /// Zero steady-state GC.
    /// </summary>
    public bool TryCollectBigChunkToBag(
        int bodyId,
        MaterialBagOfHolding materialBag,
        out MaterialId collectedMaterial,
        out int depositedUnits)
    {
        collectedMaterial = MaterialId.None;
        depositedUnits = 0;
        if (materialBag == null || (uint)bodyId >= (uint)_bodyCount) return false;

        ref StructuralBody b = ref _bodies[bodyId];
        if (!b.IsActive || b.IsStaticAnchor) return false;
        if (!b.IsMinedBigChunk && b.MicroVoxelCount < 13) return false;
        if (!MaterialBagOfHolding.CanAcceptMaterial(b.Material)) return false;

        int units = Math.Clamp(Math.Max(4, b.MicroVoxelCount / 16), 4, 32);
        if (!materialBag.TryDepositMaterial(b.Material, units)) return false;

        collectedMaterial = b.Material;
        depositedUnits = units;
        b.IsActive = false;
        b.IsSleeping = false;
        b.IsMinedBigChunk = false;
        MicroMeshRevision++;
        return true;
    }

    /// <summary>
    /// Reach-validated overload allowing the player to hand-collect a nearby detached big chunk into <see cref="MaterialBagOfHolding"/>.
    /// </summary>
    public bool TryCollectBigChunkToBag(
        int bodyId,
        Vector3 collectorPosition,
        float maxReachMeters,
        MaterialBagOfHolding materialBag,
        out MaterialId collectedMaterial,
        out int depositedUnits)
    {
        collectedMaterial = MaterialId.None;
        depositedUnits = 0;
        if ((uint)bodyId >= (uint)_bodyCount) return false;
        ref readonly StructuralBody b = ref _bodies[bodyId];
        if (!b.IsActive || b.IsStaticAnchor) return false;
        if (Vector3.DistanceSquared(collectorPosition, b.Position) > maxReachMeters * maxReachMeters) return false;
        return TryCollectBigChunkToBag(bodyId, materialBag, out collectedMaterial, out depositedUnits);
    }

    /// <summary>
    /// Pickaxe strike on a detached big rock/ore/gem chunk: shatters it into smaller collectible chunks
    /// (<see cref="EmitTerrainMicroDebris"/>) that the Collector Orb can vacuum. Zero steady-state GC.
    /// </summary>
    public bool TryStrikeBigChunkToShatter(
        int bodyId,
        Vector3 strikeImpulseVelocity,
        out int emittedSmallChunks,
        int smallChunkCount = 12)
    {
        emittedSmallChunks = 0;
        if ((uint)bodyId >= (uint)_bodyCount) return false;

        ref StructuralBody b = ref _bodies[bodyId];
        if (!b.IsActive || b.IsStaticAnchor || b.Material == MaterialId.None) return false;
        if (!b.IsMinedBigChunk && b.MicroVoxelCount < 13) return false;

        int count = Math.Clamp(smallChunkCount > 0 ? smallChunkCount : Math.Max(8, b.MicroVoxelCount / 16), 4, 32);
        Vector3 shatterPos = b.Position;
        MaterialId mat = b.Material;

        b.IsActive = false;
        b.IsSleeping = false;
        b.IsMinedBigChunk = false;
        MicroMeshRevision++;

        EmitTerrainMicroDebris(shatterPos, strikeImpulseVelocity, mat, count);
        emittedSmallChunks = count;
        return true;
    }

    /// <summary>
    /// Strikes the nearest detached big chunk within <paramref name="maxReachMeters"/> of <paramref name="strikeOrigin"/>
    /// to shatter it into orb-collectible small chunks. Zero steady-state GC.
    /// </summary>
    public bool TryStrikeNearestBigChunkToShatter(
        Vector3 strikeOrigin,
        float maxReachMeters,
        Vector3 strikeImpulseVelocity,
        out int struckBodyId,
        out int emittedSmallChunks,
        int smallChunkCount = 12)
    {
        struckBodyId = FindNearestBigChunk(strikeOrigin, maxReachMeters, out _, out _);
        if (struckBodyId < 0)
        {
            emittedSmallChunks = 0;
            return false;
        }
        return TryStrikeBigChunkToShatter(struckBodyId, strikeImpulseVelocity, out emittedSmallChunks, smallChunkCount);
    }

    private void EmitDebrisBurst(Vector3 origin, Vector3 baseVelocity, MaterialId material, int count)
    {
        EmitDebrisBurst(origin, baseVelocity, material, count, orientationOverride: null);
    }

    private void EmitDebrisBurst(Vector3 origin, Vector3 baseVelocity, MaterialId material, int count, Quaternion? orientationOverride)
    {
        MaterialFractureProfile profile = MaterialFractureProfile.FromMaterial(material);
        float solidDensity = MathF.Max(100.0f, MaterialRegistry.GetProperties(material).SolidDensity);
        Vector3 half = profile.BaseHalfExtents;
        float volumeM3 = half.X * half.Y * half.Z * 8.0f;
        float massKg = MathF.Max(0.15f, volumeM3 * solidDensity);
        float scaleMeters = MathF.Max(half.X, MathF.Max(half.Y, half.Z)) * 2.0f;

        for (int k = 0; k < count; k++)
        {
            int idx = AllocDebrisSlot();
            float angle = k * 2.39996f; // Golden-angle deterministic spread (0 RNG allocs)
            float radial = 1.2f + (k % 5) * 0.65f;
            Quaternion ori = orientationOverride ?? Quaternion.Normalize(
                Quaternion.CreateFromYawPitchRoll(angle, (k % 3 - 1) * 0.35f, (k % 4 - 1.5f) * 0.25f));

            _debris[idx] = new MicroDebrisParticle
            {
                Position = origin + new Vector3(MathF.Cos(angle) * 0.25f, (k % 3) * 0.15f, MathF.Sin(angle) * 0.25f),
                Velocity = baseVelocity + new Vector3(MathF.Cos(angle) * radial, 1.5f + (k % 4) * 0.75f, MathF.Sin(angle) * radial),
                AngularVelocity = new Vector3(3.0f, 5.0f, -2.5f),
                HalfExtents = half,
                Orientation = ori,
                Material = material,
                ShapeKind = profile.ShapeKind,
                ScaleMeters = scaleMeters,
                MassKg = massKg,
                CompressionStrain01 = 0.0f,
                AgeSeconds = 0.0f,
                SleepTicks = 0,
                IsActive = true,
                IsSleeping = false,
                WasInFluid = false
            };
        }
    }

    public bool TryGetActiveDebris(int index, out Vector3 position, out MaterialId material)
    {
        if ((uint)index < (uint)_debris.Length &&
            _debris[index].IsActive &&
            !_debris[index].IsOversizedBigChunk &&
            _debris[index].ScaleMeters < 0.48f)
        {
            position = _debris[index].Position;
            material = _debris[index].Material;
            return true;
        }
        position = Vector3.Zero;
        material = MaterialId.None;
        return false;
    }

    public int FindNearestCollectibleDebris(
        Vector3 origin,
        float maxRadiusM,
        out Vector3 debrisPos,
        out MaterialId material)
    {
        float bestDistSq = maxRadiusM * maxRadiusM;
        int bestIdx = -1;
        debrisPos = Vector3.Zero;
        material = MaterialId.None;

        for (int i = 0; i < _debris.Length; i++)
        {
            ref readonly MicroDebrisParticle p = ref _debris[i];
            if (!p.IsActive || p.IsOversizedBigChunk || p.ScaleMeters >= 0.48f) continue;
            if (p.Material == MaterialId.None || p.Material == MaterialId.LiquidWater || p.Material == MaterialId.LiquidMagma) continue;

            float dSq = Vector3.DistanceSquared(origin, p.Position);
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
                debrisPos = p.Position;
                material = p.Material;
            }
        }

        return bestIdx;
    }

    public bool TryConsumeDebris(int index, out MaterialId material, out Vector3 position)
    {
        if ((uint)index >= (uint)_debris.Length || !_debris[index].IsActive)
        {
            material = MaterialId.None;
            position = Vector3.Zero;
            return false;
        }

        ref MicroDebrisParticle p = ref _debris[index];
        material = p.Material;
        position = p.Position;
        if (p.IsSleeping && SleepingDebrisCount > 0) SleepingDebrisCount--;
        if (ActiveDebrisCount > 0) ActiveDebrisCount--;
        p.IsActive = false;
        p.IsSleeping = false;
        return true;
    }
}
