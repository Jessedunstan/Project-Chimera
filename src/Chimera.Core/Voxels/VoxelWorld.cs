using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structures;
using Chimera.Core.WorldGen.MacroGeometry;

namespace Chimera.Core.Voxels;

/// <summary>
/// Sparse, unbounded voxel world composed of 16x16x16 <see cref="VoxelChunk"/>s keyed by <see cref="ChunkCoord"/>.
/// All public voxel accessors take WORLD coordinates; negative coordinates use floor division
/// (e.g. world x = -1 maps to chunk -1, local 15).
/// </summary>
/// <remarks>
/// <para>
/// Dirty tracking: any voxel edit marks its owning chunk dirty. If the edited voxel lies on a chunk border
/// (local 0 or 15 on any axis) the corresponding existing face-neighbor chunk(s) are also marked dirty, because
/// their boundary faces are culled against the edited voxel.
/// </para>
/// <para>
/// Mesh ownership (see <see cref="RemeshDirty"/>): a FRESH <see cref="ChunkMeshData"/> is allocated for every
/// remeshed chunk. Once appended to the output list the world never touches that instance again, so it is safe to
/// hand it to the presentation layer through a <c>DoubleBufferedSnapshot&lt;T&gt;</c> and treat it as immutable.
/// The allocation happens only on edit / generation events (not per tick), so steady-state simulation loops stay
/// allocation-free.
/// </para>
/// <para>Not thread-safe: mutate and remesh from the simulation thread only.</para>
/// </remarks>
public sealed class VoxelWorld : IVoxelVolume
{
    // Chunk dimensions are 16 on every axis -> shift by 4 / mask by 15 gives floor division for negatives.
    private const int ChunkShift = 4;
    private const int ChunkMask = VoxelChunk.SizeX - 1;
    private const int MaxLocal = VoxelChunk.SizeX - 1;

    private static readonly IComparer<ChunkCoord> DirtyOrderComparer = Comparer<ChunkCoord>.Create(CompareXZY);

    private readonly object _chunkSyncLock = new();
    private readonly Dictionary<ChunkCoord, VoxelChunk> _chunks = new();
    // Recycling: a chunk removed from the world can still be read by a main-thread reader that took its reference
    // just before (GetVoxel reads after the lock). It waits in the retire ring until the reader epoch is
    // ReaderEpochsBeforeReuse past its retirement; only then can a rent refill it for another coordinate.
    public const int MaxPooledChunks = 2048;        // buffer capacity: reusable chunk buffers kept (more go to the GC)
    public const int RetiredChunkCapacity = 2048;   // buffer capacity: removed chunks waiting for the readers
    public const long ReaderEpochsBeforeReuse = 2; // reader frames that must pass before a removed chunk is reused

    private readonly Stack<VoxelChunk> _chunkPool = new(MaxPooledChunks);
    private readonly VoxelChunk?[] _retiredChunks = new VoxelChunk?[RetiredChunkCapacity];
    private readonly long[] _retiredEpochs = new long[RetiredChunkCapacity];
    private int _retiredHead, _retiredCount;
    private long _readerEpoch;
    private long _voxelMutationEpoch;
    private long _droppedRetiredChunkCount, _droppedPooledChunkCount;
    private readonly List<ChunkCoord> _dirtyScratch = new();
    private readonly ChunkNeighborhood _remeshNeighborhood = new();
    private readonly List<VoxelChunk> _parallelChunks = new();
    private readonly List<ChunkNeighborhood> _parallelNeighborhoods = new();
    private readonly List<ChunkMeshData> _parallelMeshes = new();
    [ThreadStatic] private static VoxelWorld? t_structureStampWorld; // per thread: the world of the open BeginStructureStamp scope

    /// <summary>
    /// True for a world whose chunks a streamer loads and unloads (the game world). Then a chunk that is not in the world
    /// is unknown ground, not air: a body there waits (<see cref="Chimera.Core.Physics.BodyChunkResidency"/>). False (the
    /// default): a missing chunk is air, as in a test world that holds only the chunks it wrote.
    /// </summary>
    public bool StreamsChunks { get; init; }

    /// <summary>
    /// Authoritative Copy-on-Write 8x8x8 (12.5cm) micro-voxel brick pool for damaged terrain and carved blocks.
    /// Shared between Core mining/collision and Godot presentation with 0-byte steady-state GC.
    /// </summary>
    public CopyOnWriteMicroBrickPool MicroBricks { get; } = new();

    /// <summary>
    /// Optional continuous geological stratigraphy generator used by <see cref="SmoothVoxelSdfEvaluator"/>
    /// when initializing <see cref="MicroVoxelBrick8x8x8"/> sub-voxel occupancy on terrain fracture.
    /// </summary>
    public GeologicalStratigraphyGenerator? Stratigraphy { get; set; }

    /// <summary>Number of chunks currently resident in the world.</summary>
    public int ChunkCount
    {
        get { lock (_chunkSyncLock) return _chunks.Count; }
    }

    /// <summary>Number of recyclable chunks stored in the memory pool for zero-allocation streaming.</summary>
    public int PooledChunkCount
    {
        get { lock (_chunkSyncLock) return _chunkPool.Count; }
    }

    /// <summary>Chunks removed from the world that wait for the readers before they can be reused.</summary>
    public int RetiredChunkCount
    {
        get { lock (_chunkSyncLock) return _retiredCount; }
    }

    /// <summary>Removed chunks given to the garbage collector because the retire ring was full.</summary>
    public long DroppedRetiredChunkCount
    {
        get { lock (_chunkSyncLock) return _droppedRetiredChunkCount; }
    }

    /// <summary>Reusable chunk buffers given to the garbage collector because the pool was full.</summary>
    public long DroppedPooledChunkCount
    {
        get { lock (_chunkSyncLock) return _droppedPooledChunkCount; }
    }

    /// <summary>The reader epoch (frames of the reader thread since start).</summary>
    public long ReaderEpoch
    {
        get { lock (_chunkSyncLock) return _readerEpoch; }
    }

    /// <summary>
    /// Monotonically incremented whenever a voxel in this world is mutated (via <see cref="SetVoxel"/>,
    /// micro-brick carving, or chunk generation/unload). Lock-free readable for Presentation ground-revalidation.
    /// </summary>
    public ulong VoxelMutationEpoch => unchecked((ulong)Interlocked.Read(ref _voxelMutationEpoch));

    /// <summary>
    /// The reader thread (the main thread), once each frame, when it holds no chunk reference: advances the reader epoch
    /// and moves the retired chunks that no reader can still hold into the recycling pool. Without a caller nothing is
    /// recycled (new chunks are allocated), which is safe. Allocates 0 bytes.
    /// </summary>
    public void AdvanceReaderEpoch()
    {
        lock (_chunkSyncLock)
        {
            _readerEpoch++;
            while (_retiredCount > 0 && _readerEpoch - _retiredEpochs[_retiredHead] >= ReaderEpochsBeforeReuse)
            {
                VoxelChunk chunk = _retiredChunks[_retiredHead]!;
                _retiredChunks[_retiredHead] = null;
                _retiredHead = (_retiredHead + 1) % RetiredChunkCapacity;
                _retiredCount--;
                PushPooledLocked(chunk);
            }
        }
    }

    // A chunk that was in the world: a reader may still hold it, so it waits in the retire ring. Caller holds the lock.
    private void RetireChunkLocked(VoxelChunk chunk)
    {
        if (_retiredCount == RetiredChunkCapacity)
        {
            _droppedRetiredChunkCount++; // never reused: the garbage collector frees it after the last reader
            return;
        }
        int index = (_retiredHead + _retiredCount) % RetiredChunkCapacity;
        _retiredChunks[index] = chunk;
        _retiredEpochs[index] = _readerEpoch;
        _retiredCount++;
    }

    // A chunk that no reader can hold. A rent resets it. Caller holds the lock.
    private void PushPooledLocked(VoxelChunk chunk)
    {
        if (_chunkPool.Count >= MaxPooledChunks)
        {
            _droppedPooledChunkCount++;
            return;
        }
        _chunkPool.Push(chunk);
    }

    /// <summary>Read-only view of the resident chunks (iteration order is NOT deterministic; sort if needed).</summary>
    public IReadOnlyDictionary<ChunkCoord, VoxelChunk> Chunks => _chunks;

    /// <summary>Converts a world voxel coordinate to its owning chunk coordinate and local (0..15) coordinates.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ChunkCoord WorldToChunk(int worldX, int worldY, int worldZ, out int localX, out int localY, out int localZ)
    {
        localX = worldX & ChunkMask;
        localY = worldY & ChunkMask;
        localZ = worldZ & ChunkMask;
        return new ChunkCoord(worldX >> ChunkShift, worldY >> ChunkShift, worldZ >> ChunkShift);
    }

    /// <summary>Returns the voxel at WORLD coordinates; Air for unloaded chunks.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel GetVoxel(int x, int y, int z)
    {
        ChunkCoord coord = WorldToChunk(x, y, z, out int lx, out int ly, out int lz);
        VoxelChunk? chunk;
        lock (_chunkSyncLock)
        {
            _chunks.TryGetValue(coord, out chunk);
        }
        return chunk != null ? chunk.GetVoxel(lx, ly, lz) : Voxel.Air;
    }

    /// <summary>
    /// Copies a contiguous world-space box [minX..minX+sizeX-1] x [minY..minY+sizeY-1] x [minZ..minZ+sizeZ-1]
    /// into <paramref name="dest"/> (indexed as <c>dx + sizeX * (dy + sizeY * dz)</c>) under a single chunk lock.
    /// Outputs <paramref name="hasNaturalNonAir"/> when any copied voxel is non-air and non-architectural.
    /// Zero heap allocations.
    /// </summary>
    public void CopyVoxelRegion(
        int minX, int minY, int minZ,
        int sizeX, int sizeY, int sizeZ,
        Span<Voxel> dest,
        out bool hasNaturalNonAir)
    {
        int total = sizeX * sizeY * sizeZ;
        if (total <= 0)
        {
            hasNaturalNonAir = false;
            return;
        }

        dest = dest.Slice(0, total);
        hasNaturalNonAir = false;

        int cMinX = minX >> ChunkShift;
        int cMaxX = (minX + sizeX - 1) >> ChunkShift;
        int cMinY = minY >> ChunkShift;
        int cMaxY = (minY + sizeY - 1) >> ChunkShift;
        int cMinZ = minZ >> ChunkShift;
        int cMaxZ = (minZ + sizeZ - 1) >> ChunkShift;

        lock (_chunkSyncLock)
        {
            if (cMinX == cMaxX && cMinY == cMaxY && cMinZ == cMaxZ)
            {
                if (!_chunks.TryGetValue(new ChunkCoord(cMinX, cMinY, cMinZ), out VoxelChunk? chunk) || chunk.IsEmpty)
                {
                    dest.Fill(Voxel.Air);
                    return;
                }

                ReadOnlySpan<Voxel> src = chunk.AsSpan();
                int lx0 = minX & ChunkMask;
                int ly0 = minY & ChunkMask;
                int lz0 = minZ & ChunkMask;

                for (int dz = 0; dz < sizeZ; dz++)
                {
                    int lz = lz0 + dz;
                    int dstZBase = dz * sizeY * sizeX;
                    for (int dy = 0; dy < sizeY; dy++)
                    {
                        int srcIdx = VoxelChunk.GetIndex(lx0, ly0 + dy, lz);
                        int dstIdx = dstZBase + (dy * sizeX);
                        src.Slice(srcIdx, sizeX).CopyTo(dest.Slice(dstIdx, sizeX));
                    }
                }
            }
            else
            {
                dest.Fill(Voxel.Air);
                for (int cz = cMinZ; cz <= cMaxZ; cz++)
                {
                    int chunkWorldZ = cz << ChunkShift;
                    int wzStart = Math.Max(minZ, chunkWorldZ);
                    int wzEnd = Math.Min(minZ + sizeZ - 1, chunkWorldZ + MaxLocal);

                    for (int cy = cMinY; cy <= cMaxY; cy++)
                    {
                        int chunkWorldY = cy << ChunkShift;
                        int wyStart = Math.Max(minY, chunkWorldY);
                        int wyEnd = Math.Min(minY + sizeY - 1, chunkWorldY + MaxLocal);

                        for (int cx = cMinX; cx <= cMaxX; cx++)
                        {
                            if (!_chunks.TryGetValue(new ChunkCoord(cx, cy, cz), out VoxelChunk? chunk) || chunk.IsEmpty)
                            {
                                continue;
                            }

                            int chunkWorldX = cx << ChunkShift;
                            int wxStart = Math.Max(minX, chunkWorldX);
                            int wxEnd = Math.Min(minX + sizeX - 1, chunkWorldX + MaxLocal);
                            int runX = wxEnd - wxStart + 1;
                            int lxStart = wxStart - chunkWorldX;
                            int dxStart = wxStart - minX;

                            ReadOnlySpan<Voxel> src = chunk.AsSpan();
                            for (int wz = wzStart; wz <= wzEnd; wz++)
                            {
                                int lz = wz - chunkWorldZ;
                                int dz = wz - minZ;
                                for (int wy = wyStart; wy <= wyEnd; wy++)
                                {
                                    int ly = wy - chunkWorldY;
                                    int dy = wy - minY;
                                    int srcIdx = VoxelChunk.GetIndex(lxStart, ly, lz);
                                    int dstIdx = dxStart + sizeX * (dy + sizeY * dz);
                                    src.Slice(srcIdx, runX).CopyTo(dest.Slice(dstIdx, runX));
                                }
                            }
                        }
                    }
                }
            }
        }

        for (int i = 0; i < total; i++)
        {
            ref readonly Voxel v = ref dest[i];
            if (!v.IsAir && !GreedyVoxelMesher.IsArchitecturalVoxel(in v))
            {
                hasNaturalNonAir = true;
                break;
            }
        }
    }

    /// <summary>
    /// Checks whether the voxel column directly above (wx, wy, wz) contains a solid voxel within maxScanDistance blocks.
    /// Returns true if shielded by an overhead cave roof, canopy, or engineered shelter ceiling; false if open to sky.
    /// Zero heap allocations.
    /// </summary>
    public bool IsUnderSolidRoof(int wx, int wy, int wz, int maxScanDistance = 32)
    {
        for (int dy = 1; dy <= maxScanDistance; dy++)
        {
            if (GetVoxel(wx, wy + dy, wz).IsSolid)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Writes a voxel at WORLD coordinates. Creates the owning chunk on demand (except when writing Air into an
    /// unloaded chunk, which is a no-op). Returns true if the stored voxel actually changed.
    /// </summary>
    public bool SetVoxel(int worldX, int worldY, int worldZ, in Voxel voxel)
    {
        ChunkCoord coord = WorldToChunk(worldX, worldY, worldZ, out int lx, out int ly, out int lz);

        VoxelChunk? chunk;
        lock (_chunkSyncLock)
        {
            if (!_chunks.TryGetValue(coord, out chunk))
            {
                if (voxel.IsAir)
                {
                    return false; // Unloaded space is already Air.
                }

                chunk = GetOrCreateChunk(coord);
                // A write into a chunk that is not loaded creates a chunk without its terrain (a stamp, or in a streamed world
                // any write: the streamer unloaded it). Its own generation (InsertGeneratedChunk) keeps the written voxels.
                if (StreamsChunks || ReferenceEquals(t_structureStampWorld, this)) chunk.IsAwaitingTerrain = true;
            }
        }

        if (!chunk.SetVoxel(lx, ly, lz, voxel))
        {
            return false;
        }

        if (voxel.IsAir)
        {
            MicroBricks.RemoveBrick(worldX, worldY, worldZ);
        }

        // VoxelChunk.SetVoxel already marked the owner dirty; now dirty border neighbors
        // within the 2-voxel Dual Contouring 7-tap & seam-bridging radius.
        int minDx = lx <= 2 ? -1 : 0;
        int maxDx = lx >= MaxLocal - 1 ? 1 : 0;
        int minDy = ly <= 2 ? -1 : 0;
        int maxDy = ly >= MaxLocal - 1 ? 1 : 0;
        int minDz = lz <= 2 ? -1 : 0;
        int maxDz = lz >= MaxLocal - 1 ? 1 : 0;

        for (int dz = minDz; dz <= maxDz; dz++)
        {
            for (int dy = minDy; dy <= maxDy; dy++)
            {
                for (int dx = minDx; dx <= maxDx; dx++)
                {
                    if (dx == 0 && dy == 0 && dz == 0) continue;
                    MarkDirtyIfPresent(coord.Step(dx, dy, dz));
                }
            }
        }

        Interlocked.Increment(ref _voxelMutationEpoch);
        return true;
    }

    /// <summary>Mines (removes) the non-air voxel at WORLD coordinates, replacing it with Air.</summary>
    /// <param name="minedMaterial">Material that was removed, or <see cref="MaterialId.None"/> on failure.</param>
    /// <returns>True if a non-air voxel was removed.</returns>
    public bool MineVoxel(int worldX, int worldY, int worldZ, out MaterialId minedMaterial)
    {
        Voxel current = GetVoxel(worldX, worldY, worldZ);
        if (current.IsAir)
        {
            minedMaterial = MaterialId.None;
            return false;
        }

        minedMaterial = current.Material;
        return SetVoxel(worldX, worldY, worldZ, Voxel.Air);
    }

    /// <summary>
    /// Attempts to excavate a solid voxel at WORLD coordinates using continuous striker geometry.
    /// Evaluates shear stress: tau = (momentum * sharpness) / (area * dt) via UniversalKineticStrikerEngine.
    /// Incorporates acoustic impedance contact duration, residual micro-fissure strain accumulation in Voxel.CustomData,
    /// and Newton's third law work-hardening wear.
    /// Returns true if the block was successfully fractured and removed.
    /// </summary>
    public bool MineVoxelWithStriker(
        int worldX,
        int worldY,
        int worldZ,
        in StrikerGeometry striker,
        out MaterialId minedMaterial,
        out VoxelExcavationOutcome outcome,
        float priorAccumulatedDamage = 0.0f,
        float shearThresholdModifier = 1.0f,
        float macroWorkScale = 1.0f)
    {
        return MineVoxelWithStrikerCore(
            worldX, worldY, worldZ,
            in striker,
            carveBrick: false,
            localHitMeters: default,
            strikeDirection: default,
            carveRadiusMeters: 0.0f,
            outDetachedIslands: Span<MicroVoxelBrick8x8x8>.Empty,
            out minedMaterial,
            out outcome,
            out _,
            out _,
            priorAccumulatedDamage,
            shearThresholdModifier,
            macroWorkScale);
    }

    private bool MineVoxelWithStrikerCore(
        int worldX,
        int worldY,
        int worldZ,
        in StrikerGeometry striker,
        bool carveBrick,
        System.Numerics.Vector3 localHitMeters,
        System.Numerics.Vector3 strikeDirection,
        float carveRadiusMeters,
        Span<MicroVoxelBrick8x8x8> outDetachedIslands,
        out MaterialId minedMaterial,
        out VoxelExcavationOutcome outcome,
        out int carvedMicroVoxels,
        out int detachedIslandCount,
        float priorAccumulatedDamage,
        float shearThresholdModifier,
        float macroWorkScale)
    {
        carvedMicroVoxels = 0;
        detachedIslandCount = 0;

        Voxel current = GetVoxel(worldX, worldY, worldZ);
        if (current.IsAir)
        {
            MicroBricks.RemoveBrick(worldX, worldY, worldZ);
            minedMaterial = MaterialId.None;
            outcome = default;
            return false;
        }

        minedMaterial = current.Material;
        var targetProps = MaterialRegistry.GetProperties(current.Material);

        // 1. Calculate acoustic impedance contact duration: dt = 2.0 * R_tip / sqrt(E_target / rho_target), clamped to [0.2ms..3.0ms]
        float dt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in striker, in targetProps);

        // 2. Read prior micro-fissure plastic strain from Voxel.CustomData (bits 0..5) if priorAccumulatedDamage is unspecified
        float effectivePriorDamage = priorAccumulatedDamage;
        if (effectivePriorDamage <= 0.0f && current.CustomData.StrainQuantum > 0)
        {
            float targetFracture = MathF.Max(1.0f, targetProps.ShearFracture * MathF.Max(0.1f, shearThresholdModifier)) * MathF.Max(1.0f, macroWorkScale);
            effectivePriorDamage = current.CustomData.StrainNormalized * targetFracture;
        }

        var targetTensor = targetProps.ToDfMaterialTensor();
        outcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(
            in striker,
            in targetTensor,
            effectivePriorDamage,
            shearThresholdModifier,
            dt,
            current.CustomData.MudSiltLevel,
            macroWorkScale
        );

        if (outcome.IsExcavated)
        {
            return SetVoxel(worldX, worldY, worldZ, Voxel.Air);
        }

        // Sub-fracture strike (tau_yield <= tau < tau_fracture): write residual micro-fissure strain into Voxel.CustomData (bits 0..5), preserving bits 6..7 mud silt
        if (outcome.StrikeType == DfStrikeResultType.PlasticDeformation)
        {
            byte residualStrain6Bit = outcome.ResidualStrain6Bit;
            Voxel updated = current;
            if (residualStrain6Bit > current.CustomData.StrainQuantum)
            {
                updated = updated.WithStrainQuantum(residualStrain6Bit);
            }

            // Kinetic mud dispersal: heavy sub-fracture blows (e.g. transferred momentum >= 0.5) disperse a layer of surface silt
            if (current.CustomData.MudSiltLevel > 0 && outcome.TransferredMomentum >= 0.5f)
            {
                byte dispersedSilt = (byte)Math.Max(0, current.CustomData.MudSiltLevel - 1);
                updated = updated.WithMudSiltLevel(dispersedSilt);
            }

            if (updated != current)
            {
                SetVoxel(worldX, worldY, worldZ, updated);
            }

            if (carveBrick)
            {
                MicroBricks.CarveAtWorldHit(
                    this,
                    worldX, worldY, worldZ,
                    localHitMeters,
                    strikeDirection,
                    carveRadiusMeters,
                    current.Material,
                    outDetachedIslands,
                    out carvedMicroVoxels,
                    out detachedIslandCount,
                    out bool brickEmptied);

                if (carvedMicroVoxels > 0)
                {
                    Interlocked.Increment(ref _voxelMutationEpoch);
                }

                if (brickEmptied)
                {
                    outcome = new VoxelExcavationOutcome(
                        isExcavated: true,
                        DfStrikeResultType.Shattered,
                        outcome.AppliedShearStressKpa,
                        outcome.EffectiveShearFractureKpa,
                        1.0f,
                        outcome.DamageDealt,
                        outcome.TransferredMomentum,
                        outcome.KineticEnergyJoules);
                    return true;
                }
            }
            else if (!MicroBricks.TryInitializeOrGetSdfBrick(this, Stratigraphy, worldX, worldY, worldZ, current.Material, out _))
            {
                // Initialized SDF brick had 0 occupied sub-voxels -> already cleared to Air and removed brick
                outcome = new VoxelExcavationOutcome(
                    isExcavated: true,
                    DfStrikeResultType.Shattered,
                    outcome.AppliedShearStressKpa,
                    outcome.EffectiveShearFractureKpa,
                    1.0f,
                    outcome.DamageDealt,
                    outcome.TransferredMomentum,
                    outcome.KineticEnergyJoules);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Evaluates voxel excavation, applies Newton's third law dulling, and on sub-fracture plastic deformation
    /// initializes any new <see cref="MicroVoxelBrick8x8x8"/> from <see cref="SmoothVoxelSdfEvaluator"/> and carves
    /// 12.5cm sub-voxels at <paramref name="localHitMeters"/>. Clears empty cells cleanly to <see cref="Voxel.Air"/>.
    /// Zero steady-state heap allocations.
    /// </summary>
    public bool MineVoxelWithStriker(
        int worldX,
        int worldY,
        int worldZ,
        in StrikerGeometry striker,
        System.Numerics.Vector3 localHitMeters,
        System.Numerics.Vector3 strikeDirection,
        float carveRadiusMeters,
        Span<MicroVoxelBrick8x8x8> outDetachedIslands,
        out MaterialId minedMaterial,
        out VoxelExcavationOutcome outcome,
        out StrikerGeometry resultingStriker,
        out int carvedMicroVoxels,
        out int detachedIslandCount,
        float priorAccumulatedDamage = 0.0f,
        float shearThresholdModifier = 1.0f,
        float dullingCoefficient = UniversalKineticStrikerEngine.DefaultDullingCoefficient,
        float macroWorkScale = 1.0f)
    {
        bool mined = MineVoxelWithStrikerCore(
            worldX, worldY, worldZ,
            in striker,
            carveBrick: true,
            localHitMeters,
            strikeDirection,
            carveRadiusMeters,
            outDetachedIslands,
            out minedMaterial,
            out outcome,
            out carvedMicroVoxels,
            out detachedIslandCount,
            priorAccumulatedDamage,
            shearThresholdModifier,
            macroWorkScale);

        if (minedMaterial != MaterialId.None)
        {
            var targetProps = MaterialRegistry.GetProperties(minedMaterial);
            resultingStriker = UniversalKineticStrikerEngine.ApplyNewtonThirdLawDulling(
                in striker,
                in targetProps,
                outcome.TransferredMomentum,
                dullingCoefficient
            );
        }
        else
        {
            resultingStriker = striker;
        }

        return mined;
    }

    /// <summary>
    /// Overload evaluating voxel excavation and applying Newton's third law to the striker geometry:
    /// striking rock with hardness exceeding striker material hardness dulls SharpnessRatio proportionally
    /// to transferred impulse.
    /// </summary>
    public bool MineVoxelWithStriker(
        int worldX,
        int worldY,
        int worldZ,
        in StrikerGeometry striker,
        out MaterialId minedMaterial,
        out VoxelExcavationOutcome outcome,
        out StrikerGeometry resultingStriker,
        float priorAccumulatedDamage = 0.0f,
        float shearThresholdModifier = 1.0f,
        float dullingCoefficient = UniversalKineticStrikerEngine.DefaultDullingCoefficient,
        float macroWorkScale = 1.0f)
    {
        bool mined = MineVoxelWithStriker(
            worldX,
            worldY,
            worldZ,
            in striker,
            out minedMaterial,
            out outcome,
            priorAccumulatedDamage,
            shearThresholdModifier,
            macroWorkScale
        );

        if (minedMaterial != MaterialId.None)
        {
            var targetProps = MaterialRegistry.GetProperties(minedMaterial);
            resultingStriker = UniversalKineticStrikerEngine.ApplyNewtonThirdLawDulling(
                in striker,
                in targetProps,
                outcome.TransferredMomentum,
                dullingCoefficient
            );
        }
        else
        {
            resultingStriker = striker;
        }

        return mined;
    }

    /// <summary>
    /// Impacts a solid voxel at world coordinates with a high-kinetic projectile or falling boulder:
    /// Evaluates shear stress via UniversalKineticStrikerEngine.
    /// If tau >= ShearFracture, the voxel fractures into Air and generates secondary unmanaged shrapnel
    /// fragments carrying remaining kinetic energy along the surface reflection normal.
    /// Returns true if the voxel was fractured and excavated. Zero heap allocations.
    /// </summary>
    public bool ImpactVoxelWithHighKineticProjectile(
        int worldX,
        int worldY,
        int worldZ,
        in StrikerGeometry striker,
        in System.Numerics.Vector3 impactNormal,
        Span<ShrapnelFragment> outShrapnel,
        out MaterialId minedMaterial,
        out VoxelExcavationOutcome outcome,
        out int shrapnelCount,
        float priorAccumulatedDamage = 0.0f,
        float shearThresholdModifier = 1.0f,
        float macroWorkScale = 1.0f)
    {
        Voxel current = GetVoxel(worldX, worldY, worldZ);
        if (current.IsAir)
        {
            minedMaterial = MaterialId.None;
            outcome = default;
            shrapnelCount = 0;
            return false;
        }

        minedMaterial = current.Material;
        var targetProps = MaterialRegistry.GetProperties(current.Material);
        var rockTensor = targetProps.ToDfMaterialTensor();
        var impactPos = new System.Numerics.Vector3(worldX + 0.5f, worldY + 0.5f, worldZ + 0.5f);

        outcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(
            in striker,
            in rockTensor,
            priorAccumulatedDamage,
            shearThresholdModifier
        );

        shrapnelCount = 0;
        if (outcome.StrikeType == DfStrikeResultType.Shattered && outcome.IsExcavated)
        {
            SetVoxel(worldX, worldY, worldZ, Voxel.Air);

            shrapnelCount = UniversalKineticStrikerEngine.GenerateRockShatterShrapnel(
                in striker,
                in rockTensor,
                impactPos,
                impactNormal,
                outShrapnel,
                sourceMaterialCode: (ushort)current.Material
            );

            return true;
        }

        return false;
    }

    /// <summary>
    /// A world generation structure can take this cell: air, or water (generated sea and lake water, so a shipwreck or a
    /// tree on the sea floor is the same whether its chunk loads before or after the water).
    /// </summary>
    private static bool IsOpenForStructure(Voxel voxel) => voxel.IsAir || (voxel.IsFluid && voxel.Material == MaterialId.LiquidWater);

    /// <summary>Places a solid or fluid voxel of <paramref name="material"/> at WORLD coordinates, only if the cell is Air or water.</summary>
    /// <returns>True if the voxel was placed.</returns>
    public bool PlaceVoxel(int worldX, int worldY, int worldZ, MaterialId material, bool isArchitectural = true)
    {
        if (material == MaterialId.None)
        {
            return false;
        }

        if (!IsOpenForStructure(GetVoxel(worldX, worldY, worldZ)))
        {
            return false;
        }

        Voxel voxel;
        if (material == MaterialId.LiquidWater || material == MaterialId.LiquidMagma)
        {
            voxel = Voxel.CreateFluid(material);
        }
        else if (isArchitectural && IsArchitecturalPlacementMaterial(material))
        {
            voxel = Voxel.CreateArchitectural(material);
        }
        else
        {
            voxel = Voxel.CreateSolid(material);
        }

        return SetVoxel(worldX, worldY, worldZ, voxel);
    }

    /// <summary>
    /// Places a solid voxel at WORLD coordinates, replacing Air or displacing permeable fluid (<see cref="Voxel.IsFluid"/>)
    /// so players can seal subterranean water/magma breaches. Rejects placement if the target cell is already solid
    /// or if <paramref name="material"/> is non-solid.
    /// A placement by the player or a builder passes <paramref name="playerBuilt"/> = true, so the voxel gets
    /// <see cref="VoxelFlags.PlayerBuilt"/> for every material (also soil and flora, which are not architectural).
    /// World generation and structure stamps keep the default (no mark).
    /// </summary>
    public bool PlaceOrSealVoxel(int worldX, int worldY, int worldZ, MaterialId material, out bool displacedFluid, bool isArchitectural = true, bool playerBuilt = false)
    {
        displacedFluid = false;
        if (material == MaterialId.None || material == MaterialId.LiquidWater || material == MaterialId.LiquidMagma)
        {
            return false;
        }

        Voxel current = GetVoxel(worldX, worldY, worldZ);
        if (current.IsSolid)
        {
            return false;
        }

        displacedFluid = current.IsFluid;
        Voxel voxel = isArchitectural && IsArchitecturalPlacementMaterial(material)
            ? Voxel.CreateArchitectural(material)
            : Voxel.CreateSolid(material);
        if (playerBuilt) voxel = voxel.WithPlayerBuilt();
        return SetVoxel(worldX, worldY, worldZ, voxel);
    }

    private static bool IsArchitecturalPlacementMaterial(MaterialId material)
    {
        return material != MaterialId.FloraLeaves &&
               material != MaterialId.FloraNeedleLeaves &&
               material != MaterialId.FloraVine &&
               material != MaterialId.FloraPlumpHelmet &&
               material != MaterialId.FloraCaveWheat &&
               material != MaterialId.FloraSporeCap &&
               material != MaterialId.FloraBioluminescentFungus &&
               material != MaterialId.SoilLoam &&
               material != MaterialId.SoilSand &&
               material != MaterialId.SoilClay &&
               material != MaterialId.SoilSilt &&
               material != MaterialId.SoilPeat &&
               material != MaterialId.SoilHumus;
    }

    /// <summary>
    /// Calculates theoretical hydrostatic head pressure in kPa for a vertical column of fluid:
    /// P = (rho * g * DeltaH) / 1000. Zero heap allocations.
    /// </summary>
    public static float CalculateHydrostaticHeadPressureKPa(float headHeightMeters, float fluidDensityKgM3 = 1000.0f, float gravityMs2 = 9.81f)
    {
        return (fluidDensityKgM3 * gravityMs2 * MathF.Max(0f, headHeightMeters)) / 1000.0f;
    }

    /// <summary>
    /// Evaluates whether a solid containment block at (<paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/>)
    /// fractures and bursts under external lateral hydrostatic head pressure (<paramref name="hydrostaticPressureKPa"/>).
    /// If pressure exceeds the material's shear yield strength, the wall breaches and transitions to Air.
    /// Returns true if a catastrophic dam blowout occurred. Zero heap allocations.
    /// </summary>
    public bool EvaluateHydrostaticBreach(
        int worldX,
        int worldY,
        int worldZ,
        float hydrostaticPressureKPa,
        out MaterialId breachedMaterial,
        out float materialShearYieldKPa)
    {
        breachedMaterial = MaterialId.None;
        materialShearYieldKPa = 0f;

        Voxel voxel = GetVoxel(worldX, worldY, worldZ);
        if (!voxel.IsSolid)
        {
            return false;
        }

        var props = MaterialRegistry.GetProperties(voxel.Material);
        materialShearYieldKPa = props.ShearYield;

        // If shear yield is defined and hydrostatic pressure exceeds it -> Blowout!
        if (materialShearYieldKPa > 0f && hydrostaticPressureKPa > materialShearYieldKPa)
        {
            breachedMaterial = voxel.Material;
            // Catastrophic blowout: excavate the solid retaining block
            SetVoxel(worldX, worldY, worldZ, Voxel.Air);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Starts a structure or flora stamp (a giant redwood, a surface tree) that can write into chunks whose terrain is
    /// not generated yet. Until the returned scope is disposed, a chunk that a write of this thread creates gets
    /// <see cref="VoxelChunk.IsAwaitingTerrain"/>; its own generation (<see cref="InsertGeneratedChunk"/>) replaces it.
    /// Use: <c>using (world.BeginStructureStamp()) { ... }</c>. Zero heap allocation. The scope belongs to the thread
    /// (a thread-static field), so stamps on other threads at the same time do not change it.
    /// </summary>
    public StructureStampScope BeginStructureStamp()
    {
        VoxelWorld? previous = t_structureStampWorld;
        t_structureStampWorld = this;
        return new StructureStampScope(this, previous);
    }

    /// <summary>The scope of <see cref="BeginStructureStamp"/>. Dispose it when the stamp is done.</summary>
    public readonly struct StructureStampScope : IDisposable
    {
        private readonly VoxelWorld _world;
        private readonly VoxelWorld? _previous;

        internal StructureStampScope(VoxelWorld world, VoxelWorld? previous)
        {
            _world = world;
            _previous = previous;
        }

        public void Dispose()
        {
            if (_world != null) t_structureStampWorld = _previous;
        }
    }

    /// <summary>Returns the chunk at <paramref name="coord"/>, creating or reusing a pooled chunk if absent.</summary>
    public VoxelChunk GetOrCreateChunk(ChunkCoord coord)
    {
        lock (_chunkSyncLock)
        {
            if (!_chunks.TryGetValue(coord, out VoxelChunk? chunk))
            {
                if (_chunkPool.Count > 0)
                {
                    chunk = _chunkPool.Pop();
                    chunk.Reset(coord);
                }
                else
                {
                    chunk = new VoxelChunk(coord);
                }
                _chunks.Add(coord, chunk);
            }

            return chunk;
        }
    }

    /// <summary>Tries to fetch a resident chunk without creating it.</summary>
    public bool TryGetChunk(ChunkCoord coord, [NotNullWhen(true)] out VoxelChunk? chunk)
    {
        lock (_chunkSyncLock)
        {
            return _chunks.TryGetValue(coord, out chunk);
        }
    }

    /// <summary>
    /// Unloads and removes a resident chunk from memory, returning it to the recycling pool and dirtying resident neighbors.
    /// Returns true if the chunk was present and removed.
    /// </summary>
    public bool UnloadChunk(ChunkCoord coord)
    {
        lock (_chunkSyncLock)
        {
            if (_chunks.Remove(coord, out VoxelChunk? removedChunk))
            {
                RetireChunkLocked(removedChunk); // not reset: a reader may still read it until the epoch passes

                // Dirty adjacent face-neighbors so their border faces are updated
                MarkDirtyIfPresent(coord.Step(-1, 0, 0));
                MarkDirtyIfPresent(coord.Step(1, 0, 0));
                MarkDirtyIfPresent(coord.Step(0, -1, 0));
                MarkDirtyIfPresent(coord.Step(0, 1, 0));
                MarkDirtyIfPresent(coord.Step(0, 0, -1));
                MarkDirtyIfPresent(coord.Step(0, 0, 1));
                Interlocked.Increment(ref _voxelMutationEpoch);
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Any thread: takes a chunk buffer from the recycling pool (or a new one) that is not in the world.
    /// Fill it with <see cref="PopulateChunkTerrain"/>, then give it to <see cref="InsertGeneratedChunk"/> or <see cref="ReturnDetachedChunk"/>.
    /// </summary>
    public VoxelChunk RentDetachedChunk(ChunkCoord coord)
    {
        lock (_chunkSyncLock)
        {
            if (_chunkPool.Count > 0)
            {
                var pooled = _chunkPool.Pop();
                pooled.Reset(coord);
                return pooled;
            }
        }
        return new VoxelChunk(coord);
    }

    /// <summary>Chunk buffers in the recycling pool.</summary>
    public int RecycledChunkCount
    {
        get
        {
            lock (_chunkSyncLock)
            {
                return _chunkPool.Count;
            }
        }
    }

    /// <summary>
    /// Any thread: gives a detached chunk buffer that was never in the world (a dropped generation request) straight back
    /// to the recycling pool. A chunk that was in the world goes through the retire ring instead.
    /// </summary>
    public void ReturnDetachedChunk(VoxelChunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        chunk.Reset(default);
        lock (_chunkSyncLock)
        {
            PushPooledLocked(chunk);
        }
    }

    /// <summary>
    /// Pure per-chunk terrain generation: stratigraphy, sky islands, caverns and river gorges for one detached chunk.
    /// It reads only immutable generators (the stratigraphy column cache is per thread), so any thread can run it.
    /// It does not touch the world: cross-chunk structures and dirty marks happen in <see cref="InsertGeneratedChunk"/>.
    /// </summary>
    public static void PopulateChunkTerrain(
        VoxelChunk chunk,
        GeologicalStratigraphyGenerator stratigraphy,
        DfCavernStratigraphyGenerator cavernGen,
        MacroGeometryVolumeGenerator? macroGen = null,
        HydrologicalDrainageGraph? drainageGraph = null,
        int graphOriginX = 0,
        int graphOriginZ = 0)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(stratigraphy);
        ArgumentNullException.ThrowIfNull(cavernGen);

        ChunkCoord coord = chunk.Coord;
        chunk.PopulateFromStratigraphy(stratigraphy);
        SkyArchipelagoGenerator.PopulateChunk(chunk, stratigraphy.WorldSeed);
        if (coord.Y <= 0)
        {
            CavernRegionCarver.CarveChunk(
                chunk,
                cavernGen,
                CavernRegionCarver.DefaultCavernDepthOffset,
                CavernRegionCarver.DefaultDeepCrustMaxWorldY);
        }

        // Apply Macro-Geometry River Gorge Incision if present
        if (macroGen != null && coord.Y >= -1 && coord.Y <= 4)
        {
            CarveRiverGorgeChunk(chunk, macroGen, drainageGraph, graphOriginX, graphOriginZ);
        }
    }

    /// <summary>
    /// Simulation worker only: puts a generated chunk into the world, then does the cross-chunk work in a fixed order.
    /// A structure (a giant redwood from the surface chunk) can write voxels into a chunk above it before that chunk is
    /// generated; the write creates the chunk. Those voxels stay where the generated chunk is air, so the tree crown does
    /// not depend on the load order. Then the surface slice places its structures and the 26 neighbours get dirty marks.
    /// </summary>
    public VoxelChunk InsertGeneratedChunk(VoxelChunk generated, GeologicalStratigraphyGenerator stratigraphy)
    {
        ArgumentNullException.ThrowIfNull(generated);
        ArgumentNullException.ThrowIfNull(stratigraphy);
        Stratigraphy ??= stratigraphy;
        ChunkCoord coord = generated.Coord;

        VoxelChunk? existing;
        lock (_chunkSyncLock)
        {
            _chunks.TryGetValue(coord, out existing);
            _chunks[coord] = generated;
        }

        if (existing != null && !ReferenceEquals(existing, generated))
        {
            for (int y = 0; y < VoxelChunk.SizeY; y++)
                for (int z = 0; z < VoxelChunk.SizeZ; z++)
                    for (int x = 0; x < VoxelChunk.SizeX; x++)
                    {
                        Voxel kept = existing.GetVoxel(x, y, z);
                        if (!kept.IsAir && IsOpenForStructure(generated.GetVoxel(x, y, z))) generated.SetVoxel(x, y, z, kept);
                    }
            lock (_chunkSyncLock) RetireChunkLocked(existing); // it was in the world: a reader may still hold it
        }

        // Procedural structure placement check on surface slice (a chunk that the stamp creates awaits its terrain)
        if (coord.Y == 0)
        {
            using (BeginStructureStamp())
            {
                ProceduralStructurePlacer.TryGenerateStructureAt(this, stratigraphy, stratigraphy.WorldSeed, coord.X, coord.Z);
            }
        }
        Chimera.Core.Macro.History.HistoricalRuinRegistry.ApplyToChunk(this, coord); // historical ruins: re-applied on every generation
        Chimera.Core.Macro.Economy.MerchantStoreRegistry.ApplyToChunk(this, coord); // merchant stores: the same path as the ruins

        // Dirty all 26 surrounding neighbors for watertight 3D Dual Contouring seams
        MarkAllNeighborsDirty(coord);
        Interlocked.Increment(ref _voxelMutationEpoch);

        return generated;
    }

    /// <summary>
    /// Inserts a detached pre-generated chunk into the world without running overworld structure placement
    /// or 26-neighbor dirty cascades. Optionally marks only the 6 face neighbors whose boundary crosses the isosurface.
    /// </summary>
    public VoxelChunk InsertGeneratedChunkRaw(VoxelChunk generated, bool markIsosurfaceFaceNeighborsDirty = true)
    {
        ArgumentNullException.ThrowIfNull(generated);
        ChunkCoord coord = generated.Coord;

        VoxelChunk? existing;
        lock (_chunkSyncLock)
        {
            _chunks.TryGetValue(coord, out existing);
            _chunks[coord] = generated;
        }

        if (existing != null && !ReferenceEquals(existing, generated))
        {
            for (int y = 0; y < VoxelChunk.SizeY; y++)
                for (int z = 0; z < VoxelChunk.SizeZ; z++)
                    for (int x = 0; x < VoxelChunk.SizeX; x++)
                    {
                        Voxel kept = existing.GetVoxel(x, y, z);
                        if (!kept.IsAir && IsOpenForStructure(generated.GetVoxel(x, y, z))) generated.SetVoxel(x, y, z, kept);
                    }
            lock (_chunkSyncLock) RetireChunkLocked(existing);
        }

        if (markIsosurfaceFaceNeighborsDirty)
        {
            MarkIsosurfaceFaceNeighborsDirty(generated);
        }

        Interlocked.Increment(ref _voxelMutationEpoch);
        return generated;
    }

    /// <summary>
    /// Marks only the 6 face-adjacent neighbors whose touching boundary crosses the solid/non-solid or fluid
    /// isosurface, avoiding 26-neighbor dirty cascades on deep underground or pure-cavity chunks.
    /// </summary>
    public void MarkIsosurfaceFaceNeighborsDirty(VoxelChunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ChunkCoord coord = chunk.Coord;

        CheckFaceNeighborIsosurface(chunk, coord, -1, 0, 0);
        CheckFaceNeighborIsosurface(chunk, coord, 1, 0, 0);
        CheckFaceNeighborIsosurface(chunk, coord, 0, -1, 0);
        CheckFaceNeighborIsosurface(chunk, coord, 0, 1, 0);
        CheckFaceNeighborIsosurface(chunk, coord, 0, 0, -1);
        CheckFaceNeighborIsosurface(chunk, coord, 0, 0, 1);
    }

    private void CheckFaceNeighborIsosurface(VoxelChunk chunk, ChunkCoord coord, int dx, int dy, int dz)
    {
        if (!TryGetChunk(coord.Step(dx, dy, dz), out VoxelChunk? neighbor))
        {
            return;
        }

        bool chunkHasSolid = false;
        bool chunkHasNonSolid = false;
        bool chunkHasFluid = false;
        bool nbHasSolid = false;
        bool nbHasNonSolid = false;

        if (dx != 0)
        {
            int c0 = dx < 0 ? 0 : VoxelChunk.SizeX - 2;
            int c1 = dx < 0 ? 1 : VoxelChunk.SizeX - 1;
            int nbX = dx < 0 ? VoxelChunk.SizeX - 1 : 0;
            for (int z = 0; z < VoxelChunk.SizeZ; z++)
            {
                for (int y = 0; y < VoxelChunk.SizeY; y++)
                {
                    Voxel v0 = chunk.GetVoxel(c0, y, z);
                    Voxel v1 = chunk.GetVoxel(c1, y, z);
                    if (v0.IsSolid || v1.IsSolid) chunkHasSolid = true;
                    if (!v0.IsSolid || !v1.IsSolid) chunkHasNonSolid = true;
                    if (v0.IsFluid || v1.IsFluid) chunkHasFluid = true;

                    Voxel nv = neighbor.GetVoxel(nbX, y, z);
                    if (nv.IsSolid) nbHasSolid = true;
                    else nbHasNonSolid = true;

                    if ((chunkHasSolid && chunkHasNonSolid) || (nbHasSolid && nbHasNonSolid) || (chunkHasSolid != nbHasSolid) || chunkHasFluid)
                    {
                        neighbor.IsDirty = true;
                        return;
                    }
                }
            }
        }
        else if (dy != 0)
        {
            int c0 = dy < 0 ? 0 : VoxelChunk.SizeY - 2;
            int c1 = dy < 0 ? 1 : VoxelChunk.SizeY - 1;
            int nbY = dy < 0 ? VoxelChunk.SizeY - 1 : 0;
            for (int z = 0; z < VoxelChunk.SizeZ; z++)
            {
                for (int x = 0; x < VoxelChunk.SizeX; x++)
                {
                    Voxel v0 = chunk.GetVoxel(x, c0, z);
                    Voxel v1 = chunk.GetVoxel(x, c1, z);
                    if (v0.IsSolid || v1.IsSolid) chunkHasSolid = true;
                    if (!v0.IsSolid || !v1.IsSolid) chunkHasNonSolid = true;
                    if (v0.IsFluid || v1.IsFluid) chunkHasFluid = true;

                    Voxel nv = neighbor.GetVoxel(x, nbY, z);
                    if (nv.IsSolid) nbHasSolid = true;
                    else nbHasNonSolid = true;

                    if ((chunkHasSolid && chunkHasNonSolid) || (nbHasSolid && nbHasNonSolid) || (chunkHasSolid != nbHasSolid) || chunkHasFluid)
                    {
                        neighbor.IsDirty = true;
                        return;
                    }
                }
            }
        }
        else
        {
            int c0 = dz < 0 ? 0 : VoxelChunk.SizeZ - 2;
            int c1 = dz < 0 ? 1 : VoxelChunk.SizeZ - 1;
            int nbZ = dz < 0 ? VoxelChunk.SizeZ - 1 : 0;
            for (int y = 0; y < VoxelChunk.SizeY; y++)
            {
                for (int x = 0; x < VoxelChunk.SizeX; x++)
                {
                    Voxel v0 = chunk.GetVoxel(x, y, c0);
                    Voxel v1 = chunk.GetVoxel(x, y, c1);
                    if (v0.IsSolid || v1.IsSolid) chunkHasSolid = true;
                    if (!v0.IsSolid || !v1.IsSolid) chunkHasNonSolid = true;
                    if (v0.IsFluid || v1.IsFluid) chunkHasFluid = true;

                    Voxel nv = neighbor.GetVoxel(x, y, nbZ);
                    if (nv.IsSolid) nbHasSolid = true;
                    else nbHasNonSolid = true;

                    if ((chunkHasSolid && chunkHasNonSolid) || (nbHasSolid && nbHasNonSolid) || (chunkHasSolid != nbHasSolid) || chunkHasFluid)
                    {
                        neighbor.IsDirty = true;
                        return;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Generates a single chunk at <paramref name="coord"/> combining surface stratigraphy, subterranean caverns, and procedural structures.
    /// </summary>
    public VoxelChunk GenerateSingleChunk(GeologicalStratigraphyGenerator stratigraphy, DfCavernStratigraphyGenerator cavernGen, ChunkCoord coord)
        => GenerateSingleChunk(stratigraphy, cavernGen, coord, macroGen: null, drainageGraph: null);

    /// <summary>
    /// Generates a single chunk at <paramref name="coord"/> combining surface stratigraphy, subterranean caverns,
    /// macro-geometry fluvial river incision, and procedural structures.
    /// </summary>
    public VoxelChunk GenerateSingleChunk(
        GeologicalStratigraphyGenerator stratigraphy,
        DfCavernStratigraphyGenerator cavernGen,
        ChunkCoord coord,
        MacroGeometryVolumeGenerator? macroGen,
        HydrologicalDrainageGraph? drainageGraph,
        int graphOriginX = 0,
        int graphOriginZ = 0)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        ArgumentNullException.ThrowIfNull(cavernGen);

        var chunk = RentDetachedChunk(coord);
        PopulateChunkTerrain(chunk, stratigraphy, cavernGen, macroGen, drainageGraph, graphOriginX, graphOriginZ);
        return InsertGeneratedChunk(chunk, stratigraphy);
    }

    private void MarkAllNeighborsDirty(ChunkCoord coord)
    {
        lock (_chunkSyncLock)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0 && dz == 0) continue;
                        if (_chunks.TryGetValue(coord.Step(dx, dy, dz), out VoxelChunk? neighbor))
                        {
                            neighbor.IsDirty = true;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Carves continuous smooth parabolic river gorges and places liquid water into the specified chunk
    /// based on the solved hydrological drainage graph.
    /// </summary>
    public static void CarveRiverGorgeChunk(
        VoxelChunk chunk,
        MacroGeometryVolumeGenerator macroGen,
        HydrologicalDrainageGraph? graph,
        int graphOriginX,
        int graphOriginZ)
    {
        int originX = chunk.Coord.X * VoxelChunk.SizeX;
        int originY = chunk.Coord.Y * VoxelChunk.SizeY;
        int originZ = chunk.Coord.Z * VoxelChunk.SizeZ;

        for (int y = 0; y < VoxelChunk.SizeY; y++)
        {
            int wy = originY + y;
            if (wy <= 1) continue; // Bedrock anchor foundation preserved

            for (int z = 0; z < VoxelChunk.SizeZ; z++)
            {
                int wz = originZ + z;
                for (int x = 0; x < VoxelChunk.SizeX; x++)
                {
                    int wx = originX + x;
                    Voxel generated = macroGen.GenerateVoxelAt(wx, wy, wz, graph, graphOriginX, graphOriginZ);
                    if (generated.Material != MaterialId.None)
                    {
                        Voxel current = chunk.GetVoxel(x, y, z);
                        if (current.IsSolid && !generated.IsSolid)
                        {
                            chunk.SetVoxel(x, y, z, generated);
                        }
                        else if (!current.IsSolid && generated.IsFluid)
                        {
                            chunk.SetVoxel(x, y, z, generated);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Populates every chunk in the inclusive box [<paramref name="minChunk"/>, <paramref name="maxChunk"/>] from the
    /// geological stratigraphy generator and evaluates procedural structures. Existing resident face-neighbors outside the box are marked dirty because
    /// their boundary faces may change. Returns the number of chunks generated.
    /// </summary>
    public int GenerateRegion(GeologicalStratigraphyGenerator stratigraphy, ChunkCoord minChunk, ChunkCoord maxChunk)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        Stratigraphy ??= stratigraphy;

        if (minChunk.X > maxChunk.X || minChunk.Y > maxChunk.Y || minChunk.Z > maxChunk.Z)
        {
            throw new ArgumentException("minChunk must be component-wise <= maxChunk.", nameof(minChunk));
        }

        int generated = 0;
        for (int cy = minChunk.Y; cy <= maxChunk.Y; cy++)
        {
            for (int cz = minChunk.Z; cz <= maxChunk.Z; cz++)
            {
                for (int cx = minChunk.X; cx <= maxChunk.X; cx++)
                {
                    var coord = new ChunkCoord(cx, cy, cz);
                    var chunk = GetOrCreateChunk(coord);
                    chunk.PopulateFromStratigraphy(stratigraphy);
                    SkyArchipelagoGenerator.PopulateChunk(chunk, stratigraphy.WorldSeed);
                    chunk.IsAwaitingTerrain = false; // its terrain is generated now
                    generated++;

                    if (cx == minChunk.X) MarkDirtyIfPresent(coord.Step(-1, 0, 0));
                    if (cx == maxChunk.X) MarkDirtyIfPresent(coord.Step(1, 0, 0));
                    if (cy == minChunk.Y) MarkDirtyIfPresent(coord.Step(0, -1, 0));
                    if (cy == maxChunk.Y) MarkDirtyIfPresent(coord.Step(0, 1, 0));
                    if (cz == minChunk.Z) MarkDirtyIfPresent(coord.Step(0, 0, -1));
                    if (cz == maxChunk.Z) MarkDirtyIfPresent(coord.Step(0, 0, 1));
                }
            }
        }

        // Generate procedural structures across the surface footprint
        for (int cx = minChunk.X; cx <= maxChunk.X; cx++)
        {
            for (int cz = minChunk.Z; cz <= maxChunk.Z; cz++)
            {
                using (BeginStructureStamp())
                {
                    ProceduralStructurePlacer.TryGenerateStructureAt(this, stratigraphy, stratigraphy.WorldSeed, cx, cz);
                }
            }
        }

        if (generated > 0)
        {
            Interlocked.Increment(ref _voxelMutationEpoch);
        }

        return generated;
    }

    /// <summary>
    /// Populates every chunk in the inclusive box [<paramref name="minChunk"/>, <paramref name="maxChunk"/>] from the
    /// Dwarf Fortress 3-tier subterranean cavern stratigraphy generator.
    /// Exposes Cavern Layer 1 (Spore Forest), Layer 2 (Sunken Sea), and Layer 3 (Adamantine Abyss).
    /// </summary>
    public int GenerateCavernRegion(Chimera.Core.Macro.Geology.DfCavernStratigraphyGenerator cavernGen, ChunkCoord minChunk, ChunkCoord maxChunk)
    {
        ArgumentNullException.ThrowIfNull(cavernGen);

        if (minChunk.X > maxChunk.X || minChunk.Y > maxChunk.Y || minChunk.Z > maxChunk.Z)
        {
            throw new ArgumentException("minChunk must be component-wise <= maxChunk.", nameof(minChunk));
        }

        int generated = 0;
        for (int cy = minChunk.Y; cy <= maxChunk.Y; cy++)
        {
            for (int cz = minChunk.Z; cz <= maxChunk.Z; cz++)
            {
                for (int cx = minChunk.X; cx <= maxChunk.X; cx++)
                {
                    var coord = new ChunkCoord(cx, cy, cz);
                    GetOrCreateChunk(coord).PopulateFromCavernStratigraphy(cavernGen);
                    generated++;

                    if (cx == minChunk.X) MarkDirtyIfPresent(coord.Step(-1, 0, 0));
                    if (cx == maxChunk.X) MarkDirtyIfPresent(coord.Step(1, 0, 0));
                    if (cy == minChunk.Y) MarkDirtyIfPresent(coord.Step(0, -1, 0));
                    if (cy == maxChunk.Y) MarkDirtyIfPresent(coord.Step(0, 1, 0));
                    if (cz == minChunk.Z) MarkDirtyIfPresent(coord.Step(0, 0, -1));
                    if (cz == maxChunk.Z) MarkDirtyIfPresent(coord.Step(0, 0, 1));
                }
            }
        }

        if (generated > 0)
        {
            Interlocked.Increment(ref _voxelMutationEpoch);
        }

        return generated;
    }

    /// <summary>
    /// Re-meshes every dirty chunk (seamless boundary culling against its 6 face-neighbors), clears the dirty flags,
    /// and appends one mesh per chunk to <paramref name="output"/> in deterministic order (sorted by Y, then Z, then X).
    /// When <paramref name="fogOfWar"/> is provided, 100% undiscovered subterranean chunks skip greedy mesh generation
    /// entirely (Multi-Benefit Feature Synergy Mandate), emitting 0 vertices/triangles and saving GPU memory.
    /// </summary>
    /// <remarks>
    /// Ownership: each appended <see cref="ChunkMeshData"/> is a freshly allocated instance owned by the caller.
    /// The world retains no reference and never mutates it afterwards, so it may be published to presentation
    /// via a snapshot without copying. Empty chunks still emit an (empty) mesh so presentation can clear geometry.
    /// </remarks>
    /// <returns>Number of chunks re-meshed.</returns>
    public int RemeshDirty(GreedyVoxelMesher mesher, List<ChunkMeshData> output, SubterraneanFogOfWarEngine? fogOfWar = null)
    {
        return RemeshDirty((IVoxelMesher)mesher, output, fogOfWar);
    }

    /// <summary>
    /// Re-meshes every dirty chunk using any <see cref="IVoxelMesher"/> (e.g. GreedyVoxelMesher or DualContourMesher).
    /// </summary>
    public int RemeshDirty(IVoxelMesher mesher, List<ChunkMeshData> output, SubterraneanFogOfWarEngine? fogOfWar = null)
    {
        return RemeshDirty(mesher, output, fogOfWar, streamer: null);
    }

    /// <summary>
    /// Number of dirty chunks that the last remesh kept for later, either because a neighbor chunk was still in the load queue
    /// or because the per-tick <c>maxChunks</c> budget was exhausted (see <see cref="BudgetDeferredCount"/>).
    /// </summary>
    public int DeferredDirtyCount { get; private set; }

    /// <summary>
    /// Number of dirty chunks left un-meshed during the last <see cref="RemeshDirty"/> call because
    /// the per-tick <c>maxChunks</c> budget was reached.
    /// </summary>
    public int BudgetDeferredCount { get; private set; }

    /// <summary>
    /// Re-meshes dirty chunks for chunk streaming. A chunk that the streamer retires is not meshed (it unloads soon).
    /// A chunk with a neighbor that is still in the load queue stays dirty until the neighbor loads, so each new chunk
    /// is meshed one time and not again for each neighbor that arrives (see <see cref="DeferredDirtyCount"/>).
    /// </summary>
    public int RemeshDirty(IVoxelMesher mesher, List<ChunkMeshData> output, SubterraneanFogOfWarEngine? fogOfWar, VoxelChunkStreamer? streamer)
    {
        return RemeshDirty(mesher, output, fogOfWar, streamer, meshPool: null, maxChunks: int.MaxValue);
    }

    private static bool IsParallelThreadSafeMesher(IVoxelMesher mesher) =>
        mesher is DualContouring.DualContourMesher ||
        mesher is GreedyVoxelMesher ||
        mesher is Presentation.Foveation.FoveatedDetailMesher;

    /// <summary>
    /// Re-meshes dirty chunks with optional <see cref="ChunkMeshDataPool"/> buffer pooling, deterministic
    /// parallel execution for thread-safe meshers (<see cref="DualContouring.DualContourMesher"/>,
    /// <see cref="GreedyVoxelMesher"/>, <see cref="Presentation.Foveation.FoveatedDetailMesher"/>), and an optional
    /// per-tick <paramref name="maxChunks"/> budget.
    /// Output list ordering matches the sorted <see cref="ChunkCoord"/> order bit-for-bit.
    /// </summary>
    public int RemeshDirty(
        IVoxelMesher mesher,
        List<ChunkMeshData> output,
        SubterraneanFogOfWarEngine? fogOfWar,
        VoxelChunkStreamer? streamer,
        ChunkMeshDataPool? meshPool = null,
        int maxChunks = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(mesher);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentOutOfRangeException.ThrowIfNegative(maxChunks);

        DeferredDirtyCount = 0;
        BudgetDeferredCount = 0;
        _dirtyScratch.Clear();
        lock (_chunkSyncLock)
        {
            foreach (KeyValuePair<ChunkCoord, VoxelChunk> pair in _chunks)
            {
                if (pair.Value.IsDirty)
                {
                    _dirtyScratch.Add(pair.Key);
                }
            }
        }

        if (_dirtyScratch.Count == 0)
        {
            return 0;
        }

        if (maxChunks == 0)
        {
            BudgetDeferredCount = _dirtyScratch.Count;
            DeferredDirtyCount = _dirtyScratch.Count;
            _dirtyScratch.Clear();
            return 0;
        }

        if (_dirtyScratch.Count > 1)
        {
            _dirtyScratch.Sort(DirtyOrderComparer);
        }

        // Single-chunk or custom non-thread-safe mesher fast path
        if (_dirtyScratch.Count == 1 || !IsParallelThreadSafeMesher(mesher))
        {
            int remeshedCount = 0;
            for (int i = 0; i < _dirtyScratch.Count; i++)
            {
                if (remeshedCount >= maxChunks)
                {
                    int remaining = _dirtyScratch.Count - i;
                    BudgetDeferredCount += remaining;
                    DeferredDirtyCount += remaining;
                    break;
                }

                ChunkCoord coord = _dirtyScratch[i];
                VoxelChunk? chunk;
                lock (_chunkSyncLock)
                {
                    if (!_chunks.TryGetValue(coord, out chunk))
                    {
                        continue;
                    }

                    if (fogOfWar != null && !fogOfWar.ShouldMeshChunk(coord))
                    {
                        chunk.IsDirty = false;
                        continue;
                    }

                    if (streamer != null)
                    {
                        if (streamer.IsRetiring(coord) || HasNeighborAwaitingLoad(coord, streamer))
                        {
                            DeferredDirtyCount++;
                            continue;
                        }
                    }

                    PopulateNeighborhoodLocked(coord, chunk, _remeshNeighborhood);
                }

                var mesh = meshPool != null ? meshPool.Rent(coord) : new ChunkMeshData();
                mesher.GenerateMesh(chunk, mesh, _remeshNeighborhood);
                _remeshNeighborhood.Clear();
                chunk.IsDirty = false;
                output.Add(mesh);
                remeshedCount++;
            }

            _dirtyScratch.Clear();
            return remeshedCount;
        }

        // Deterministic parallel batch path: snapshot neighborhoods under lock once, mesh in parallel, emit in sorted order.
        _parallelChunks.Clear();
        _parallelMeshes.Clear();
        int activeCount = 0;

        lock (_chunkSyncLock)
        {
            for (int i = 0; i < _dirtyScratch.Count; i++)
            {
                if (activeCount >= maxChunks)
                {
                    int remaining = _dirtyScratch.Count - i;
                    BudgetDeferredCount += remaining;
                    DeferredDirtyCount += remaining;
                    break;
                }

                ChunkCoord coord = _dirtyScratch[i];
                if (!_chunks.TryGetValue(coord, out VoxelChunk? chunk))
                {
                    continue;
                }

                if (fogOfWar != null && !fogOfWar.ShouldMeshChunk(coord))
                {
                    chunk.IsDirty = false;
                    continue;
                }

                if (streamer != null)
                {
                    if (streamer.IsRetiring(coord) || HasNeighborAwaitingLoad(coord, streamer))
                    {
                        DeferredDirtyCount++;
                        continue;
                    }
                }

                if (activeCount >= _parallelNeighborhoods.Count)
                {
                    _parallelNeighborhoods.Add(new ChunkNeighborhood());
                }
                ChunkNeighborhood neighborhood = _parallelNeighborhoods[activeCount];
                PopulateNeighborhoodLocked(coord, chunk, neighborhood);

                _parallelChunks.Add(chunk);
                _parallelMeshes.Add(meshPool != null ? meshPool.Rent(coord) : new ChunkMeshData());
                activeCount++;
            }
        }

        if (activeCount == 1)
        {
            mesher.GenerateMesh(_parallelChunks[0], _parallelMeshes[0], _parallelNeighborhoods[0]);
            _parallelNeighborhoods[0].Clear();
            _parallelChunks[0].IsDirty = false;
            output.Add(_parallelMeshes[0]);
        }
        else if (activeCount > 1)
        {
            ExecuteParallelRemesh(mesher, activeCount);

            for (int i = 0; i < activeCount; i++)
            {
                _parallelNeighborhoods[i].Clear();
                _parallelChunks[i].IsDirty = false;
                output.Add(_parallelMeshes[i]);
            }
        }

        _parallelChunks.Clear();
        _parallelMeshes.Clear();
        _dirtyScratch.Clear();
        return activeCount;
    }

    private void ExecuteParallelRemesh(IVoxelMesher mesher, int activeCount)
    {
        Parallel.For(0, activeCount, i =>
        {
            mesher.GenerateMesh(_parallelChunks[i], _parallelMeshes[i], _parallelNeighborhoods[i]);
        });
    }

    private void PopulateNeighborhoodLocked(ChunkCoord coord, VoxelChunk centerChunk, ChunkNeighborhood dest)
    {
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    VoxelChunk? slotChunk = (dx == 0 && dy == 0 && dz == 0)
                        ? centerChunk
                        : FindChunk(coord.Step(dx, dy, dz));
                    dest.SetNeighbor(dx, dy, dz, slotChunk);
                }
            }
        }
    }

    /// <summary>True when one of the 26 neighbors is not resident and the streamer will load it. Call inside the chunk lock.</summary>
    private bool HasNeighborAwaitingLoad(ChunkCoord coord, VoxelChunkStreamer streamer)
    {
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0 && dz == 0) continue;
                    ChunkCoord neighbor = coord.Step(dx, dy, dz);
                    if (!_chunks.ContainsKey(neighbor) && streamer.IsAwaitingLoadForMesh(coord, neighbor)) return true;
                }
            }
        }

        return false;
    }

    /// <summary>Marks a chunk dirty if it is currently resident in the world.</summary>
    public void MarkChunkDirty(ChunkCoord coord)
    {
        MarkDirtyIfPresent(coord);
    }

    /// <summary>Marks all resident chunks dirty (e.g. for complete remeshing under a new mesher).</summary>
    public void MarkAllChunksDirty()
    {
        lock (_chunkSyncLock)
        {
            foreach (VoxelChunk chunk in _chunks.Values)
            {
                chunk.IsDirty = true;
            }
        }
    }

    /// <summary>Counts chunks currently flagged dirty.</summary>
    public int CountDirty()
    {
        int count = 0;
        lock (_chunkSyncLock)
        {
            foreach (VoxelChunk chunk in _chunks.Values)
            {
                if (chunk.IsDirty)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    /// Gets the subterranean mud silt depth enum (bits 6..7) for the voxel at the specified world coordinate.
    /// </summary>
    public MudSiltDepth GetVoxelMudSilt(int worldX, int worldY, int worldZ) =>
        GetVoxel(worldX, worldY, worldZ).CustomData.MudSilt;

    /// <summary>
    /// Sets the subterranean mud silt depth (bits 6..7) for the voxel at the specified world coordinate,
    /// strictly preserving bits 0..5 (residual micro-fissure plastic strain).
    /// </summary>
    public bool SetVoxelMudSilt(int worldX, int worldY, int worldZ, MudSiltDepth silt)
    {
        Voxel current = GetVoxel(worldX, worldY, worldZ);
        if (current.IsAir) return false;
        return SetVoxel(worldX, worldY, worldZ, current.WithMudSilt(silt));
    }

    /// <summary>
    /// Sets the subterranean mud silt level [0..3] (bits 6..7) for the voxel at the specified world coordinate,
    /// strictly preserving bits 0..5 (residual micro-fissure plastic strain).
    /// </summary>
    public bool SetVoxelMudSilt(int worldX, int worldY, int worldZ, byte level)
    {
        Voxel current = GetVoxel(worldX, worldY, worldZ);
        if (current.IsAir) return false;
        return SetVoxel(worldX, worldY, worldZ, current.WithMudSiltLevel(level));
    }

    /// <summary>
    /// Gets the normalized residual plastic strain [0.0..1.0] (bits 0..5) for the voxel at the specified world coordinate.
    /// </summary>
    public float GetVoxelPlasticStrain(int worldX, int worldY, int worldZ) =>
        GetVoxel(worldX, worldY, worldZ).CustomData.StrainNormalized;

    /// <summary>
    /// Gets the 6-bit discrete plastic strain quantum [0..63] (bits 0..5) for the voxel at the specified world coordinate.
    /// </summary>
    public byte GetVoxelStrainQuantum(int worldX, int worldY, int worldZ) =>
        GetVoxel(worldX, worldY, worldZ).CustomData.StrainQuantum;

    /// <summary>
    /// Sets the 6-bit discrete plastic strain quantum [0..63] (bits 0..5) for the voxel at the specified world coordinate,
    /// strictly preserving bits 6..7 (mud silt depth).
    /// </summary>
    public bool SetVoxelStrainQuantum(int worldX, int worldY, int worldZ, byte strainQuantum)
    {
        Voxel current = GetVoxel(worldX, worldY, worldZ);
        if (current.IsAir) return false;
        return SetVoxel(worldX, worldY, worldZ, current.WithStrainQuantum(strainQuantum));
    }

    private VoxelChunk? FindChunk(ChunkCoord coord)
    {
        lock (_chunkSyncLock)
        {
            return _chunks.TryGetValue(coord, out VoxelChunk? chunk) ? chunk : null;
        }
    }

    private void MarkDirtyIfPresent(ChunkCoord coord)
    {
        lock (_chunkSyncLock)
        {
            if (_chunks.TryGetValue(coord, out VoxelChunk? chunk))
            {
                chunk.IsDirty = true;
            }
        }
    }

    private static int CompareXZY(ChunkCoord a, ChunkCoord b)
    {
        int c = a.X.CompareTo(b.X);
        if (c != 0) return c;
        c = a.Z.CompareTo(b.Z);
        if (c != 0) return c;
        return a.Y.CompareTo(b.Y);
    }
}
