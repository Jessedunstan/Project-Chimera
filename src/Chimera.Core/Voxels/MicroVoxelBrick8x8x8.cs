using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// Unmanaged 64-byte (exact 1 CPU L1 cache line) Teardown-grade 8x8x8 (12.5 cm) micro-voxel occupancy brick.
/// Allocated strictly via Copy-on-Write ONLY for damaged 1m terrain cells or destructible fine-detail structures.
/// Inherits macro MaterialId, TemperatureK, Moisture, and physical sliders from its parent 12-byte 1m Voxel
/// (96x memory savings over dense micro-voxel structs). Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Size = 64)]
public unsafe struct MicroVoxelBrick8x8x8 : IEquatable<MicroVoxelBrick8x8x8>
{
    public const int SubDim = 8;
    public const int TotalSubVoxels = 512;
    public const float SubVoxelSizeMeters = 0.125f; // 12.5 cm (Teardown-class scale)

    // 8 horizontal Y-slices of 8x8 bits (64 bits per slice; bit index = (z << 3) | x)
    public fixed ulong SliceMask[8];

    public static MicroVoxelBrick8x8x8 Full
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var b = new MicroVoxelBrick8x8x8();
            for (int y = 0; y < 8; y++) b.SliceMask[y] = ulong.MaxValue;
            return b;
        }
    }

    public static MicroVoxelBrick8x8x8 Empty => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int BitIndex(int x, int z) => (z << 3) | x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool GetSubVoxel(int x, int y, int z)
    {
        if ((uint)x >= 8u || (uint)y >= 8u || (uint)z >= 8u) return false;
        return (SliceMask[y] & (1UL << BitIndex(x, z))) != 0UL;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetSubVoxel(int x, int y, int z, bool solid)
    {
        if ((uint)x >= 8u || (uint)y >= 8u || (uint)z >= 8u) return;
        ulong bit = 1UL << BitIndex(x, z);
        if (solid) SliceMask[y] |= bit;
        else SliceMask[y] &= ~bit;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly int PopCount()
    {
        int sum = 0;
        for (int y = 0; y < 8; y++)
            sum += BitOperations.PopCount(SliceMask[y]);
        return sum;
    }

    public readonly bool IsEmpty => PopCount() == 0;
    public readonly bool IsFull => PopCount() == TotalSubVoxels;
    public readonly float MassFraction => PopCount() * (1.0f / TotalSubVoxels);

    /// <summary>
    /// Evaluates true 3D bitwise open-air channel permeability across the brick along a horizontal axis
    /// (axisX = +/-1 or axisZ = +/-1). Runs a zero-allocation 6-neighbor bitwise flood-fill through
    /// carved empty sub-voxels from the upstream face to the opposite exit face.
    /// Returns 0.0f if the dam/wall still has an intact watertight barrier; returns normalized open exit
    /// orifice area in (0..1] as soon as a 12.5cm crack breaches all the way through!
    /// </summary>
    public readonly float ComputeOpenChannelPermeability(int axisX, int axisZ)
    {
        if (IsFull) return 0.0f;
        if (IsEmpty) return 1.0f;

        const ulong MaskX0 = 0x0101010101010101UL; // x == 0 column across z=0..7
        const ulong MaskX7 = 0x8080808080808080UL; // x == 7 column across z=0..7
        const ulong MaskZ0 = 0x00000000000000FFUL; // z == 0 row across x=0..7
        const ulong MaskZ7 = 0xFF00000000000000UL; // z == 7 row across x=0..7
        const ulong NotX0 = ~MaskX0;
        const ulong NotX7 = ~MaskX7;

        ulong entryFaceMask;
        ulong exitFaceMask;
        if (axisX > 0) { entryFaceMask = MaskX0; exitFaceMask = MaskX7; }
        else if (axisX < 0) { entryFaceMask = MaskX7; exitFaceMask = MaskX0; }
        else if (axisZ > 0) { entryFaceMask = MaskZ0; exitFaceMask = MaskZ7; }
        else { entryFaceMask = MaskZ7; exitFaceMask = MaskZ0; }

        // Open air bitmask per Y slice = ~SliceMask[y]
        ulong* open = stackalloc ulong[8];
        ulong* reached = stackalloc ulong[8];
        bool anySeed = false;
        for (int y = 0; y < 8; y++)
        {
            open[y] = ~SliceMask[y];
            reached[y] = open[y] & entryFaceMask;
            if (reached[y] != 0UL) anySeed = true;
        }
        if (!anySeed) return 0.0f;

        // Bitwise 6-neighbor flood-fill through carved 12.5cm air tunnels (bounded <= 32 iterations)
        for (int iter = 0; iter < 32; iter++)
        {
            bool changed = false;
            for (int y = 0; y < 8; y++)
            {
                ulong cur = reached[y];
                ulong expanded = cur
                    | ((cur & NotX7) << 1)
                    | ((cur & NotX0) >> 1)
                    | (cur << 8)
                    | (cur >> 8);
                if (y > 0) expanded |= reached[y - 1];
                if (y < 7) expanded |= reached[y + 1];

                ulong next = expanded & open[y];
                if (next != cur)
                {
                    reached[y] = next;
                    changed = true;
                }
            }
            if (!changed) break;
        }

        int exitOpenBits = 0;
        for (int y = 0; y < 8; y++)
        {
            exitOpenBits += BitOperations.PopCount(reached[y] & exitFaceMask);
        }

        return exitOpenBits * (1.0f / 64.0f);
    }

    /// <summary>
    /// Computes local Center-of-Mass offset [-0.5m .. +0.5m] directly from spatial sub-voxel occupancy.
    /// Asymmetric mining immediately produces true gravitational toppling torque.
    /// </summary>
    public readonly Vector3 ComputeLocalCenterOfMass()
    {
        int total = 0;
        float sx = 0f, sy = 0f, sz = 0f;
        for (int y = 0; y < 8; y++)
        {
            ulong m = SliceMask[y];
            while (m != 0UL)
            {
                int bit = BitOperations.TrailingZeroCount(m);
                m &= m - 1UL;
                sx += (bit & 7);
                sy += y;
                sz += (bit >> 3);
                total++;
            }
        }
        if (total == 0) return Vector3.Zero;
        float inv = 1.0f / total;
        return new Vector3(
            (sx * inv - 3.5f) * SubVoxelSizeMeters,
            (sy * inv - 3.5f) * SubVoxelSizeMeters,
            (sz * inv - 3.5f) * SubVoxelSizeMeters);
    }

    /// <summary>
    /// Teardown-style direct spherical micro-voxel carving.
    /// Local coordinates are in [0.0 .. 1.0] meters within the parent 1m cell.
    /// Returns number of 12.5cm sub-voxels removed.
    /// </summary>
    public int CarveSphere(Vector3 localCenterMeters, float radiusMeters)
    {
        float rSq = radiusMeters * radiusMeters;
        int removed = 0;

        for (int y = 0; y < 8; y++)
        {
            ulong slice = SliceMask[y];
            if (slice == 0UL) continue;

            float py = (y + 0.5f) * SubVoxelSizeMeters;
            float dy = py - localCenterMeters.Y;
            float dySq = dy * dy;
            if (dySq > rSq) continue;

            for (int z = 0; z < 8; z++)
            {
                float pz = (z + 0.5f) * SubVoxelSizeMeters;
                float dz = pz - localCenterMeters.Z;
                float dyzSq = dySq + dz * dz;
                if (dyzSq > rSq) continue;

                for (int x = 0; x < 8; x++)
                {
                    ulong bit = 1UL << BitIndex(x, z);
                    if ((slice & bit) == 0UL) continue;

                    float px = (x + 0.5f) * SubVoxelSizeMeters;
                    float dx = px - localCenterMeters.X;
                    if (dx * dx + dyzSq <= rSq)
                    {
                        slice &= ~bit;
                        removed++;
                    }
                }
            }
            SliceMask[y] = slice;
        }
        return removed;
    }

    /// <summary>
    /// Material-driven anisotropic carving (wood grain splinters, sedimentary slate cleavage, Griffith cracks).
    /// Stretches the fracture ellipsoid along <paramref name="grainAxis"/> by <paramref name="anisotropyRatio"/>.
    /// </summary>
    public int CarveAnisotropicFracture(Vector3 localCenterMeters, Vector3 grainAxis, float radiusMeters, float anisotropyRatio)
    {
        Vector3 axis = grainAxis.LengthSquared() > 1e-6f ? Vector3.Normalize(grainAxis) : Vector3.UnitY;
        float invStretch = 1.0f / Math.Clamp(anisotropyRatio, 0.2f, 6.0f);
        float rSq = radiusMeters * radiusMeters;
        int removed = 0;

        for (int y = 0; y < 8; y++)
        {
            ulong slice = SliceMask[y];
            if (slice == 0UL) continue;
            float py = (y + 0.5f) * SubVoxelSizeMeters;

            for (int z = 0; z < 8; z++)
            {
                float pz = (z + 0.5f) * SubVoxelSizeMeters;
                for (int x = 0; x < 8; x++)
                {
                    ulong bit = 1UL << BitIndex(x, z);
                    if ((slice & bit) == 0UL) continue;

                    Vector3 delta = new Vector3((x + 0.5f) * SubVoxelSizeMeters, py, pz) - localCenterMeters;
                    float along = Vector3.Dot(delta, axis);
                    Vector3 perp = delta - axis * along;
                    float scaledAlong = along * invStretch;
                    if (perp.LengthSquared() + scaledAlong * scaledAlong <= rSq)
                    {
                        slice &= ~bit;
                        removed++;
                    }
                }
            }
            SliceMask[y] = slice;
        }
        return removed;
    }

    /// <summary>
    /// Zero-allocation Bitwise 6-Neighbor Connected-Component Flood Fill (Teardown island splitting).
    /// Anchors connectivity from any specified external face mask (e.g. bottom y=0 resting on solid ground),
    /// separates all disconnected micro-voxel clusters into <paramref name="outDetachedIslands"/>,
    /// and updates this brick to keep only the anchored voxels.
    /// </summary>
    public int SplitDisconnectedIslands(
        Span<MicroVoxelBrick8x8x8> outDetachedIslands,
        bool anchorBottom = true,
        bool anchorTop = false,
        bool anchorSides = false)
    {
        // Build initial anchored seed mask
        var anchored = new MicroVoxelBrick8x8x8();
        if (anchorBottom) anchored.SliceMask[0] |= SliceMask[0];
        if (anchorTop) anchored.SliceMask[7] |= SliceMask[7];
        if (anchorSides)
        {
            const ulong sideBorderMask = 0xFF818181818181FFUL; // outer perimeter of 8x8 slice
            for (int y = 0; y < 8; y++) anchored.SliceMask[y] |= SliceMask[y] & sideBorderMask;
        }

        // Fast bitwise 6-neighbor flood-fill expansion (processes 64 sub-voxels per CPU cycle)
        ExpandConnectivityMask(in this, ref anchored);

        // Unanchored voxels = current solid minus anchored
        var unanchored = new MicroVoxelBrick8x8x8();
        int unanchoredCount = 0;
        for (int y = 0; y < 8; y++)
        {
            ulong diff = SliceMask[y] & ~anchored.SliceMask[y];
            unanchored.SliceMask[y] = diff;
            unanchoredCount += BitOperations.PopCount(diff);
        }

        if (unanchoredCount == 0) return 0;

        // Keep only anchored voxels in this brick
        this = anchored;

        // Partition unanchored voxels into distinct connected islands
        int islandCount = 0;
        while (islandCount < outDetachedIslands.Length)
        {
            // Find first remaining set bit as seed
            int seedY = -1;
            ulong seedBit = 0UL;
            for (int y = 0; y < 8; y++)
            {
                if (unanchored.SliceMask[y] != 0UL)
                {
                    seedY = y;
                    seedBit = 1UL << BitOperations.TrailingZeroCount(unanchored.SliceMask[y]);
                    break;
                }
            }
            if (seedY < 0) break;

            var island = new MicroVoxelBrick8x8x8();
            island.SliceMask[seedY] = seedBit;
            ExpandConnectivityMask(in unanchored, ref island);

            outDetachedIslands[islandCount++] = island;
            for (int y = 0; y < 8; y++)
            {
                unanchored.SliceMask[y] &= ~island.SliceMask[y];
            }
        }

        return islandCount;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ExpandConnectivityMask(in MicroVoxelBrick8x8x8 domain, ref MicroVoxelBrick8x8x8 frontier)
    {
        // Bit masks preventing X-wrap across 8-bit rows inside each 64-bit Y-slice
        const ulong notLeftCol = 0xFEFEFEFEFEFEFEFEUL;
        const ulong notRightCol = 0x7F7F7F7F7F7F7F7FUL;

        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int y = 0; y < 8; y++)
            {
                ulong cur = frontier.SliceMask[y];
                ulong dom = domain.SliceMask[y];
                if (dom == 0UL) continue;

                ulong expanded = cur
                    | ((cur & notRightCol) << 1)
                    | ((cur & notLeftCol) >> 1)
                    | (cur << 8)
                    | (cur >> 8);

                if (y > 0) expanded |= frontier.SliceMask[y - 1];
                if (y < 7) expanded |= frontier.SliceMask[y + 1];

                ulong next = expanded & dom;
                if (next != cur)
                {
                    frontier.SliceMask[y] = next;
                    changed = true;
                }
            }
        }
    }

    public readonly bool Equals(MicroVoxelBrick8x8x8 other)
    {
        for (int y = 0; y < 8; y++)
            if (SliceMask[y] != other.SliceMask[y]) return false;
        return true;
    }

    public override readonly bool Equals(object? obj) => obj is MicroVoxelBrick8x8x8 other && Equals(other);

    public override readonly int GetHashCode()
    {
        HashCode hc = default;
        for (int y = 0; y < 8; y++) hc.Add(SliceMask[y]);
        return hc.ToHashCode();
    }
}

/// <summary>
/// Unmanaged snapshot record for a damaged 1m terrain voxel carrying a 64-byte 8x8x8 micro-voxel brick.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct DamagedMicroBrickRecord
{
    public int X;
    public int Y;
    public int Z;
    public MaterialId Material;
    public MicroVoxelBrick8x8x8 Brick;
}

/// <summary>
/// Sparse Copy-on-Write (CoW) micro-brick registry.
/// Untouched terrain consumes ZERO bytes; damaged 1m cells allocate a single 64-byte 8x8x8 brick on demand.
/// </summary>
public sealed class CopyOnWriteMicroBrickPool
{
    private readonly Dictionary<(int X, int Y, int Z), DamagedMicroBrickRecord> _damagedBricks = new(64);
    private readonly object _syncLock = new();
    private int _version;

    public int ActiveBrickCount
    {
        get { lock (_syncLock) return _damagedBricks.Count; }
    }

    public int Version
    {
        get { lock (_syncLock) return _version; }
    }

    public bool TryGetBrick(int x, int y, int z, out MicroVoxelBrick8x8x8 brick)
    {
        lock (_syncLock)
        {
            if (_damagedBricks.TryGetValue((x, y, z), out var rec))
            {
                brick = rec.Brick;
                return true;
            }
            brick = default;
            return false;
        }
    }

    /// <summary>The brick of a cell and the material it records. False when the cell has no damaged brick.</summary>
    public bool TryGetBrick(int x, int y, int z, out MicroVoxelBrick8x8x8 brick, out MaterialId material)
    {
        lock (_syncLock)
        {
            if (_damagedBricks.TryGetValue((x, y, z), out var rec))
            {
                brick = rec.Brick;
                material = rec.Material;
                return true;
            }
            brick = default;
            material = MaterialId.None;
            return false;
        }
    }

    public MicroVoxelBrick8x8x8 GetOrAllocateFullBrick(int x, int y, int z, MaterialId material = MaterialId.RockGranite)
    {
        lock (_syncLock)
        {
            if (!_damagedBricks.TryGetValue((x, y, z), out var rec))
            {
                rec = new DamagedMicroBrickRecord
                {
                    X = x,
                    Y = y,
                    Z = z,
                    Material = material,
                    Brick = MicroVoxelBrick8x8x8.Full
                };
                _damagedBricks[(x, y, z)] = rec;
                _version++;
            }
            return rec.Brick;
        }
    }

    public void UpdateBrick(int x, int y, int z, in MicroVoxelBrick8x8x8 brick, MaterialId material = MaterialId.RockGranite)
    {
        lock (_syncLock)
        {
            if (brick.IsEmpty || brick.IsFull)
            {
                if (_damagedBricks.Remove((x, y, z)))
                    _version++;
            }
            else
            {
                _damagedBricks[(x, y, z)] = new DamagedMicroBrickRecord
                {
                    X = x,
                    Y = y,
                    Z = z,
                    Material = material,
                    Brick = brick
                };
                _version++;
            }
        }
    }

    public void RemoveBrick(int x, int y, int z)
    {
        lock (_syncLock)
        {
            if (_damagedBricks.Remove((x, y, z)))
                _version++;
        }
    }

    /// <summary>
    /// Material-aware physical micro-voxel carving on a 1m terrain cell:
    /// - Wood/Timber -> anisotropic grain splinters (2.4x stretch)
    /// - Layered sedimentary stone -> flat cleavage slabs (1.8x horizontal stretch)
    /// - Crystalline rock/ore -> spherical/Griffith crater
    /// Runs 0-alloc bitwise flood-fill to split disconnected islands into <paramref name="outDetachedIslands"/>.
    /// </summary>
    public void CarveAtWorldHit(
        int voxelX,
        int voxelY,
        int voxelZ,
        Vector3 localHitMeters,
        Vector3 strikeDirection,
        float radiusMeters,
        MaterialId material,
        Span<MicroVoxelBrick8x8x8> outDetachedIslands,
        out int carvedCount,
        out int detachedIslandCount,
        out bool brickEmptied)
    {
        lock (_syncLock)
        {
            var key = (voxelX, voxelY, voxelZ);
            MicroVoxelBrick8x8x8 brick = _damagedBricks.TryGetValue(key, out var existing)
                ? existing.Brick
                : MicroVoxelBrick8x8x8.Full;

            // Clamp hit inside [0..1] local brick space
            var clampedHit = new Vector3(
                Math.Clamp(localHitMeters.X, 0.0f, 1.0f),
                Math.Clamp(localHitMeters.Y, 0.0f, 1.0f),
                Math.Clamp(localHitMeters.Z, 0.0f, 1.0f));

            // Material-driven fracture morphology derived from MaterialRegistry (Law V: zero hardcoded material lists)
            var category = MaterialRegistry.GetCategory(material);
            if (category == MaterialCategory.Organic)
            {
                carvedCount = brick.CarveAnisotropicFracture(clampedHit, Vector3.UnitY, radiusMeters, anisotropyRatio: 2.4f);
            }
            else if (category == MaterialCategory.SedimentaryRock)
            {
                Vector3 strataAxis = MathF.Abs(strikeDirection.X) > MathF.Abs(strikeDirection.Z) ? Vector3.UnitZ : Vector3.UnitX;
                carvedCount = brick.CarveAnisotropicFracture(clampedHit, strataAxis, radiusMeters, anisotropyRatio: 1.8f);
            }
            else
            {
                carvedCount = brick.CarveSphere(clampedHit, radiusMeters);
            }

            detachedIslandCount = 0;
            if (carvedCount > 0 && !brick.IsEmpty && outDetachedIslands.Length > 0)
            {
                detachedIslandCount = brick.SplitDisconnectedIslands(
                    outDetachedIslands,
                    anchorBottom: true,
                    anchorTop: false,
                    anchorSides: true);
            }

            brickEmptied = brick.IsEmpty;
            if (brickEmptied || brick.IsFull)
            {
                if (_damagedBricks.Remove(key))
                    _version++;
            }
            else
            {
                _damagedBricks[key] = new DamagedMicroBrickRecord
                {
                    X = voxelX,
                    Y = voxelY,
                    Z = voxelZ,
                    Material = material,
                    Brick = brick
                };
                _version++;
            }
        }
    }

    /// <summary>
    /// Zero-allocation snapshot copy of active damaged terrain bricks for the Godot presenter.
    /// </summary>
    public int CopyActiveBricks(Span<DamagedMicroBrickRecord> destination)
    {
        lock (_syncLock)
        {
            int count = 0;
            foreach (var kv in _damagedBricks)
            {
                if (count >= destination.Length) break;
                destination[count++] = kv.Value;
            }
            return count;
        }
    }

    private readonly DamagedMicroBrickRecord[] _seepageScratch = new DamagedMicroBrickRecord[64];

    public float TotalFluidVolumeSeepedM3 { get; private set; }
    public int ActiveSeepageBrickCount { get; private set; }

    /// <summary>
    /// Evaluates continuous Torricelli-Darcy fluid micro-seepage through carved 12.5cm cracks in active
    /// CoW damaged bricks. If water or magma sits against one face of a chipped stone dam block and a
    /// bitwise air channel connects to the opposite face, fluid physically seeps through the crack
    /// while conserving total fluid volume (0-byte steady-state GC).
    /// </summary>
    public int StepFluidMicroSeepage(VoxelWorld world, ulong microTickIndex)
    {
        ArgumentNullException.ThrowIfNull(world);
        if ((microTickIndex % 6UL) != 0UL) return 0; // 10 Hz seepage cadence

        int count = CopyActiveBricks(_seepageScratch);
        if (count == 0)
        {
            ActiveSeepageBrickCount = 0;
            return 0;
        }

        int seepingBricks = 0;
        for (int i = 0; i < count; i++)
        {
            ref readonly var rec = ref _seepageScratch[i];
            bool brickSeeped = false;

            // Evaluate X-axis opposing pair: (-1, 0) <-> (+1, 0)
            if (TrySeepAcrossAxis(world, in rec, axisX: 1, axisZ: 0)) brickSeeped = true;
            // Evaluate Z-axis opposing pair: (0, -1) <-> (0, +1)
            if (TrySeepAcrossAxis(world, in rec, axisX: 0, axisZ: 1)) brickSeeped = true;

            if (brickSeeped) seepingBricks++;
        }

        ActiveSeepageBrickCount = seepingBricks;
        return seepingBricks;
    }

    private bool TrySeepAcrossAxis(VoxelWorld world, in DamagedMicroBrickRecord rec, int axisX, int axisZ)
    {
        int ax = rec.X - axisX;
        int az = rec.Z - axisZ;
        int bx = rec.X + axisX;
        int bz = rec.Z + axisZ;

        Voxel vA = world.GetVoxel(ax, rec.Y, az);
        Voxel vB = world.GetVoxel(bx, rec.Y, bz);

        // Determine upstream (higher fluid) -> downstream (air or lower fluid)
        int srcX, srcZ, dstX, dstZ;
        Voxel src, dst;
        int dirX, dirZ;

        if (vA.IsFluid && (vB.IsAir || (vB.IsFluid && vB.Material == vA.Material && vA.FluidVolume > vB.FluidVolume + 4)))
        {
            srcX = ax; srcZ = az; src = vA;
            dstX = bx; dstZ = bz; dst = vB;
            dirX = axisX; dirZ = axisZ;
        }
        else if (vB.IsFluid && (vA.IsAir || (vA.IsFluid && vA.Material == vB.Material && vB.FluidVolume > vA.FluidVolume + 4)))
        {
            srcX = bx; srcZ = bz; src = vB;
            dstX = ax; dstZ = az; dst = vA;
            dirX = -axisX; dirZ = -axisZ;
        }
        else
        {
            return false;
        }

        float permeability = rec.Brick.ComputeOpenChannelPermeability(dirX, dirZ);
        if (permeability <= 0.001f) return false;

        int srcVol = src.FluidVolume;
        int dstVol = dst.IsFluid ? dst.FluidVolume : 0;
        int headDiff = srcVol - dstVol;
        if (headDiff <= 4) return false;

        // Torricelli-Darcy seepage flux proportional to open 12.5cm aperture * sqrt(head)
        float headNorm = headDiff / 255.0f;
        int transfer = Math.Clamp((int)MathF.Ceiling(permeability * MathF.Sqrt(headNorm) * 42.0f), 1, Math.Min(24, headDiff / 2));

        int nextSrcVol = srcVol - transfer;
        int nextDstVol = Math.Min(255, dstVol + transfer);

        world.SetVoxel(srcX, rec.Y, srcZ, nextSrcVol <= 0 ? Voxel.Air : src.WithFluidVolume((byte)nextSrcVol));
        Voxel nextDst = dst.IsFluid
            ? dst.WithFluidVolume((byte)nextDstVol)
            : Voxel.CreateFluid(src.Material, src.TemperatureK, src.Bioluminescence, fluidVolume: (byte)nextDstVol);
        world.SetVoxel(dstX, rec.Y, dstZ, nextDst);

        TotalFluidVolumeSeepedM3 += transfer / 255.0f;
        return true;
    }

    public void Clear()
    {
        lock (_syncLock)
        {
            _damagedBricks.Clear();
            _version++;
        }
    }
}
