using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Granular;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

public sealed partial class DetonateStructuralJointEngine
{
    private const float ArchiveRadiusM = 64.0f;
    private const float WakeFromArchiveRadiusM = 56.0f;
    private const byte DebrisSleepThresholdTicks = 20;
    private const byte BodySleepThresholdTicks = 24;

    /// <summary>
    /// Binds an authoritative <see cref="VoxelWorld"/> for smooth SDF narrow-phase collision and debris compaction.
    /// Passing null falls back cleanly to <see cref="SetGroundPlaneY"/>.
    /// </summary>
    public void BindVoxelWorld(VoxelWorld? voxelWorld)
    {
        _boundVoxelWorld = voxelWorld;
    }

    /// <summary>
    /// Updates the observer world position for sleeping-chunk archiving (>64m) and automatic wake-on-approach.
    /// Zero heap allocations.
    /// </summary>
    public void SetObserverPosition(Vector3 pos)
    {
        _observerPosition = pos;
        _hasObserverPosition = true;
        UnarchiveNearObserver(pos, WakeFromArchiveRadiusM);
    }

    /// <summary>
    /// Wakes all sleeping debris and structural bodies (and restores archived entries) within <paramref name="radius"/>
    /// of <paramref name="worldPos"/>. Zero heap allocations.
    /// </summary>
    public void WakeDebrisNear(Vector3 worldPos, float radius)
    {
        if (radius <= 0.0f) return;
        float rSq = radius * radius;

        for (int d = 0; d < _debris.Length; d++)
        {
            ref var p = ref _debris[d];
            if (!p.IsActive || !p.IsSleeping) continue;
            if (Vector3.DistanceSquared(p.Position, worldPos) <= rSq)
            {
                p.IsSleeping = false;
                p.SleepTicks = 0;
            }
        }

        for (int i = 0; i < _bodyCount; i++)
        {
            ref var b = ref _bodies[i];
            if (!b.IsActive || b.IsStaticAnchor || !b.IsSleeping) continue;
            if (Vector3.DistanceSquared(b.Position, worldPos) <= rSq)
            {
                b.IsSleeping = false;
                b.SleepTicks = 0;
            }
        }

        UnarchiveNearObserver(worldPos, radius);
    }

    /// <summary>
    /// Dequeues the next chunk coordinate dirtied by debris-to-terrain compaction.
    /// Zero heap allocations, pure C# coordinates.
    /// </summary>
    public bool TryDequeueCompactedChunk(out int cx, out int cy, out int cz)
    {
        if (_compactedChunkCount <= 0)
        {
            cx = 0;
            cy = 0;
            cz = 0;
            return false;
        }

        CompactedChunkCoord coord = _compactedChunks[_compactedChunkHead];
        _compactedChunkHead = (_compactedChunkHead + 1) % CompactedChunkRingCapacity;
        _compactedChunkCount--;
        cx = coord.X;
        cy = coord.Y;
        cz = coord.Z;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int HashCell(int cx, int cy, int cz) =>
        ((cx * 73856093) ^ (cy * 19349663) ^ (cz * 83492791)) & HashMask;

    private int AllocDebrisSlot()
    {
        int len = _debris.Length;
        int scanCount = Math.Min(len, 128);
        for (int step = 0; step < scanCount; step++)
        {
            int idx = (_debrisCursor + step) % len;
            if (!_debris[idx].IsActive)
            {
                _debrisCursor = (idx + 1) % len;
                return idx;
            }
        }

        // Full scan fallback before evicting settled debris
        for (int i = 0; i < len; i++)
        {
            if (!_debris[i].IsActive)
            {
                _debrisCursor = (i + 1) % len;
                return i;
            }
        }

        // Buffer is 100% full: force-compact or archive oldest settled debris instead of dropping it
        int bestIdx = _debrisCompactCursor % len;
        float bestScore = float.MinValue;
        int window = Math.Min(len, 64);
        for (int w = 0; w < window; w++)
        {
            int candidate = (_debrisCompactCursor + w) % len;
            ref readonly var p = ref _debris[candidate];
            float speedSq = p.Velocity.LengthSquared();
            float score = (p.IsSleeping ? 1000.0f : 0.0f) + p.AgeSeconds - speedSq * 10.0f;
            if (score > bestScore)
            {
                bestScore = score;
                bestIdx = candidate;
            }
        }
        _debrisCompactCursor = (bestIdx + 1) % len;

        ref var evicted = ref _debris[bestIdx];
        if (evicted.IsActive)
        {
            ForceCompactOrArchiveDebris(ref evicted);
        }
        return bestIdx;
    }

    private void ForceCompactOrArchiveDebris(ref MicroDebrisParticle p)
    {
        IVoxelVolume? vol = _lastStepWorld ?? _boundVoxelWorld;
        if (vol is VoxelWorld vw && CompactDebrisIntoVoxelWorld(in p, vw))
        {
            p.IsActive = false;
            p.IsSleeping = false;
            return;
        }

        ArchiveDebris(ref p);
    }

    private void ArchiveDebris(ref MicroDebrisParticle p)
    {
        int slot = -1;
        for (int i = 0; i < MaxArchivedDebris; i++)
        {
            int idx = (_archivedDebrisCursor + i) % MaxArchivedDebris;
            if (!_archivedDebris[idx].IsActive)
            {
                slot = idx;
                _archivedDebrisCursor = (idx + 1) % MaxArchivedDebris;
                break;
            }
        }

        if (slot < 0)
        {
            slot = _archivedDebrisCursor;
            _archivedDebrisCursor = (_archivedDebrisCursor + 1) % MaxArchivedDebris;
        }
        else
        {
            ArchivedDebrisCount++;
        }

        _archivedDebris[slot] = new ArchivedDebrisRecord
        {
            Position = p.Position,
            HalfExtents = p.HalfExtents,
            Orientation = p.Orientation,
            Material = p.Material,
            ShapeKind = p.ShapeKind,
            ScaleMeters = p.ScaleMeters,
            MassKg = p.MassKg,
            CompressionStrain01 = p.CompressionStrain01,
            IsActive = true
        };
        p.IsActive = false;
        p.IsSleeping = false;
    }

    private void ArchiveBody(ref StructuralBody b)
    {
        int slot = -1;
        for (int i = 0; i < MaxArchivedBodies; i++)
        {
            int idx = (_archivedBodyCursor + i) % MaxArchivedBodies;
            if (!_archivedBodies[idx].IsActive)
            {
                slot = idx;
                _archivedBodyCursor = (idx + 1) % MaxArchivedBodies;
                break;
            }
        }
        if (slot < 0)
        {
            slot = _archivedBodyCursor;
            _archivedBodyCursor = (_archivedBodyCursor + 1) % MaxArchivedBodies;
        }

        _archivedBodies[slot] = new ArchivedBodyRecord
        {
            Body = b,
            IsActive = true
        };
        b.IsActive = false;
        b.IsSleeping = false;
    }

    private void UnarchiveNearObserver(Vector3 pos, float radius)
    {
        float rSq = radius * radius;
        for (int i = 0; i < MaxArchivedDebris; i++)
        {
            ref var rec = ref _archivedDebris[i];
            if (!rec.IsActive) continue;
            if (Vector3.DistanceSquared(rec.Position, pos) <= rSq)
            {
                // Find free debris slot without evicting another if possible
                int dst = -1;
                for (int k = 0; k < _debris.Length; k++)
                {
                    if (!_debris[k].IsActive)
                    {
                        dst = k;
                        break;
                    }
                }
                if (dst < 0) break;

                _debris[dst] = new MicroDebrisParticle
                {
                    Position = rec.Position,
                    Velocity = Vector3.Zero,
                    AngularVelocity = Vector3.Zero,
                    HalfExtents = rec.HalfExtents,
                    Orientation = rec.Orientation,
                    Material = rec.Material,
                    ShapeKind = rec.ShapeKind,
                    ScaleMeters = rec.ScaleMeters,
                    MassKg = rec.MassKg,
                    CompressionStrain01 = rec.CompressionStrain01,
                    AgeSeconds = 0.0f,
                    SleepTicks = 0,
                    IsActive = true,
                    IsSleeping = false,
                    WasInFluid = false
                };
                rec.IsActive = false;
                if (ArchivedDebrisCount > 0) ArchivedDebrisCount--;
            }
        }

        for (int i = 0; i < MaxArchivedBodies; i++)
        {
            ref var rec = ref _archivedBodies[i];
            if (!rec.IsActive) continue;
            if (Vector3.DistanceSquared(rec.Body.Position, pos) <= rSq)
            {
                int origId = rec.Body.Id;
                if ((uint)origId < (uint)_bodyCount && !_bodies[origId].IsActive)
                {
                    _bodies[origId] = rec.Body;
                    _bodies[origId].IsActive = true;
                    _bodies[origId].IsSleeping = false;
                    _bodies[origId].SleepTicks = 0;
                    rec.IsActive = false;
                }
            }
        }
    }

    private void EnqueueCompactedChunk(int cx, int cy, int cz)
    {
        // Deduplicate against most recently queued coord to reduce redundant remesh wakeups
        if (_compactedChunkCount > 0)
        {
            int lastIdx = (_compactedChunkHead + _compactedChunkCount - 1) % CompactedChunkRingCapacity;
            var last = _compactedChunks[lastIdx];
            if (last.X == cx && last.Y == cy && last.Z == cz) return;
        }

        if (_compactedChunkCount == CompactedChunkRingCapacity)
        {
            _compactedChunkHead = (_compactedChunkHead + 1) % CompactedChunkRingCapacity;
            _compactedChunkCount--;
        }

        int tail = (_compactedChunkHead + _compactedChunkCount) % CompactedChunkRingCapacity;
        _compactedChunks[tail] = new CompactedChunkCoord(cx, cy, cz);
        _compactedChunkCount++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsRockOrMineralMaterial(MaterialId mat)
    {
        if (mat == MaterialId.None) return false;
        MaterialCategory cat = MaterialRegistry.GetCategory(mat);
        return cat == MaterialCategory.SedimentaryRock ||
               cat == MaterialCategory.MetamorphicRock ||
               cat == MaterialCategory.IgneousExtrusiveRock ||
               cat == MaterialCategory.IgneousIntrusiveRock ||
               cat == MaterialCategory.Ore ||
               cat == MaterialCategory.Gem;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeDebrisGrainDiameterMm(in MicroDebrisParticle p)
    {
        if (IsRockOrMineralMaterial(p.Material))
        {
            float density = MaterialRegistry.GetProperties(p.Material).SolidDensity;
            float densityBoost = 1.0f + MathF.Max(0.0f, (density - 1600.0f) / 2500.0f);
            return Math.Clamp(MathF.Max(p.ScaleMeters * 1000.0f, 55.0f) * densityBoost, 55.0f, 500.0f);
        }

        if (MaterialRegistry.GetCategory(p.Material) == MaterialCategory.Soil)
        {
            return Math.Clamp(p.ScaleMeters * 200.0f, 2.0f, 45.0f);
        }

        return Math.Clamp(p.ScaleMeters * 500.0f, 12.0f, 250.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeVoxelGrainDiameterMm(in Voxel v)
    {
        if (v.IsAir || !v.IsSolid) return 0.0f;
        if (IsRockOrMineralMaterial(v.Material))
        {
            float density = MaterialRegistry.GetProperties(v.Material).SolidDensity;
            return Math.Clamp(160.0f + MathF.Max(0.0f, (density - 1600.0f) * 0.08f), 140.0f, 420.0f);
        }
        if (MaterialRegistry.GetCategory(v.Material) == MaterialCategory.Soil)
        {
            return 10.0f + v.Sliders.AggregateGravelSlider * 30.0f;
        }
        return 80.0f;
    }

    private static bool TryComputeCompactMoundBrick(
        VoxelWorld vw,
        int tx,
        int ty,
        int tz,
        Vector3 worldPos,
        int subCount,
        out MicroVoxelBrick8x8x8 brick)
    {
        if (!vw.MicroBricks.TryGetBrick(tx, ty, tz, out brick))
        {
            brick = MicroVoxelBrick8x8x8.Empty;
        }

        int cx = Math.Clamp((int)MathF.Floor((worldPos.X - tx) * 8.0f), 0, 7);
        int cz = Math.Clamp((int)MathF.Floor((worldPos.Z - tz) * 8.0f), 0, 7);

        // Gravity-settled concentric mound deposition around (cx, cz), filling lower layers with smooth radial taper
        int filled = 0;
        for (int sy = 0; sy < 8 && filled < subCount; sy++)
        {
            int maxR = Math.Max(1, 7 - sy);
            for (int r = 0; r <= maxR && filled < subCount; r++)
            {
                for (int dz = -r; dz <= r && filled < subCount; dz++)
                {
                    int sz = cz + dz;
                    if ((uint)sz >= 8u) continue;
                    for (int dx = -r; dx <= r && filled < subCount; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                        int sx = cx + dx;
                        if ((uint)sx >= 8u) continue;
                        if (!brick.GetSubVoxel(sx, sy, sz))
                        {
                            brick.SetSubVoxel(sx, sy, sz, true);
                            filled++;
                        }
                    }
                }
            }
        }

        // Fallback pass if local cone around (cx, cz) was already occupied
        for (int sy = 0; sy < 8 && filled < subCount; sy++)
        {
            for (int sz = 0; sz < 8 && filled < subCount; sz++)
            {
                for (int sx = 0; sx < 8 && filled < subCount; sx++)
                {
                    if (!brick.GetSubVoxel(sx, sy, sz))
                    {
                        brick.SetSubVoxel(sx, sy, sz, true);
                        filled++;
                    }
                }
            }
        }

        return filled > 0 || brick.IsFull;
    }

    private bool CompactDebrisIntoVoxelWorld(in MicroDebrisParticle p, VoxelWorld vw)
    {
        int tx = (int)MathF.Floor(p.Position.X);
        int ty = (int)MathF.Floor(p.Position.Y);
        int tz = (int)MathF.Floor(p.Position.Z);

        Voxel cur = vw.GetVoxel(tx, ty, tz);
        if (cur.IsSolid && !cur.IsMicroCarved)
        {
            // Brazil-Nut Kinetic Sieving across vertical soil/rock column during liquefaction/collapse:
            // large/heavy rock clasts segregate upward onto the surface while fine dirt settles below.
            bool incomingIsRock = IsRockOrMineralMaterial(p.Material);
            bool curIsSoil = MaterialRegistry.GetCategory(cur.Material) == MaterialCategory.Soil;

            if (incomingIsRock && curIsSoil)
            {
                Voxel below = vw.GetVoxel(tx, ty - 1, tz);
                Span<GranularCellState> sieveCol = stackalloc GranularCellState[3];
                sieveCol[0] = below.IsSolid ? new GranularCellState
                {
                    MaterialId = (ushort)below.Material,
                    MeanGrainDiameterMm = ComputeVoxelGrainDiameterMm(in below),
                    GrainPackingFraction = 175,
                    Flags = p.WasInFluid ? GranularCellFlags.Liquefied : GranularCellFlags.Active
                } : GranularCellState.Air;
                sieveCol[1] = new GranularCellState
                {
                    MaterialId = (ushort)cur.Material,
                    MeanGrainDiameterMm = ComputeVoxelGrainDiameterMm(in cur),
                    GrainPackingFraction = 165,
                    Flags = p.WasInFluid ? GranularCellFlags.Liquefied : GranularCellFlags.Active
                };
                sieveCol[2] = new GranularCellState
                {
                    MaterialId = (ushort)p.Material,
                    MeanGrainDiameterMm = ComputeDebrisGrainDiameterMm(in p),
                    GrainPackingFraction = 160,
                    Flags = p.WasInFluid ? GranularCellFlags.Liquefied : GranularCellFlags.Active
                };

                float vibAccel = p.WasInFluid ? 18.5f : 14.0f;
                float meanBedDiam = (sieveCol[1].MeanGrainDiameterMm + sieveCol[2].MeanGrainDiameterMm) * 0.5f;
                float sieveSegregation = KineticSievingKernel.ComputeVerticalSegregationVelocity(
                    sieveCol[2].MeanGrainDiameterMm, meanBedDiam, vibAccel, 0.65f);
                KineticSievingKernel.StepColumnSegregation(sieveCol, vibAccel, FixedDeltaSeconds);

                if (sieveSegregation > 0.0f)
                {
                    // Elevate underlying soil slightly in gravel fraction & deposit rock clast cleanly on the upper surface
                    Voxel enrichedSoil = cur.WithAggregateGravel(Math.Clamp(cur.Sliders.AggregateGravelSlider + 0.15f, 0f, 1f));
                    UnifiedPotentialField.CommitConservativeVoxelSet(vw, tx, ty, tz, enrichedSoil, _unifiedField);
                }
            }

            ty++;
            cur = vw.GetVoxel(tx, ty, tz);
            if (cur.IsSolid && !cur.IsMicroCarved)
            {
                return false;
            }
        }

        // Brazil-Nut column sieving against the immediate underlying voxel:
        // if fine dirt compacts onto a surface rock clast under liquefaction, percolate fine dirt below so rock stays on top.
        MaterialId compactMaterial = p.Material;
        Voxel belowCell = vw.GetVoxel(tx, ty - 1, tz);
        bool pIsSoil = MaterialRegistry.GetCategory(p.Material) == MaterialCategory.Soil;
        bool belowIsRock = belowCell.IsSolid && !belowCell.IsArchitectural && IsRockOrMineralMaterial(belowCell.Material);
        bool liquefiedContext = p.WasInFluid || cur.IsFluid || (belowCell.Sliders.MoistureSlider >= 0.55f);

        if (pIsSoil && belowIsRock && liquefiedContext)
        {
            Span<GranularCellState> col = stackalloc GranularCellState[2];
            col[0] = new GranularCellState
            {
                MaterialId = (ushort)belowCell.Material,
                MeanGrainDiameterMm = ComputeVoxelGrainDiameterMm(in belowCell),
                GrainPackingFraction = 165,
                Flags = GranularCellFlags.Liquefied
            };
            col[1] = new GranularCellState
            {
                MaterialId = (ushort)p.Material,
                MeanGrainDiameterMm = ComputeDebrisGrainDiameterMm(in p),
                GrainPackingFraction = 160,
                Flags = GranularCellFlags.Liquefied
            };

            float meanDiam = (col[0].MeanGrainDiameterMm + col[1].MeanGrainDiameterMm) * 0.5f;
            float sieveSegregation = KineticSievingKernel.ComputeVerticalSegregationVelocity(
                col[1].MeanGrainDiameterMm, meanDiam, 18.5f, 0.65f);
            KineticSievingKernel.StepColumnSegregation(col, 18.5f, FixedDeltaSeconds);

            if (sieveSegregation < 0.0f && col[1].SegregationDisplacement > 0)
            {
                // Fine dirt percolates beneath the surface rock clast; rock clast rises to occupy the surface cell
                Voxel settledDirt = Voxel.CreateSolid(
                    p.Material,
                    sliders: new VoxelSliderVector(
                        moisture01: p.WasInFluid ? 0.85f : 0.45f,
                        floraGrowth01: 0.0f,
                        aggregateGravel01: 0.25f,
                        strain01: 0.1f));
                UnifiedPotentialField.CommitConservativeVoxelSet(vw, tx, ty - 1, tz, settledDirt, _unifiedField);
                EnqueueCompactedChunk(tx >> 4, (ty - 1) >> 4, tz >> 4);
                compactMaterial = belowCell.Material;
            }
        }

        float vol = MathF.Max(1e-4f, p.HalfExtents.X * p.HalfExtents.Y * p.HalfExtents.Z * 8.0f);
        const float subVol = MicroVoxelBrick8x8x8.SubVoxelSizeMeters * MicroVoxelBrick8x8x8.SubVoxelSizeMeters * MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
        int subCount = Math.Clamp((int)MathF.Round(vol / subVol), 1, 64);

        if (!TryComputeCompactMoundBrick(vw, tx, ty, tz, p.Position, subCount, out MicroVoxelBrick8x8x8 brick))
        {
            return false;
        }

        float fillFrac = brick.MassFraction;
        bool isNaturalTerrain = !GreedyVoxelMesher.IsArchitecturalVoxel(Voxel.CreateSolid(compactMaterial));
        float moisture01 = p.WasInFluid ? 0.85f : (cur.IsFluid ? 0.85f : Math.Clamp(cur.Sliders.MoistureSlider, 0.15f, 0.75f));
        float gravel01 = IsRockOrMineralMaterial(compactMaterial) ? 0.85f : 0.25f;
        // Map partial compacted fill into continuous strain so DualContourMesher blends sloped mounds smoothly
        float strain01 = brick.IsFull ? 0.0f : Math.Clamp(1.0f - fillFrac, 0.05f, 0.85f);
        VoxelSliderVector compactedSliders = new(moisture01, 0.0f, gravel01, strain01);

        if (brick.IsFull || (isNaturalTerrain && (brick.PopCount() >= 256 || p.ShapeKind == DebrisFractureShape.PlasticClump || p.CompressionStrain01 >= 0.35f)))
        {
            vw.MicroBricks.RemoveBrick(tx, ty, tz);
            UnifiedPotentialField.CommitConservativeVoxelSet(vw, tx, ty, tz, Voxel.CreateSolid(compactMaterial, sliders: compactedSliders), _unifiedField);
        }
        else
        {
            UnifiedPotentialField.CommitConservativeVoxelSet(vw, tx, ty, tz, Voxel.CreateSolid(compactMaterial, sliders: compactedSliders).WithMicroCarved(), _unifiedField);
            vw.MicroBricks.UpdateBrick(tx, ty, tz, in brick, compactMaterial);
        }

        WorldVoxelsMutatedCount++;
        TotalDebrisCompactedCount++;
        EnqueueCompactedChunk(tx >> 4, ty >> 4, tz >> 4);
        return true;
    }

    private void StepBodiesAndDebrisSolver(IVoxelVolume? activeWorld)
    {
        _contactCount = 0;
        Array.Clear(_bodySupported, 0, _bodyCount);
        Array.Clear(_debrisSupported, 0, _debris.Length);
        Array.Clear(_debrisPeakImpactSpeed, 0, _debris.Length);
        Array.Clear(_debrisShatteredThisTick, 0, _debris.Length);

        // 0. Archive distant sleeping bodies/debris if observer position is tracked
        if (_hasObserverPosition)
        {
            const float archiveDistSq = ArchiveRadiusM * ArchiveRadiusM;
            for (int i = 0; i < _bodyCount; i++)
            {
                ref var b = ref _bodies[i];
                if (!b.IsActive || b.IsStaticAnchor || b.IsSupportedByGraph || !b.IsSleeping) continue;
                if (Vector3.DistanceSquared(b.Position, _observerPosition) > archiveDistSq)
                {
                    ArchiveBody(ref b);
                }
            }
            for (int d = 0; d < _debris.Length; d++)
            {
                ref var p = ref _debris[d];
                if (!p.IsActive || !p.IsSleeping) continue;
                if (Vector3.DistanceSquared(p.Position, _observerPosition) > archiveDistSq)
                {
                    ArchiveDebris(ref p);
                }
            }
        }

        // 1. Integrate awake dynamic structural bodies (fluid buoyancy + gravity + spin)
        for (int i = 0; i < _bodyCount; i++)
        {
            ref var body = ref _bodies[i];
            if (!body.IsActive || body.IsStaticAnchor) continue;

            if (body.IsSupportedByGraph)
            {
                body.Velocity = Vector3.Zero;
                body.AngularVelocity = Vector3.Zero;
                body.IsSleeping = false;
                body.SleepTicks = 0;
                continue;
            }

            if (body.IsSleeping) continue;

            bool inFluid = false;
            if (activeWorld != null)
            {
                int fx = (int)MathF.Floor(body.Position.X);
                int fy = (int)MathF.Floor(body.Position.Y);
                int fz = (int)MathF.Floor(body.Position.Z);
                Voxel fluidCell = activeWorld.GetVoxel(fx, fy, fz);
                if (fluidCell.IsFluid)
                {
                    inFluid = true;
                    bool isMagma = fluidCell.Material == MaterialId.LiquidMagma;
                    float fluidDensity = isMagma ? 2700.0f : 1000.0f;
                    float bodyDensity = MathF.Max(200.0f, MaterialRegistry.GetProperties(body.Material).SolidDensity);

                    float buoyancyAccel = Math.Clamp(GravityMs2 * ((fluidDensity / bodyDensity) - 1.0f), -GravityMs2, GravityMs2 * 1.4f);
                    body.Velocity.Y += buoyancyAccel * FixedDeltaSeconds;
                    body.Velocity.X *= 0.90f;
                    body.Velocity.Y *= 0.86f;
                    body.Velocity.Z *= 0.90f;
                    body.AngularVelocity *= 0.85f;

                    if (!body.WasInFluid)
                    {
                        float splashSpeed = body.Velocity.Length();
                        if (splashSpeed > 1.2f)
                        {
                            float vol = body.HalfExtents.X * body.HalfExtents.Y * body.HalfExtents.Z * 8.0f;
                            RecordFluidSplash(body.Position, splashSpeed, vol, isMagma);
                        }
                    }
                }
            }
            body.WasInFluid = inFluid;

            if (!inFluid)
            {
                body.Velocity.Y -= GravityMs2 * FixedDeltaSeconds;
                body.AngularVelocity *= 0.99f;
            }

            body.Position += body.Velocity * FixedDeltaSeconds;

            float angSpeed = body.AngularVelocity.Length();
            if (angSpeed > 1e-4f)
            {
                Vector3 axis = body.AngularVelocity / angSpeed;
                Quaternion dq = Quaternion.CreateFromAxisAngle(axis, MathF.Min(angSpeed, 30.0f) * FixedDeltaSeconds);
                body.Orientation = Quaternion.Normalize(dq * body.Orientation);
            }
        }

        // 2. Integrate awake debris particles (no silent age deletion!)
        for (int d = 0; d < _debris.Length; d++)
        {
            ref var p = ref _debris[d];
            if (!p.IsActive) continue;

            p.AgeSeconds += FixedDeltaSeconds;
            if (p.IsSleeping) continue;

            bool debrisInFluid = false;
            if (activeWorld != null)
            {
                int dfx = (int)MathF.Floor(p.Position.X);
                int dfy = (int)MathF.Floor(p.Position.Y);
                int dfz = (int)MathF.Floor(p.Position.Z);
                Voxel fCell = activeWorld.GetVoxel(dfx, dfy, dfz);
                if (fCell.IsFluid)
                {
                    debrisInFluid = true;
                    bool isMagma = fCell.Material == MaterialId.LiquidMagma;
                    float fluidDensity = isMagma ? 2700.0f : 1000.0f;
                    float matDensity = MathF.Max(200.0f, MaterialRegistry.GetProperties(p.Material).SolidDensity);
                    float buoy = Math.Clamp(GravityMs2 * ((fluidDensity / matDensity) - 1.0f), -GravityMs2, GravityMs2 * 1.2f);
                    p.Velocity.Y += buoy * FixedDeltaSeconds;
                    p.Velocity *= 0.88f;
                    p.AngularVelocity *= 0.85f;

                    if (!p.WasInFluid)
                    {
                        float spd = p.Velocity.Length();
                        if (spd > 3.2f)
                        {
                            RecordFluidSplash(p.Position, spd, 0.002f, isMagma);
                        }
                    }
                }
            }
            p.WasInFluid = debrisInFluid;

            if (!debrisInFluid)
            {
                p.Velocity.Y -= GravityMs2 * FixedDeltaSeconds;
                p.AngularVelocity *= 0.985f;
            }

            p.Position += p.Velocity * FixedDeltaSeconds;

            float angSpd = p.AngularVelocity.Length();
            if (angSpd > 1e-4f)
            {
                Vector3 axis = p.AngularVelocity / angSpd;
                Quaternion dq = Quaternion.CreateFromAxisAngle(axis, MathF.Min(angSpd, 25.0f) * FixedDeltaSeconds);
                p.Orientation = Quaternion.Normalize(dq * p.Orientation);
            }
        }

        // 3. Build O(N) spatial hash over all active bodies & debris
        Array.Fill(_hashHeads, -1);
        _largeBodyCount = 0;
        int bodySlotCap = _bodies.Capacity;

        for (int i = 0; i < _bodyCount; i++)
        {
            ref readonly var b = ref _bodies[i];
            if (!b.IsActive) continue;

            float maxH = MathF.Max(b.HalfExtents.X, MathF.Max(b.HalfExtents.Y, b.HalfExtents.Z));
            if (maxH > 0.45f)
            {
                _largeBodyIndices[_largeBodyCount++] = i;
            }

            int cx = (int)MathF.Floor(b.Position.X);
            int cy = (int)MathF.Floor(b.Position.Y);
            int cz = (int)MathF.Floor(b.Position.Z);
            int bucket = HashCell(cx, cy, cz);
            _hashNext[i] = _hashHeads[bucket];
            _hashHeads[bucket] = i;
        }

        for (int d = 0; d < _debris.Length; d++)
        {
            ref readonly var p = ref _debris[d];
            if (!p.IsActive) continue;

            int cx = (int)MathF.Floor(p.Position.X);
            int cy = (int)MathF.Floor(p.Position.Y);
            int cz = (int)MathF.Floor(p.Position.Z);
            int bucket = HashCell(cx, cy, cz);
            int slot = bodySlotCap + d;
            _hashNext[slot] = _hashHeads[bucket];
            _hashHeads[bucket] = slot;
        }

        // 4. Narrow-phase SDF terrain + OBB/box contact generation + PlasticClump re-clumping
        GeologicalStratigraphyGenerator? strat = activeWorld is VoxelWorld vwStrat ? vwStrat.Stratigraphy : null;
        GenerateBodyTerrainContacts(activeWorld, strat);
        GenerateBodyBodyContacts();
        GenerateDebrisTerrainContacts(activeWorld, strat);
        GenerateDebrisBodyContacts();
        GenerateDebrisDebrisAndReclumpContacts();

        LastContactCount = _contactCount;

        // 5. Damped Constraint-Network PGS Solver (4 velocity iterations + gentle position projection)
        SolvePgsConstraints(iterations: 4);

        // 6. Brittle sub-voxel shattering on high-energy impact (mass-conserving, 0B GC)
        ProcessBrittleDebrisShatter();

        // 7. Sleeping, cell-accumulation compaction into VoxelWorld, and telemetry update
        UpdateSleepAndCompaction(activeWorld);
    }

    private void GenerateBodyTerrainContacts(IVoxelVolume? activeWorld, GeologicalStratigraphyGenerator? strat)
    {
        for (int i = 0; i < _bodyCount; i++)
        {
            ref var body = ref _bodies[i];
            if (!body.IsActive || body.IsStaticAnchor || body.IsSupportedByGraph || body.IsSleeping) continue;

            MaterialFractureProfile profile = MaterialFractureProfile.FromMaterial(body.Material);
            float maxImpactSpeed = 0.0f;
            int bodyContacts = 0;

            if (activeWorld == null)
            {
                // Ground-plane OBB corner contacts
                for (int c = 0; c < 8; c++)
                {
                    Vector3 localCorner = new Vector3(
                        (c & 1) == 0 ? -body.HalfExtents.X : body.HalfExtents.X,
                        (c & 2) == 0 ? -body.HalfExtents.Y : body.HalfExtents.Y,
                        (c & 4) == 0 ? -body.HalfExtents.Z : body.HalfExtents.Z);
                    Vector3 worldPt = body.Position + Vector3.Transform(localCorner, body.Orientation);
                    float pen = _groundPlaneY - worldPt.Y;
                    if (pen > 0.0f)
                    {
                        _bodySupported[i] = true;
                        float vn = Vector3.Dot(body.Velocity + Vector3.Cross(body.AngularVelocity, worldPt - body.Position), Vector3.UnitY);
                        if (vn < 0.0f) maxImpactSpeed = MathF.Max(maxImpactSpeed, -vn);
                        if (bodyContacts < 4)
                        {
                            AddContact(i, -1, worldPt, Vector3.UnitY, pen, profile.Restitution, profile.Friction);
                            bodyContacts++;
                        }
                    }
                }
            }
            else
            {
                // Evaluate center + 8 OBB corners against SmoothVoxelSdfEvaluator + architectural solid AABBs
                for (int s = 0; s < 9; s++)
                {
                    Vector3 localPt;
                    if (s == 0)
                    {
                        localPt = Vector3.Zero;
                    }
                    else
                    {
                        int c = s - 1;
                        localPt = new Vector3(
                            (c & 1) == 0 ? -body.HalfExtents.X : body.HalfExtents.X,
                            (c & 2) == 0 ? -body.HalfExtents.Y : body.HalfExtents.Y,
                            (c & 4) == 0 ? -body.HalfExtents.Z : body.HalfExtents.Z);
                    }

                    Vector3 worldPt = body.Position + Vector3.Transform(localPt, body.Orientation);
                    if (TrySampleWorldPointSdf(activeWorld, strat, worldPt, out float pen, out Vector3 normal))
                    {
                        if (normal.Y > 0.25f) _bodySupported[i] = true;
                        float vn = Vector3.Dot(body.Velocity + Vector3.Cross(body.AngularVelocity, worldPt - body.Position), normal);
                        if (vn < 0.0f) maxImpactSpeed = MathF.Max(maxImpactSpeed, -vn);

                        if (bodyContacts < 4 || s == 0)
                        {
                            AddContact(i, -1, worldPt, normal, pen, profile.Restitution, profile.Friction);
                            bodyContacts++;
                        }
                    }
                }
            }

            if (bodyContacts > 0 && maxImpactSpeed > 0.35f)
            {
                TotalTerrainBounces++;
                TryShatterBodyOnImpact(ref body, maxImpactSpeed);
            }
        }
    }

    private void GenerateBodyBodyContacts()
    {
        for (int i = 0; i < _bodyCount; i++)
        {
            ref var a = ref _bodies[i];
            if (!a.IsActive || a.IsStaticAnchor || a.IsSupportedByGraph || a.IsSleeping) continue;

            float radA = a.HalfExtents.Length();
            MaterialFractureProfile profA = MaterialFractureProfile.FromMaterial(a.Material);

            // Check against all large bodies + small bodies in nearby cells
            for (int l = 0; l < _largeBodyCount; l++)
            {
                int j = _largeBodyIndices[l];
                if (j == i) continue;
                ref var b = ref _bodies[j];
                if (!b.IsActive) continue;
                bool bMovable = !b.IsStaticAnchor && !b.IsSupportedByGraph && !b.IsSleeping;
                if (bMovable && j < i) continue;

                CheckAndEmitBodyPair(i, ref a, radA, profA, j, ref b);
            }

            int cx = (int)MathF.Floor(a.Position.X);
            int cy = (int)MathF.Floor(a.Position.Y);
            int cz = (int)MathF.Floor(a.Position.Z);
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int cur = _hashHeads[HashCell(cx + dx, cy + dy, cz + dz)];
                        while (cur >= 0)
                        {
                            if (cur < _bodies.Capacity)
                            {
                                int j = cur;
                                if (j != i)
                                {
                                    ref var b = ref _bodies[j];
                                    float maxB = MathF.Max(b.HalfExtents.X, MathF.Max(b.HalfExtents.Y, b.HalfExtents.Z));
                                    if (maxB <= 0.45f)
                                    {
                                        bool bMovable = !b.IsStaticAnchor && !b.IsSupportedByGraph && !b.IsSleeping;
                                        if (!bMovable || j > i)
                                        {
                                            CheckAndEmitBodyPair(i, ref a, radA, profA, j, ref b);
                                        }
                                    }
                                }
                            }
                            cur = _hashNext[cur];
                        }
                    }
                }
            }
        }
    }

    private bool HasIntactOrHingeJoint(int bodyA, int bodyB)
    {
        for (int j = 0; j < _jointCount; j++)
        {
            ref readonly var jt = ref _joints[j];
            if ((jt.BodyA == bodyA && jt.BodyB == bodyB) || (jt.BodyA == bodyB && jt.BodyB == bodyA))
            {
                if (!jt.IsBroken || jt.Type == StructuralJointType.Hinge)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private void CheckAndEmitBodyPair(
        int i, ref StructuralBody a, float radA, in MaterialFractureProfile profA,
        int j, ref StructuralBody b)
    {
        if (HasIntactOrHingeJoint(i, j)) return;

        float radB = b.HalfExtents.Length();
        float maxDist = radA + radB;
        if (Vector3.DistanceSquared(a.Position, b.Position) > maxDist * maxDist) return;

        Vector3 d = a.Position - b.Position;
        Span<Vector3> ax = stackalloc Vector3[3];
        Span<Vector3> bx = stackalloc Vector3[3];
        ax[0] = Vector3.Transform(Vector3.UnitX, a.Orientation);
        ax[1] = Vector3.Transform(Vector3.UnitY, a.Orientation);
        ax[2] = Vector3.Transform(Vector3.UnitZ, a.Orientation);
        bx[0] = Vector3.Transform(Vector3.UnitX, b.Orientation);
        bx[1] = Vector3.Transform(Vector3.UnitY, b.Orientation);
        bx[2] = Vector3.Transform(Vector3.UnitZ, b.Orientation);

        float bestPen = float.MaxValue;
        Vector3 bestNormal = Vector3.UnitY;
        int bestAxisKind = -1;

        // 1. Test A's 3 face axes (0..2)
        for (int k = 0; k < 3; k++)
        {
            if (!TestSatAxis(ax[k], d, ax, a.HalfExtents, bx, b.HalfExtents, out Vector3 n, out float pen))
                return;
            if (pen < bestPen)
            {
                bestPen = pen;
                bestNormal = n;
                bestAxisKind = k;
            }
        }

        // 2. Test B's 3 face axes (3..5)
        for (int k = 0; k < 3; k++)
        {
            if (!TestSatAxis(bx[k], d, ax, a.HalfExtents, bx, b.HalfExtents, out Vector3 n, out float pen))
                return;
            if (pen < bestPen)
            {
                bestPen = pen;
                bestNormal = n;
                bestAxisKind = 3 + k;
            }
        }

        // 3. Test 9 edge-edge cross axes (with slight face-axis preference so flat stacks stay face-to-face)
        int edgeBestA = 0, edgeBestB = 0;
        for (int u = 0; u < 3; u++)
        {
            for (int v = 0; v < 3; v++)
            {
                Vector3 cross = Vector3.Cross(ax[u], bx[v]);
                float lenSq = cross.LengthSquared();
                if (lenSq < 1e-5f) continue;
                Vector3 axis = cross / MathF.Sqrt(lenSq);
                if (!TestSatAxis(axis, d, ax, a.HalfExtents, bx, b.HalfExtents, out Vector3 n, out float pen))
                    return;
                if (pen * 1.02f < bestPen)
                {
                    bestPen = pen;
                    bestNormal = n;
                    bestAxisKind = 6 + u * 3 + v;
                    edgeBestA = u;
                    edgeBestB = v;
                }
            }
        }

        if (bestAxisKind < 0 || bestPen <= 0.0f) return;

        MaterialFractureProfile profB = MaterialFractureProfile.FromMaterial(b.Material);
        float rest = MathF.Min(profA.Restitution, profB.Restitution);
        float fric = MathF.Sqrt(profA.Friction * profB.Friction);

        int emitted = 0;
        if (bestAxisKind < 6)
        {
            bool aOwnsRef = bestAxisKind < 3;
            int refAxisIdx = aOwnsRef ? bestAxisKind : (bestAxisKind - 3);
            Vector3 refNormal = aOwnsRef ? -bestNormal : bestNormal;

            Vector3 refCenter = aOwnsRef ? a.Position : b.Position;
            Vector3 refHalf = aOwnsRef ? a.HalfExtents : b.HalfExtents;
            Span<Vector3> refAxes = aOwnsRef ? ax : bx;

            Vector3 incCenter = aOwnsRef ? b.Position : a.Position;
            Vector3 incHalf = aOwnsRef ? b.HalfExtents : a.HalfExtents;
            Span<Vector3> incAxes = aOwnsRef ? bx : ax;

            // Select incident face most anti-parallel to refNormal
            int incAxisIdx = 0;
            float bestDot = float.MaxValue;
            float incSign = 1.0f;
            for (int k = 0; k < 3; k++)
            {
                float dot = Vector3.Dot(incAxes[k], refNormal);
                if (dot < bestDot) { bestDot = dot; incAxisIdx = k; incSign = 1.0f; }
                if (-dot < bestDot) { bestDot = -dot; incAxisIdx = k; incSign = -1.0f; }
            }

            int incU = (incAxisIdx + 1) % 3;
            int incV = (incAxisIdx + 2) % 3;
            float incExtentD = GetComponent(incHalf, incAxisIdx);
            float incExtentU = GetComponent(incHalf, incU);
            float incExtentV = GetComponent(incHalf, incV);

            Vector3 incFaceCenter = incCenter + incAxes[incAxisIdx] * (incSign * incExtentD);
            Vector3 uVec = incAxes[incU] * incExtentU;
            Vector3 vVec = incAxes[incV] * incExtentV;

            Span<Vector3> polyA = stackalloc Vector3[8];
            Span<Vector3> polyB = stackalloc Vector3[8];
            polyA[0] = incFaceCenter - uVec - vVec;
            polyA[1] = incFaceCenter + uVec - vVec;
            polyA[2] = incFaceCenter + uVec + vVec;
            polyA[3] = incFaceCenter - uVec + vVec;
            int count = 4;

            // Clip incident face against the 4 side planes of the reference face
            int refU = (refAxisIdx + 1) % 3;
            int refV = (refAxisIdx + 2) % 3;
            float refExtentD = GetComponent(refHalf, refAxisIdx);
            float refExtentU = GetComponent(refHalf, refU);
            float refExtentV = GetComponent(refHalf, refV);

            const float clipSlop = 0.002f;
            count = ClipPolyAgainstPlane(polyA, count, polyB, refAxes[refU], Vector3.Dot(refCenter, refAxes[refU]) + refExtentU + clipSlop);
            if (count > 0) count = ClipPolyAgainstPlane(polyB, count, polyA, -refAxes[refU], -Vector3.Dot(refCenter, refAxes[refU]) + refExtentU + clipSlop);
            if (count > 0) count = ClipPolyAgainstPlane(polyA, count, polyB, refAxes[refV], Vector3.Dot(refCenter, refAxes[refV]) + refExtentV + clipSlop);
            if (count > 0) count = ClipPolyAgainstPlane(polyB, count, polyA, -refAxes[refV], -Vector3.Dot(refCenter, refAxes[refV]) + refExtentV + clipSlop);

            Vector3 refFaceCenter = refCenter + refNormal * refExtentD;
            for (int pIdx = 0; pIdx < count && emitted < 4; pIdx++)
            {
                Vector3 pt = polyA[pIdx];
                float depth = Vector3.Dot(refFaceCenter - pt, refNormal);
                if (depth > 0.0f)
                {
                    AddContact(i, j, pt, bestNormal, depth, rest, fric);
                    emitted++;
                }
            }
        }
        else
        {
            // Edge-edge closest point approximation
            Vector3 pA = a.Position;
            Vector3 pB = b.Position;
            for (int k = 0; k < 3; k++)
            {
                if (k != edgeBestA) pA += ax[k] * (Vector3.Dot(ax[k], -bestNormal) >= 0f ? GetComponent(a.HalfExtents, k) : -GetComponent(a.HalfExtents, k));
                if (k != edgeBestB) pB += bx[k] * (Vector3.Dot(bx[k], bestNormal) >= 0f ? GetComponent(b.HalfExtents, k) : -GetComponent(b.HalfExtents, k));
            }
            Vector3 edgePt = ClosestMidpointBetweenSegments(
                pA - ax[edgeBestA] * GetComponent(a.HalfExtents, edgeBestA),
                pA + ax[edgeBestA] * GetComponent(a.HalfExtents, edgeBestA),
                pB - bx[edgeBestB] * GetComponent(b.HalfExtents, edgeBestB),
                pB + bx[edgeBestB] * GetComponent(b.HalfExtents, edgeBestB));
            AddContact(i, j, edgePt, bestNormal, bestPen, rest, fric);
            emitted = 1;
        }

        if (emitted == 0)
        {
            AddContact(i, j, (a.Position + b.Position) * 0.5f, bestNormal, bestPen, rest, fric);
        }

        MarkPairSupportAndWake(i, j, ref a, ref b, bestNormal);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TestSatAxis(
        Vector3 axis,
        Vector3 d,
        ReadOnlySpan<Vector3> ax, Vector3 halfA,
        ReadOnlySpan<Vector3> bx, Vector3 halfB,
        out Vector3 normalBtoA,
        out float penetration)
    {
        normalBtoA = Vector3.Dot(d, axis) >= 0.0f ? axis : -axis;
        float rA = MathF.Abs(Vector3.Dot(normalBtoA, ax[0])) * halfA.X +
                   MathF.Abs(Vector3.Dot(normalBtoA, ax[1])) * halfA.Y +
                   MathF.Abs(Vector3.Dot(normalBtoA, ax[2])) * halfA.Z;
        float rB = MathF.Abs(Vector3.Dot(normalBtoA, bx[0])) * halfB.X +
                   MathF.Abs(Vector3.Dot(normalBtoA, bx[1])) * halfB.Y +
                   MathF.Abs(Vector3.Dot(normalBtoA, bx[2])) * halfB.Z;
        float dist = Vector3.Dot(d, normalBtoA);
        penetration = (rA + rB) - dist;
        return penetration > 0.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetComponent(Vector3 v, int idx) => idx == 0 ? v.X : (idx == 1 ? v.Y : v.Z);

    private static int ClipPolyAgainstPlane(
        ReadOnlySpan<Vector3> input,
        int inputCount,
        Span<Vector3> output,
        Vector3 planeNormal,
        float planeDist)
    {
        if (inputCount <= 0) return 0;
        int outCount = 0;
        Vector3 prev = input[inputCount - 1];
        float prevDist = Vector3.Dot(prev, planeNormal) - planeDist;

        for (int idx = 0; idx < inputCount; idx++)
        {
            Vector3 curr = input[idx];
            float currDist = Vector3.Dot(curr, planeNormal) - planeDist;

            if (currDist <= 0.0f)
            {
                if (prevDist > 0.0f && outCount < output.Length)
                {
                    float t = prevDist / MathF.Max(1e-6f, prevDist - currDist);
                    output[outCount++] = prev + (curr - prev) * t;
                }
                if (outCount < output.Length)
                {
                    output[outCount++] = curr;
                }
            }
            else if (prevDist <= 0.0f && outCount < output.Length)
            {
                float t = prevDist / MathF.Max(1e-6f, prevDist - currDist);
                output[outCount++] = prev + (curr - prev) * t;
            }

            prev = curr;
            prevDist = currDist;
        }
        return outCount;
    }

    private static Vector3 ClosestMidpointBetweenSegments(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
    {
        Vector3 d1 = q1 - p1;
        Vector3 d2 = q2 - p2;
        Vector3 r = p1 - p2;
        float a = Vector3.Dot(d1, d1);
        float e = Vector3.Dot(d2, d2);
        float f = Vector3.Dot(d2, r);
        float s, t;

        if (a <= 1e-6f && e <= 1e-6f) return (p1 + p2) * 0.5f;
        if (a <= 1e-6f)
        {
            s = 0.0f;
            t = Math.Clamp(f / e, 0.0f, 1.0f);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-6f)
            {
                t = 0.0f;
                s = Math.Clamp(-c / a, 0.0f, 1.0f);
            }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denom = a * e - b * b;
                s = denom != 0.0f ? Math.Clamp((b * f - c * e) / denom, 0.0f, 1.0f) : 0.0f;
                t = (b * s + f) / e;
                if (t < 0.0f) { t = 0.0f; s = Math.Clamp(-c / a, 0.0f, 1.0f); }
                else if (t > 1.0f) { t = 1.0f; s = Math.Clamp((b - c) / a, 0.0f, 1.0f); }
            }
        }
        return ((p1 + d1 * s) + (p2 + d2 * t)) * 0.5f;
    }

    private void MarkPairSupportAndWake(int i, int j, ref StructuralBody a, ref StructuralBody b, Vector3 normalBtoA)
    {
        if (normalBtoA.Y > 0.35f) _bodySupported[i] = true;
        if (normalBtoA.Y < -0.35f) _bodySupported[j] = true;
        if (b.IsSleeping && !b.IsStaticAnchor && a.Velocity.LengthSquared() > 0.12f)
        {
            b.IsSleeping = false;
            b.SleepTicks = 0;
        }
    }

    private void GenerateDebrisTerrainContacts(IVoxelVolume? activeWorld, GeologicalStratigraphyGenerator? strat)
    {
        int bodySlotCap = _bodies.Capacity;
        for (int d = 0; d < _debris.Length; d++)
        {
            ref var p = ref _debris[d];
            if (!p.IsActive || p.IsSleeping) continue;

            MaterialFractureProfile profile = MaterialFractureProfile.FromMaterial(p.Material);
            float effHalfY = ComputeDirectionalRadius(p.HalfExtents, p.Orientation, Vector3.UnitY);

            if (activeWorld == null)
            {
                float pen = _groundPlaneY - (p.Position.Y - effHalfY);
                if (pen > 0.0f)
                {
                    _debrisSupported[d] = true;
                    float vn = -p.Velocity.Y;
                    if (vn > _debrisPeakImpactSpeed[d]) _debrisPeakImpactSpeed[d] = vn;
                    AddContact(bodySlotCap + d, -1, p.Position - Vector3.UnitY * effHalfY, Vector3.UnitY, pen, profile.Restitution, profile.Friction);
                }
            }
            else
            {
                Vector3 supportPt = p.Position - Vector3.UnitY * effHalfY;
                if (MayTouchWorldSolid(activeWorld, strat, supportPt) &&
                    TrySampleWorldPointSdf(activeWorld, strat, supportPt, out float pen, out Vector3 normal))
                {
                    if (normal.Y > 0.25f) _debrisSupported[d] = true;
                    float vn = -Vector3.Dot(p.Velocity, normal);
                    if (vn > _debrisPeakImpactSpeed[d]) _debrisPeakImpactSpeed[d] = vn;
                    AddContact(bodySlotCap + d, -1, supportPt, normal, pen, profile.Restitution, profile.Friction);
                }
                else if (MayTouchWorldSolid(activeWorld, strat, p.Position) &&
                         TrySampleWorldPointSdf(activeWorld, strat, p.Position, out float penC, out Vector3 normalC))
                {
                    if (normalC.Y > 0.25f) _debrisSupported[d] = true;
                    float dirR = ComputeDirectionalRadius(p.HalfExtents, p.Orientation, normalC);
                    float vn = -Vector3.Dot(p.Velocity, normalC);
                    if (vn > _debrisPeakImpactSpeed[d]) _debrisPeakImpactSpeed[d] = vn;
                    AddContact(bodySlotCap + d, -1, p.Position, normalC, penC + dirR, profile.Restitution, profile.Friction);
                }

                // Horizontal leading-edge probe so debris bounces cleanly off 1-voxel walls without tunneling
                float horizSpeedSq = p.Velocity.X * p.Velocity.X + p.Velocity.Z * p.Velocity.Z;
                if (horizSpeedSq > 0.04f)
                {
                    Vector3 horizDir = new Vector3(p.Velocity.X, 0.0f, p.Velocity.Z) / MathF.Sqrt(horizSpeedSq);
                    float horizR = ComputeDirectionalRadius(p.HalfExtents, p.Orientation, horizDir);
                    Vector3 edgePt = p.Position + horizDir * horizR;
                    if (MayTouchWorldSolid(activeWorld, strat, edgePt) &&
                        TrySampleWorldPointSdf(activeWorld, strat, edgePt, out float penH, out Vector3 normalH))
                    {
                        float vn = -Vector3.Dot(p.Velocity, normalH);
                        if (vn > _debrisPeakImpactSpeed[d]) _debrisPeakImpactSpeed[d] = vn;
                        AddContact(bodySlotCap + d, -1, edgePt, normalH, penH, profile.Restitution, profile.Friction);
                    }
                }
            }
        }
    }

    private void GenerateDebrisBodyContacts()
    {
        int bodySlotCap = _bodies.Capacity;
        for (int d = 0; d < _debris.Length; d++)
        {
            ref var p = ref _debris[d];
            if (!p.IsActive || p.IsSleeping) continue;

            float radD = p.HalfExtents.Length();
            MaterialFractureProfile profD = MaterialFractureProfile.FromMaterial(p.Material);

            for (int l = 0; l < _largeBodyCount; l++)
            {
                int bIdx = _largeBodyIndices[l];
                CheckAndEmitDebrisBody(d, ref p, radD, profD, bIdx, bodySlotCap);
            }

            int cx = (int)MathF.Floor(p.Position.X);
            int cy = (int)MathF.Floor(p.Position.Y);
            int cz = (int)MathF.Floor(p.Position.Z);
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int cur = _hashHeads[HashCell(cx + dx, cy + dy, cz + dz)];
                        while (cur >= 0)
                        {
                            if (cur < bodySlotCap)
                            {
                                ref readonly var b = ref _bodies[cur];
                                float maxB = MathF.Max(b.HalfExtents.X, MathF.Max(b.HalfExtents.Y, b.HalfExtents.Z));
                                if (maxB <= 0.45f)
                                {
                                    CheckAndEmitDebrisBody(d, ref p, radD, profD, cur, bodySlotCap);
                                }
                            }
                            cur = _hashNext[cur];
                        }
                    }
                }
            }
        }
    }

    private void CheckAndEmitDebrisBody(
        int d, ref MicroDebrisParticle p, float radD, in MaterialFractureProfile profD,
        int bIdx, int bodySlotCap)
    {
        ref var b = ref _bodies[bIdx];
        if (!b.IsActive) return;

        float maxDist = b.HalfExtents.Length() + radD;
        if (Vector3.DistanceSquared(p.Position, b.Position) > maxDist * maxDist) return;

        Quaternion invB = Quaternion.Conjugate(b.Orientation);
        Vector3 localP = Vector3.Transform(p.Position - b.Position, invB);

        // Closest point / SDF expanded by debris directional radius
        Vector3 q = new Vector3(
            MathF.Abs(localP.X) - b.HalfExtents.X,
            MathF.Abs(localP.Y) - b.HalfExtents.Y,
            MathF.Abs(localP.Z) - b.HalfExtents.Z);
        float outsideDist = new Vector3(MathF.Max(q.X, 0f), MathF.Max(q.Y, 0f), MathF.Max(q.Z, 0f)).Length();
        float insideDist = MathF.Min(MathF.Max(q.X, MathF.Max(q.Y, q.Z)), 0f);
        float signedDist = outsideDist + insideDist;

        Vector3 localNormal;
        if (outsideDist > 1e-5f)
        {
            localNormal = new Vector3(
                q.X > 0f ? MathF.Sign(localP.X) * q.X : 0f,
                q.Y > 0f ? MathF.Sign(localP.Y) * q.Y : 0f,
                q.Z > 0f ? MathF.Sign(localP.Z) * q.Z : 0f) / outsideDist;
        }
        else if (q.X >= q.Y && q.X >= q.Z)
        {
            localNormal = new Vector3(localP.X >= 0f ? 1f : -1f, 0f, 0f);
        }
        else if (q.Y >= q.Z)
        {
            localNormal = new Vector3(0f, localP.Y >= 0f ? 1f : -1f, 0f);
        }
        else
        {
            localNormal = new Vector3(0f, 0f, localP.Z >= 0f ? 1f : -1f);
        }

        Vector3 worldN = SafeNormalize(Vector3.Transform(localNormal, b.Orientation), Vector3.UnitY);
        float dirR = ComputeDirectionalRadius(p.HalfExtents, p.Orientation, worldN);
        float pen = dirR - signedDist;
        if (pen <= 0.0f) return;

        MaterialFractureProfile profB = MaterialFractureProfile.FromMaterial(b.Material);
        float rest = MathF.Min(profD.Restitution, profB.Restitution);
        float fric = MathF.Sqrt(profD.Friction * profB.Friction);

        AddContact(bodySlotCap + d, bIdx, p.Position - worldN * dirR, worldN, pen, rest, fric);
        if (worldN.Y > 0.35f) _debrisSupported[d] = true;

        float relApproach = -Vector3.Dot(p.Velocity - b.Velocity, worldN);
        if (relApproach > _debrisPeakImpactSpeed[d]) _debrisPeakImpactSpeed[d] = relApproach;

        if (b.IsSleeping && !b.IsStaticAnchor && p.Velocity.LengthSquared() > 0.16f)
        {
            b.IsSleeping = false;
            b.SleepTicks = 0;
        }
    }

    private void GenerateDebrisDebrisAndReclumpContacts()
    {
        int bodySlotCap = _bodies.Capacity;
        for (int d = 0; d < _debris.Length; d++)
        {
            ref var p1 = ref _debris[d];
            if (!p1.IsActive || p1.IsSleeping) continue;

            float maxR1 = MathF.Max(p1.HalfExtents.X, MathF.Max(p1.HalfExtents.Y, p1.HalfExtents.Z));
            int minCx = (int)MathF.Floor(p1.Position.X - maxR1 - 0.12f);
            int maxCx = (int)MathF.Floor(p1.Position.X + maxR1 + 0.12f);
            int minCy = (int)MathF.Floor(p1.Position.Y - maxR1 - 0.12f);
            int maxCy = (int)MathF.Floor(p1.Position.Y + maxR1 + 0.12f);
            int minCz = (int)MathF.Floor(p1.Position.Z - maxR1 - 0.12f);
            int maxCz = (int)MathF.Floor(p1.Position.Z + maxR1 + 0.12f);

            MaterialFractureProfile prof1 = MaterialFractureProfile.FromMaterial(p1.Material);

            for (int cz = minCz; cz <= maxCz; cz++)
            {
                for (int cy = minCy; cy <= maxCy; cy++)
                {
                    for (int cx = minCx; cx <= maxCx; cx++)
                    {
                        int cur = _hashHeads[HashCell(cx, cy, cz)];
                        while (cur >= 0)
                        {
                            if (cur >= bodySlotCap)
                            {
                                int d2 = cur - bodySlotCap;
                                if (d2 != d)
                                {
                                    ref var p2 = ref _debris[d2];
                                    if (p2.IsActive && (p2.IsSleeping || d2 > d))
                                    {
                                        Vector3 delta = p1.Position - p2.Position;
                                        float distSq = delta.LengthSquared();
                                        float boundSum = p1.HalfExtents.Length() + p2.HalfExtents.Length();
                                        if (distSq <= boundSum * boundSum)
                                        {
                                            float dist = MathF.Sqrt(distSq);
                                            Vector3 n = dist > 1e-5f ? (delta / dist) : Vector3.UnitY;
                                            float r1 = ComputeDirectionalRadius(p1.HalfExtents, p1.Orientation, n);
                                            float r2 = ComputeDirectionalRadius(p2.HalfExtents, p2.Orientation, n);
                                            float pen = (r1 + r2) - dist;

                                            if (pen > 0.0f)
                                            {
                                                // PlasticClump Mud/Clay Re-Clumping check
                                                if (p1.ShapeKind == DebrisFractureShape.PlasticClump &&
                                                    p2.ShapeKind == DebrisFractureShape.PlasticClump &&
                                                    ArePlasticClumpsCompatible(p1.Material, p2.Material))
                                                {
                                                    float relSpeed = (p1.Velocity - p2.Velocity).Length();
                                                    if (relSpeed < prof1.PlasticYieldThreshold &&
                                                        p1.HalfExtents.LengthSquared() < 0.55f &&
                                                        p2.HalfExtents.LengthSquared() < 0.55f)
                                                    {
                                                        MergePlasticClumps(d, ref p1, d2, ref p2);
                                                        if (!p1.IsActive) break;
                                                        cur = _hashNext[cur];
                                                        continue;
                                                    }
                                                }

                                                MaterialFractureProfile prof2 = MaterialFractureProfile.FromMaterial(p2.Material);
                                                float rest = MathF.Min(prof1.Restitution, prof2.Restitution);
                                                float fric = MathF.Sqrt(prof1.Friction * prof2.Friction);

                                                AddContact(bodySlotCap + d, bodySlotCap + d2, p2.Position + n * r2, n, pen, rest, fric);

                                                float relVn = -Vector3.Dot(p1.Velocity - p2.Velocity, n);
                                                if (relVn > _debrisPeakImpactSpeed[d]) _debrisPeakImpactSpeed[d] = relVn;
                                                if (relVn > _debrisPeakImpactSpeed[d2]) _debrisPeakImpactSpeed[d2] = relVn;

                                                if (n.Y > 0.35f && (p2.IsSleeping || _debrisSupported[d2]))
                                                    _debrisSupported[d] = true;
                                                if (n.Y < -0.35f && _debrisSupported[d])
                                                    _debrisSupported[d2] = true;

                                                if (p2.IsSleeping && relVn > 0.35f)
                                                {
                                                    p2.IsSleeping = false;
                                                    p2.SleepTicks = 0;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                            cur = _hashNext[cur];
                        }
                        if (!p1.IsActive) break;
                    }
                    if (!p1.IsActive) break;
                }
                if (!p1.IsActive) break;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ArePlasticClumpsCompatible(MaterialId a, MaterialId b) =>
        a == b || (MaterialRegistry.GetCategory(a) == MaterialCategory.Soil && MaterialRegistry.GetCategory(b) == MaterialCategory.Soil);

    private void MergePlasticClumps(int idxA, ref MicroDebrisParticle a, int idxB, ref MicroDebrisParticle b)
    {
        bool aLarger = a.MassKg >= b.MassKg;
        ref MicroDebrisParticle dst = ref (aLarger ? ref a : ref b);
        ref MicroDebrisParticle src = ref (aLarger ? ref b : ref a);

        float mDst = MathF.Max(0.05f, dst.MassKg);
        float mSrc = MathF.Max(0.05f, src.MassKg);
        float mTotal = mDst + mSrc;

        float volScale = MathF.Cbrt(mTotal / mDst);
        Vector3 newHalf = dst.HalfExtents * volScale;
        const float maxHalf = 0.45f;
        newHalf = Vector3.Clamp(newHalf, new Vector3(0.01f), new Vector3(maxHalf));

        dst.Position = (dst.Position * mDst + src.Position * mSrc) / mTotal;
        dst.Velocity = (dst.Velocity * mDst + src.Velocity * mSrc) / mTotal;
        dst.AngularVelocity *= 0.5f;
        dst.HalfExtents = newHalf;
        dst.ScaleMeters = MathF.Max(newHalf.X, MathF.Max(newHalf.Y, newHalf.Z)) * 2.0f;
        dst.MassKg = mTotal;
        dst.CompressionStrain01 = Math.Clamp(dst.CompressionStrain01 + 0.18f, 0.0f, 1.0f);
        dst.SleepTicks = 0;
        dst.IsSleeping = false;

        src.IsActive = false;
        src.IsSleeping = false;
        TotalDebrisMergedCount++;
    }

    private void AddContact(
        int slotA,
        int slotB,
        Vector3 contactPoint,
        Vector3 normal,
        float penetration,
        float restitution,
        float friction)
    {
        if (_contactCount >= _contacts.Length) return;
        if (penetration <= 0.0f || !IsFinite(normal) || !IsFinite(contactPoint)) return;

        Vector3 n = SafeNormalize(normal, Vector3.UnitY);
        ComputeTangentBasis(n, out Vector3 t1, out Vector3 t2);

        _contacts[_contactCount++] = new ContactConstraint
        {
            SlotA = slotA,
            SlotB = slotB,
            ContactPoint = contactPoint,
            Normal = n,
            Penetration = Math.Clamp(penetration, 0.0f, 0.5f),
            Restitution = Math.Clamp(restitution, 0.0f, 0.9f),
            Friction = Math.Clamp(friction, 0.0f, 1.5f),
            NormalImpulseSum = 0.0f,
            TangentImpulseSum1 = 0.0f,
            TangentImpulseSum2 = 0.0f,
            Tangent1 = t1,
            Tangent2 = t2
        };
    }

    private void SolvePgsConstraints(int iterations)
    {
        if (_contactCount <= 0) return;

        const float slop = 0.005f;
        const float baumgarteBeta = 0.20f;
        int bodySlotCap = _bodies.Capacity;

        for (int iter = 0; iter < iterations; iter++)
        {
            for (int cIdx = 0; cIdx < _contactCount; cIdx++)
            {
                ref var c = ref _contacts[cIdx];

                GetSlotKinematics(c.SlotA, bodySlotCap, out Vector3 posA, out Vector3 velA, out Vector3 angA, out Quaternion oriA, out float invMassA, out Vector3 invIA);
                GetSlotKinematics(c.SlotB, bodySlotCap, out Vector3 posB, out Vector3 velB, out Vector3 angB, out Quaternion oriB, out float invMassB, out Vector3 invIB);

                float totalInvMass = invMassA + invMassB;
                if (totalInvMass <= 0.0f) continue;

                Vector3 rA = c.ContactPoint - posA;
                Vector3 rB = c.SlotB >= 0 ? (c.ContactPoint - posB) : Vector3.Zero;

                // 1. Normal impulse
                Vector3 vRel = (velA + Vector3.Cross(angA, rA)) - (velB + Vector3.Cross(angB, rB));
                float vn = Vector3.Dot(vRel, c.Normal);

                float effMassN = ComputeEffectiveMass(invMassA, invIA, oriA, rA, invMassB, invIB, oriB, rB, c.Normal);
                if (effMassN <= 1e-8f) continue;

                float penErr = MathF.Max(0.0f, c.Penetration - slop);
                float baumgarte = (baumgarteBeta / FixedDeltaSeconds) * penErr;
                float bounce = (iter == 0 && vn < -1.0f) ? (-c.Restitution * (vn + 1.0f)) : 0.0f;
                float targetVn = MathF.Max(baumgarte, bounce);

                float dJn = (targetVn - vn) / effMassN;
                float newJn = MathF.Max(0.0f, c.NormalImpulseSum + dJn);
                dJn = newJn - c.NormalImpulseSum;
                c.NormalImpulseSum = newJn;

                Vector3 impN = c.Normal * dJn;
                ApplyImpulseToSlot(c.SlotA, bodySlotCap, impN, rA, invMassA, invIA, oriA, +1.0f);
                ApplyImpulseToSlot(c.SlotB, bodySlotCap, impN, rB, invMassB, invIB, oriB, -1.0f);

                // 2. Coulomb friction cone
                GetSlotKinematics(c.SlotA, bodySlotCap, out _, out velA, out angA, out _, out _, out _);
                GetSlotKinematics(c.SlotB, bodySlotCap, out _, out velB, out angB, out _, out _, out _);
                vRel = (velA + Vector3.Cross(angA, rA)) - (velB + Vector3.Cross(angB, rB));

                float effMassT1 = ComputeEffectiveMass(invMassA, invIA, oriA, rA, invMassB, invIB, oriB, rB, c.Tangent1);
                float effMassT2 = ComputeEffectiveMass(invMassA, invIA, oriA, rA, invMassB, invIB, oriB, rB, c.Tangent2);
                if (effMassT1 <= 1e-8f || effMassT2 <= 1e-8f) continue;

                float dJt1 = -Vector3.Dot(vRel, c.Tangent1) / effMassT1;
                float dJt2 = -Vector3.Dot(vRel, c.Tangent2) / effMassT2;

                float oldJt1 = c.TangentImpulseSum1;
                float oldJt2 = c.TangentImpulseSum2;
                float newJt1 = oldJt1 + dJt1;
                float newJt2 = oldJt2 + dJt2;

                float maxJt = c.Friction * c.NormalImpulseSum;
                float magSq = newJt1 * newJt1 + newJt2 * newJt2;
                if (magSq > maxJt * maxJt && magSq > 1e-12f)
                {
                    float scale = maxJt / MathF.Sqrt(magSq);
                    newJt1 *= scale;
                    newJt2 *= scale;
                }

                c.TangentImpulseSum1 = newJt1;
                c.TangentImpulseSum2 = newJt2;

                Vector3 impT = c.Tangent1 * (newJt1 - oldJt1) + c.Tangent2 * (newJt2 - oldJt2);
                ApplyImpulseToSlot(c.SlotA, bodySlotCap, impT, rA, invMassA, invIA, oriA, +1.0f);
                ApplyImpulseToSlot(c.SlotB, bodySlotCap, impT, rB, invMassB, invIB, oriB, -1.0f);
            }
        }

        // Gentle post-solve position projection to eliminate residual visual clipping
        for (int cIdx = 0; cIdx < _contactCount; cIdx++)
        {
            ref readonly var c = ref _contacts[cIdx];
            if (c.Penetration <= slop) continue;

            float invMassA = GetSlotInvMass(c.SlotA, bodySlotCap);
            float invMassB = GetSlotInvMass(c.SlotB, bodySlotCap);
            float totalInv = invMassA + invMassB;
            if (totalInv <= 0.0f) continue;

            float corr = Math.Clamp((c.Penetration - slop) * 0.25f, 0.0f, 0.14f) / totalInv;
            Vector3 push = c.Normal * corr;
            if (invMassA > 0.0f) ShiftSlotPosition(c.SlotA, bodySlotCap, push * invMassA);
            if (invMassB > 0.0f) ShiftSlotPosition(c.SlotB, bodySlotCap, -push * invMassB);
        }
    }

    private void ProcessBrittleDebrisShatter()
    {
        int len = _debris.Length;
        for (int d = 0; d < len; d++)
        {
            if (_debrisShatteredThisTick[d] != 0) continue;
            ref var p = ref _debris[d];
            if (!p.IsActive || p.ShapeKind != DebrisFractureShape.BrittleShatter) continue;

            float impactV = _debrisPeakImpactSpeed[d];
            if (impactV <= 0.0f) continue;

            MaterialFractureProfile prof = MaterialFractureProfile.FromMaterial(p.Material);
            float impactE = 0.5f * p.MassKg * impactV * impactV;
            if (impactE < prof.BrittleShatterEnergy) continue;
            if (p.MassKg < 0.12f || p.HalfExtents.LengthSquared() < 0.0012f) continue;

            const int shards = 3;
            float shardMass = p.MassKg / shards;
            Vector3 shardHalf = p.HalfExtents * MathF.Cbrt(1.0f / shards);
            float shardScale = MathF.Max(shardHalf.X, MathF.Max(shardHalf.Y, shardHalf.Z)) * 2.0f;
            Vector3 basePos = p.Position;
            Vector3 baseVel = p.Velocity;
            MaterialId mat = p.Material;

            // Reuse current slot for shard 0
            p.MassKg = shardMass;
            p.HalfExtents = shardHalf;
            p.ScaleMeters = shardScale;
            p.Velocity = baseVel * 0.45f + new Vector3(0.8f, 1.1f, 0.0f);
            p.AngularVelocity = new Vector3(8.0f, -6.0f, 5.0f);
            p.SleepTicks = 0;
            p.IsSleeping = false;
            _debrisShatteredThisTick[d] = 1;

            for (int s = 1; s < shards; s++)
            {
                int slot = AllocDebrisSlot();
                float ang = s * 2.094395f;
                Vector3 offset = new Vector3(MathF.Cos(ang) * shardScale, 0.02f, MathF.Sin(ang) * shardScale);
                Vector3 scatter = new Vector3(MathF.Cos(ang) * 1.4f, 1.2f, MathF.Sin(ang) * 1.4f);
                _debris[slot] = new MicroDebrisParticle
                {
                    Position = basePos + offset,
                    Velocity = baseVel * 0.45f + scatter,
                    AngularVelocity = new Vector3(-6.0f, 9.0f, 4.0f),
                    HalfExtents = shardHalf,
                    Orientation = Quaternion.Normalize(p.Orientation * Quaternion.CreateFromYawPitchRoll(ang, 0.4f, -0.3f)),
                    Material = mat,
                    ShapeKind = DebrisFractureShape.BrittleShatter,
                    ScaleMeters = shardScale,
                    MassKg = shardMass,
                    CompressionStrain01 = 0.0f,
                    AgeSeconds = 0.0f,
                    SleepTicks = 0,
                    IsActive = true,
                    IsSleeping = false,
                    WasInFluid = false
                };
                _debrisShatteredThisTick[slot] = 1;
            }

            TotalBrittleShatters++;
        }
    }

    private void UpdateSleepAndCompaction(IVoxelVolume? activeWorld)
    {
        for (int i = 0; i < _bodyCount; i++)
        {
            ref var b = ref _bodies[i];
            if (!b.IsActive || b.IsStaticAnchor || b.IsSupportedByGraph) continue;
            if (b.IsSleeping) continue;

            if (_bodySupported[i])
            {
                b.AngularVelocity *= 0.88f;
                if (b.AngularVelocity.LengthSquared() < 0.0025f) b.AngularVelocity = Vector3.Zero;
            }

            if (_bodySupported[i] && b.Velocity.LengthSquared() <= 0.0225f && b.AngularVelocity.LengthSquared() <= 0.04f)
            {
                if (b.SleepTicks < 255) b.SleepTicks++;
                if (b.SleepTicks >= BodySleepThresholdTicks)
                {
                    b.IsSleeping = true;
                    b.Velocity = Vector3.Zero;
                    b.AngularVelocity = Vector3.Zero;
                }
            }
            else
            {
                b.SleepTicks = 0;
            }
        }

        // Kinetic sieving (Brazil Nut Effect) across active/liquefying rubble columns before sleep/compaction
        ApplyBrazilNutSieving(activeWorld);

        VoxelWorld? vw = activeWorld as VoxelWorld;
        int activeDebris = 0;
        int sleepingDebris = 0;

        for (int d = 0; d < _debris.Length; d++)
        {
            ref var p = ref _debris[d];
            if (!p.IsActive) continue;

            if (!p.IsSleeping)
            {
                MaterialFractureProfile prof = MaterialFractureProfile.FromMaterial(p.Material);
                float sleepSq = prof.SleepSpeedThreshold * prof.SleepSpeedThreshold;
                if (!_debrisSupported[d] && p.Velocity.LengthSquared() <= sleepSq)
                {
                    float effHalfY = ComputeDirectionalRadius(p.HalfExtents, p.Orientation, Vector3.UnitY);
                    if (activeWorld != null)
                    {
                        Vector3 skinPt = p.Position - Vector3.UnitY * (effHalfY + 0.025f);
                        if (IsWorldPointSolidSupport(activeWorld, skinPt))
                        {
                            _debrisSupported[d] = true;
                        }
                    }
                    else if ((p.Position.Y - effHalfY) <= _groundPlaneY + 0.025f)
                    {
                        _debrisSupported[d] = true;
                    }
                }
                if (_debrisSupported[d])
                {
                    float angDamp = Math.Clamp(1.0f - MathF.Max(0.25f, prof.Friction) * 0.26f, 0.74f, 0.935f);
                    p.AngularVelocity *= angDamp;
                    if (p.AngularVelocity.LengthSquared() < 0.01f) p.AngularVelocity = Vector3.Zero;
                }
                if (_debrisSupported[d] && p.Velocity.LengthSquared() <= sleepSq && p.AngularVelocity.LengthSquared() <= 0.35f)
                {
                    if (p.SleepTicks < 255) p.SleepTicks++;
                    if (p.SleepTicks >= DebrisSleepThresholdTicks)
                    {
                        p.IsSleeping = true;
                        p.Velocity = Vector3.Zero;
                        p.AngularVelocity = Vector3.Zero;
                    }
                }
                else
                {
                    p.SleepTicks = 0;
                }
            }

            // Compact settled PlasticClump / accumulated rubble into VoxelWorld when enough mass accumulates in a 1m cell
            if (p.IsSleeping && vw != null && (p.ShapeKind == DebrisFractureShape.PlasticClump || p.AgeSeconds > 3.0f))
            {
                if (TryCompactSettledCell(d, ref p, vw))
                {
                    continue;
                }
            }

            activeDebris++;
            if (p.IsSleeping) sleepingDebris++;
        }

        ActiveDebrisCount = activeDebris;
        SleepingDebrisCount = sleepingDebris;
    }

    private void ApplyBrazilNutSieving(IVoxelVolume? activeWorld)
    {
        int bodySlotCap = _bodies.Capacity;
        Span<int> colIndices = stackalloc int[8];
        Span<GranularCellState> colStates = stackalloc GranularCellState[8];

        for (int d = 0; d < _debris.Length; d++)
        {
            ref var p = ref _debris[d];
            if (!p.IsActive) continue;

            // Activate sieving when debris is liquefying (in/near fluid or wet soil) or recently agitated/collapsing
            bool isWetOrLiquefied = p.WasInFluid || p.ShapeKind == DebrisFractureShape.PlasticClump;
            if (!isWetOrLiquefied && activeWorld != null)
            {
                int wx = (int)MathF.Floor(p.Position.X);
                int wy = (int)MathF.Floor(p.Position.Y);
                int wz = (int)MathF.Floor(p.Position.Z);
                Voxel host = activeWorld.GetVoxel(wx, wy, wz);
                Voxel under = activeWorld.GetVoxel(wx, wy - 1, wz);
                if (host.IsFluid || host.Sliders.MoistureSlider >= 0.55f || under.Sliders.MoistureSlider >= 0.55f)
                {
                    isWetOrLiquefied = true;
                }
            }

            if (!isWetOrLiquefied && p.IsSleeping && p.AgeSeconds > 4.5f) continue;

            int tx = (int)MathF.Floor(p.Position.X);
            int ty = (int)MathF.Floor(p.Position.Y);
            int tz = (int)MathF.Floor(p.Position.Z);

            // Gather debris in this (tx, tz) vertical column across dy in [-1..+1]; process once per column via lowest index
            int count = 0;
            int minIdx = d;
            bool anyMovingOrLiquefied = isWetOrLiquefied || !p.IsSleeping;

            for (int dy = -1; dy <= 1 && count < 8; dy++)
            {
                int cur = _hashHeads[HashCell(tx, ty + dy, tz)];
                while (cur >= 0 && count < 8)
                {
                    if (cur >= bodySlotCap)
                    {
                        int otherIdx = cur - bodySlotCap;
                        ref readonly var other = ref _debris[otherIdx];
                        if (other.IsActive &&
                            (int)MathF.Floor(other.Position.X) == tx &&
                            (int)MathF.Floor(other.Position.Z) == tz &&
                            MathF.Abs(other.Position.Y - p.Position.Y) <= 1.25f)
                        {
                            if (otherIdx < minIdx) minIdx = otherIdx;
                            if (other.WasInFluid || !other.IsSleeping) anyMovingOrLiquefied = true;
                            colIndices[count++] = otherIdx;
                        }
                    }
                    cur = _hashNext[cur];
                }
            }

            if (minIdx != d || count < 2 || !anyMovingOrLiquefied) continue;

            // Sort column indices ascending by Y (0-alloc insertion sort)
            for (int i = 1; i < count; i++)
            {
                int keyIdx = colIndices[i];
                float keyY = _debris[keyIdx].Position.Y;
                int j = i - 1;
                while (j >= 0 && _debris[colIndices[j]].Position.Y > keyY)
                {
                    colIndices[j + 1] = colIndices[j];
                    j--;
                }
                colIndices[j + 1] = keyIdx;
            }

            float sumDiam = 0.0f;
            float sumPacking = 0.0f;
            for (int i = 0; i < count; i++)
            {
                ref readonly var dp = ref _debris[colIndices[i]];
                float diamMm = ComputeDebrisGrainDiameterMm(in dp);
                byte packByte = (byte)Math.Clamp((int)(140 + dp.CompressionStrain01 * 80.0f), 64, 230);
                sumDiam += diamMm;
                sumPacking += packByte / 255.0f;

                colStates[i] = new GranularCellState
                {
                    MaterialId = (ushort)dp.Material,
                    InternalFrictionAngleDeg = 35,
                    GrainPackingFraction = packByte,
                    MeanGrainDiameterMm = diamMm,
                    SegregationDisplacement = 0,
                    Flags = (dp.WasInFluid ? GranularCellFlags.Liquefied : GranularCellFlags.Active) |
                            (dp.IsSleeping ? GranularCellFlags.Settled : GranularCellFlags.None)
                };
            }

            float vibrationalAccelMs2 = isWetOrLiquefied ? 18.5f : 13.5f;
            float meanDiam = sumDiam / count;
            float meanPacking = sumPacking / count;

            Span<GranularCellState> activeCol = colStates.Slice(0, count);
            KineticSievingKernel.StepColumnSegregation(activeCol, vibrationalAccelMs2, FixedDeltaSeconds);

            // Apply physical segregation: rising large rock clasts move upward, finer soil settles below
            for (int i = 0; i < count - 1; i++)
            {
                if (activeCol[i + 1].SegregationDisplacement > 0)
                {
                    int lowerIdx = colIndices[i];
                    int upperIdx = colIndices[i + 1];
                    ref var lowP = ref _debris[lowerIdx];
                    ref var upP = ref _debris[upperIdx];

                    // StepColumnSegregation swapped states if lower had higher segregation velocity than upper;
                    // match the physical particle positions if upper particle is still finer/smaller than lower!
                    float lowDiam = ComputeDebrisGrainDiameterMm(in lowP);
                    float upDiam = ComputeDebrisGrainDiameterMm(in upP);
                    if (lowDiam > upDiam * 1.1f)
                    {
                        float sieveSegregation = KineticSievingKernel.ComputeVerticalSegregationVelocity(
                            lowDiam, meanDiam, vibrationalAccelMs2, meanPacking);

                        float ySwap = lowP.Position.Y;
                        lowP.Position.Y = MathF.Max(ySwap, upP.Position.Y);
                        upP.Position.Y = ySwap;

                        lowP.Velocity.Y = MathF.Max(lowP.Velocity.Y, Math.Clamp(sieveSegregation * 0.25f, 0.08f, 0.85f));
                        upP.Velocity.Y = MathF.Min(upP.Velocity.Y, -0.05f);
                        lowP.IsSleeping = false;
                        lowP.SleepTicks = 0;
                        upP.IsSleeping = false;
                        upP.SleepTicks = 0;
                    }
                }
            }
        }
    }

    private bool TryCompactSettledCell(int d, ref MicroDebrisParticle p, VoxelWorld vw)
    {
        int wx = (int)MathF.Floor(p.Position.X);
        int wy = (int)MathF.Floor(p.Position.Y);
        int wz = (int)MathF.Floor(p.Position.Z);

        // Quick trigger if this clump was compressed via multiple merges, else check spatial hash bucket
        if (p.CompressionStrain01 < 0.35f)
        {
            int countInCell = 0;
            float massInCell = 0.0f;
            int bodySlotCap = _bodies.Capacity;
            int cur = _hashHeads[HashCell(wx, wy, wz)];
            while (cur >= 0)
            {
                if (cur >= bodySlotCap)
                {
                    int otherIdx = cur - bodySlotCap;
                    ref readonly var other = ref _debris[otherIdx];
                    if (other.IsActive && other.IsSleeping &&
                        (int)MathF.Floor(other.Position.X) == wx &&
                        (int)MathF.Floor(other.Position.Y) == wy &&
                        (int)MathF.Floor(other.Position.Z) == wz)
                    {
                        countInCell++;
                        massInCell += other.MassKg;
                        if (countInCell >= 4 || massInCell >= 12.0f) break;
                    }
                }
                cur = _hashNext[cur];
            }

            if (countInCell < 4 && massInCell < 12.0f)
            {
                return false;
            }
        }

        if (!CompactDebrisIntoVoxelWorld(in p, vw))
        {
            return false;
        }

        p.IsActive = false;
        p.IsSleeping = false;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsWorldPointSolidSupport(IVoxelVolume world, Vector3 pt)
    {
        int ix = (int)MathF.Floor(pt.X);
        int iy = (int)MathF.Floor(pt.Y);
        int iz = (int)MathF.Floor(pt.Z);
        if (world.GetVoxel(ix, iy, iz).IsSolid) return true;
        if (world is VoxelWorld vw)
        {
            return SmoothVoxelSdfEvaluator.SampleDensity(vw, vw.Stratigraphy, pt.X, pt.Y, pt.Z) > SmoothVoxelSdfEvaluator.IsoLevel;
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool MayTouchWorldSolid(IVoxelVolume world, GeologicalStratigraphyGenerator? strat, Vector3 pt)
    {
        int ix = (int)MathF.Floor(pt.X);
        int iy = (int)MathF.Floor(pt.Y);
        int iz = (int)MathF.Floor(pt.Z);

        if (!world.GetVoxel(ix, iy, iz).IsAir ||
            !world.GetVoxel(ix, iy - 1, iz).IsAir ||
            !world.GetVoxel(ix, iy + 1, iz).IsAir ||
            !world.GetVoxel(ix - 1, iy, iz).IsAir ||
            !world.GetVoxel(ix + 1, iy, iz).IsAir ||
            !world.GetVoxel(ix, iy, iz - 1).IsAir ||
            !world.GetVoxel(ix, iy, iz + 1).IsAir)
        {
            return true;
        }

        if (strat != null)
        {
            float surfY = strat.GetContinuousSurfaceElevation(ix, iz);
            if (MathF.Abs(pt.Y - surfY) <= 1.8f) return true;
        }

        return false;
    }

    private static bool TrySampleWorldPointSdf(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? strat,
        Vector3 pt,
        out float penetration,
        out Vector3 normal)
    {
        int ix = (int)MathF.Floor(pt.X);
        int iy = (int)MathF.Floor(pt.Y);
        int iz = (int)MathF.Floor(pt.Z);

        // 1. Exact exposed-face voxel box SDF for architectural voxels and thin 1-voxel-thick slabs/walls/bridges
        //    (SmoothVoxelSdfEvaluator treats architectural as -1 and smears 1-voxel-thin structures below their faces).
        Voxel cell = world.GetVoxel(ix, iy, iz);
        if (cell.IsSolid)
        {
            bool isThinSlabOrWall =
                cell.IsArchitectural ||
                !world.GetVoxel(ix, iy - 1, iz).IsSolid ||
                (!world.GetVoxel(ix - 1, iy, iz).IsSolid && !world.GetVoxel(ix + 1, iy, iz).IsSolid) ||
                (!world.GetVoxel(ix, iy, iz - 1).IsSolid && !world.GetVoxel(ix, iy, iz + 1).IsSolid);
            if (isThinSlabOrWall && TryExposedVoxelBoxSdf(world, ix, iy, iz, pt, out penetration, out normal))
            {
                return true;
            }
        }

        // 2. Natural terrain Smooth SDF evaluation (0-byte stackalloc)
        SmoothVoxelSdfEvaluator.SampleDensityAndNormal(world, strat, pt.X, pt.Y, pt.Z, out float density, out Vector3 sdfNormal);
        if (density > SmoothVoxelSdfEvaluator.IsoLevel)
        {
            normal = SafeNormalize(sdfNormal, Vector3.UnitY);
            penetration = Math.Clamp(density * 0.65f, 0.002f, 0.45f);
            return true;
        }

        penetration = 0.0f;
        normal = Vector3.UnitY;
        return false;
    }

    private static bool TryExposedVoxelBoxSdf(
        IVoxelVolume world,
        int ix, int iy, int iz,
        Vector3 pt,
        out float penetration,
        out Vector3 normal)
    {
        float minPen = float.MaxValue;
        Vector3 bestN = Vector3.UnitY;

        if (!world.GetVoxel(ix, iy + 1, iz).IsSolid)
        {
            float p = (iy + 1.0f) - pt.Y;
            if (p > 0.0f && p < minPen) { minPen = p; bestN = Vector3.UnitY; }
        }
        if (!world.GetVoxel(ix, iy - 1, iz).IsSolid)
        {
            float p = pt.Y - iy;
            if (p > 0.0f && p < minPen) { minPen = p; bestN = -Vector3.UnitY; }
        }
        if (!world.GetVoxel(ix + 1, iy, iz).IsSolid)
        {
            float p = (ix + 1.0f) - pt.X;
            if (p > 0.0f && p < minPen) { minPen = p; bestN = Vector3.UnitX; }
        }
        if (!world.GetVoxel(ix - 1, iy, iz).IsSolid)
        {
            float p = pt.X - ix;
            if (p > 0.0f && p < minPen) { minPen = p; bestN = -Vector3.UnitX; }
        }
        if (!world.GetVoxel(ix, iy, iz + 1).IsSolid)
        {
            float p = (iz + 1.0f) - pt.Z;
            if (p > 0.0f && p < minPen) { minPen = p; bestN = Vector3.UnitZ; }
        }
        if (!world.GetVoxel(ix, iy, iz - 1).IsSolid)
        {
            float p = pt.Z - iz;
            if (p > 0.0f && p < minPen) { minPen = p; bestN = -Vector3.UnitZ; }
        }

        if (minPen < float.MaxValue)
        {
            penetration = Math.Clamp(minPen, 0.001f, 0.5f);
            normal = bestN;
            return true;
        }

        // Completely interior solid voxel: push upward toward surface
        penetration = 0.5f;
        normal = Vector3.UnitY;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryBoxSdfContact(Vector3 localPt, Vector3 halfExtents, out float penetration, out Vector3 localNormal)
    {
        float dx = halfExtents.X - MathF.Abs(localPt.X);
        float dy = halfExtents.Y - MathF.Abs(localPt.Y);
        float dz = halfExtents.Z - MathF.Abs(localPt.Z);

        if (dx <= 0.0f || dy <= 0.0f || dz <= 0.0f)
        {
            penetration = 0.0f;
            localNormal = Vector3.UnitY;
            return false;
        }

        if (dy <= dx && dy <= dz)
        {
            penetration = dy;
            localNormal = new Vector3(0.0f, localPt.Y >= 0.0f ? 1.0f : -1.0f, 0.0f);
        }
        else if (dx <= dz)
        {
            penetration = dx;
            localNormal = new Vector3(localPt.X >= 0.0f ? 1.0f : -1.0f, 0.0f, 0.0f);
        }
        else
        {
            penetration = dz;
            localNormal = new Vector3(0.0f, 0.0f, localPt.Z >= 0.0f ? 1.0f : -1.0f);
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeDirectionalRadius(Vector3 halfExtents, Quaternion ori, Vector3 worldDir)
    {
        Vector3 localDir = Vector3.Transform(worldDir, Quaternion.Conjugate(ori));
        return MathF.Abs(localDir.X) * halfExtents.X +
               MathF.Abs(localDir.Y) * halfExtents.Y +
               MathF.Abs(localDir.Z) * halfExtents.Z;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SafeNormalize(Vector3 v, Vector3 fallback)
    {
        if (!IsFinite(v)) return fallback;
        float lenSq = v.LengthSquared();
        if (lenSq < 1e-8f) return fallback;
        return v / MathF.Sqrt(lenSq);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ComputeTangentBasis(Vector3 n, out Vector3 t1, out Vector3 t2)
    {
        Vector3 up = MathF.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        t1 = SafeNormalize(Vector3.Cross(up, n), Vector3.UnitX);
        t2 = SafeNormalize(Vector3.Cross(n, t1), Vector3.UnitZ);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 ComputeInvBoxInertiaLocal(float massKg, Vector3 halfExtents)
    {
        float hx2 = halfExtents.X * halfExtents.X;
        float hy2 = halfExtents.Y * halfExtents.Y;
        float hz2 = halfExtents.Z * halfExtents.Z;
        float minI = massKg * 0.0025f;
        float ix = MathF.Max(minI, (massKg * (hy2 + hz2)) * 0.333333f);
        float iy = MathF.Max(minI, (massKg * (hx2 + hz2)) * 0.333333f);
        float iz = MathF.Max(minI, (massKg * (hx2 + hy2)) * 0.333333f);
        return new Vector3(1.0f / ix, 1.0f / iy, 1.0f / iz);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeEffectiveMass(
        float invMassA, Vector3 invIA, Quaternion oriA, Vector3 rA,
        float invMassB, Vector3 invIB, Quaternion oriB, Vector3 rB,
        Vector3 dir)
    {
        float k = invMassA + invMassB;
        if (invMassA > 0.0f)
        {
            Vector3 rCrossD = Vector3.Cross(rA, dir);
            Vector3 local = Vector3.Transform(rCrossD, Quaternion.Conjugate(oriA));
            Vector3 angWorld = Vector3.Transform(local * invIA, oriA);
            k += Vector3.Dot(dir, Vector3.Cross(angWorld, rA));
        }
        if (invMassB > 0.0f)
        {
            Vector3 rCrossD = Vector3.Cross(rB, dir);
            Vector3 local = Vector3.Transform(rCrossD, Quaternion.Conjugate(oriB));
            Vector3 angWorld = Vector3.Transform(local * invIB, oriB);
            k += Vector3.Dot(dir, Vector3.Cross(angWorld, rB));
        }
        return k;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void GetSlotKinematics(
        int slot,
        int bodySlotCap,
        out Vector3 pos,
        out Vector3 vel,
        out Vector3 angVel,
        out Quaternion ori,
        out float invMass,
        out Vector3 invInertiaLocal)
    {
        if (slot < 0)
        {
            pos = Vector3.Zero;
            vel = Vector3.Zero;
            angVel = Vector3.Zero;
            ori = Quaternion.Identity;
            invMass = 0.0f;
            invInertiaLocal = Vector3.Zero;
            return;
        }

        if (slot < bodySlotCap)
        {
            ref readonly var b = ref _bodies[slot];
            pos = b.Position;
            vel = b.Velocity;
            angVel = b.AngularVelocity;
            ori = b.Orientation;
            if (b.IsStaticAnchor || b.IsSupportedByGraph || b.IsSleeping)
            {
                invMass = 0.0f;
                invInertiaLocal = Vector3.Zero;
            }
            else
            {
                float m = b.EffectiveMassKg;
                invMass = 1.0f / m;
                invInertiaLocal = ComputeInvBoxInertiaLocal(m, b.HalfExtents);
            }
            return;
        }

        int d = slot - bodySlotCap;
        ref readonly var p = ref _debris[d];
        pos = p.Position;
        vel = p.Velocity;
        angVel = p.AngularVelocity;
        ori = p.Orientation;
        if (p.IsSleeping || !p.IsActive)
        {
            invMass = 0.0f;
            invInertiaLocal = Vector3.Zero;
        }
        else
        {
            float m = MathF.Max(0.05f, p.MassKg);
            invMass = 1.0f / m;
            invInertiaLocal = ComputeInvBoxInertiaLocal(m, p.HalfExtents);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float GetSlotInvMass(int slot, int bodySlotCap)
    {
        if (slot < 0) return 0.0f;
        if (slot < bodySlotCap)
        {
            ref readonly var b = ref _bodies[slot];
            return (b.IsStaticAnchor || b.IsSupportedByGraph || b.IsSleeping) ? 0.0f : (1.0f / b.EffectiveMassKg);
        }
        ref readonly var p = ref _debris[slot - bodySlotCap];
        return (p.IsSleeping || !p.IsActive) ? 0.0f : (1.0f / MathF.Max(0.05f, p.MassKg));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ShiftSlotPosition(int slot, int bodySlotCap, Vector3 delta)
    {
        if (!IsFinite(delta)) return;
        if (slot < bodySlotCap)
        {
            _bodies[slot].Position += delta;
        }
        else
        {
            _debris[slot - bodySlotCap].Position += delta;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyImpulseToSlot(
        int slot,
        int bodySlotCap,
        Vector3 impulse,
        Vector3 r,
        float invMass,
        Vector3 invInertiaLocal,
        Quaternion ori,
        float sign)
    {
        if (slot < 0 || invMass <= 0.0f || !IsFinite(impulse)) return;
        Vector3 signedImpulse = impulse * sign;
        Vector3 torque = Vector3.Cross(r, signedImpulse);
        Vector3 localTorque = Vector3.Transform(torque, Quaternion.Conjugate(ori));
        Vector3 dAng = Vector3.Transform(localTorque * invInertiaLocal, ori);

        if (slot < bodySlotCap)
        {
            ref var b = ref _bodies[slot];
            b.Velocity += signedImpulse * invMass;
            b.AngularVelocity += dAng * 0.65f;
            if (!IsFinite(b.Velocity)) b.Velocity = Vector3.Zero;
            if (!IsFinite(b.AngularVelocity)) b.AngularVelocity = Vector3.Zero;
        }
        else
        {
            ref var p = ref _debris[slot - bodySlotCap];
            p.Velocity += signedImpulse * invMass;
            p.AngularVelocity += dAng * 0.45f;
            float angSq = p.AngularVelocity.LengthSquared();
            if (angSq > 625.0f)
            {
                p.AngularVelocity *= 25.0f / MathF.Sqrt(angSq);
            }
            if (!IsFinite(p.Velocity)) p.Velocity = Vector3.Zero;
            if (!IsFinite(p.AngularVelocity)) p.AngularVelocity = Vector3.Zero;
        }
    }
}
