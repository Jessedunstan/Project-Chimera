using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;

namespace Chimera.Staging.HollowEarthRadial;

/// <summary>
/// Unmanaged deterministic receipt produced by <see cref="HollowEarthSeedMirror.VerifyBaselineTick(ulong)"/>.
/// Contains zero heap references so steady-state 60Hz verification remains 0-byte GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct BaselineTickReceipt : IEquatable<BaselineTickReceipt>
{
    public readonly ulong MicroTickIndex;
    public readonly ulong Seed;
    public readonly ulong StateHash;
    public readonly int ChunkCount;
    public readonly int RemeshedChunks;
    public readonly int TotalVertices;
    public readonly int TotalIndices;
    public readonly int SolidProbeCount;
    public readonly Vector3 FirstProbePosition;

    public BaselineTickReceipt(
        ulong microTickIndex,
        ulong seed,
        ulong stateHash,
        int chunkCount,
        int remeshedChunks,
        int totalVertices,
        int totalIndices,
        int solidProbeCount,
        Vector3 firstProbePosition)
    {
        MicroTickIndex = microTickIndex;
        Seed = seed;
        StateHash = stateHash;
        ChunkCount = chunkCount;
        RemeshedChunks = remeshedChunks;
        TotalVertices = totalVertices;
        TotalIndices = totalIndices;
        SolidProbeCount = solidProbeCount;
        FirstProbePosition = firstProbePosition;
    }

    public bool Equals(BaselineTickReceipt other) =>
        MicroTickIndex == other.MicroTickIndex &&
        Seed == other.Seed &&
        StateHash == other.StateHash &&
        ChunkCount == other.ChunkCount &&
        RemeshedChunks == other.RemeshedChunks &&
        TotalVertices == other.TotalVertices &&
        TotalIndices == other.TotalIndices &&
        SolidProbeCount == other.SolidProbeCount &&
        FirstProbePosition.Equals(other.FirstProbePosition);

    public override bool Equals(object? obj) => obj is BaselineTickReceipt other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(MicroTickIndex, Seed, StateHash, ChunkCount);
}

/// <summary>
/// Encapsulates an initialized baseline mirror of <c>TEST SEED 3249654f4f44954</c>:
/// <see cref="VoxelWorld"/>, <see cref="GeologicalStratigraphyGenerator"/>, <see cref="DualContourMesher"/>,
/// and reusable <see cref="ChunkMeshDataPool"/> buffers for zero-allocation steady-state ticks.
/// </summary>
public sealed class HollowEarthBaselineWorld
{
    public ulong Seed { get; }
    public ChunkCoord MinChunk { get; }
    public ChunkCoord MaxChunk { get; }
    public GeologicalStratigraphyGenerator Stratigraphy { get; }
    public VoxelWorld World { get; }
    public DualContourMesher Mesher { get; }
    public ChunkMeshDataPool MeshPool { get; }
    internal List<ChunkMeshData> ScratchMeshes { get; }

    public HollowEarthBaselineWorld(
        ulong seed,
        ChunkCoord minChunk,
        ChunkCoord maxChunk,
        GeologicalStratigraphyGenerator stratigraphy,
        VoxelWorld world,
        DualContourMesher mesher,
        ChunkMeshDataPool meshPool)
    {
        Seed = seed;
        MinChunk = minChunk;
        MaxChunk = maxChunk;
        Stratigraphy = stratigraphy;
        World = world;
        Mesher = mesher;
        MeshPool = meshPool;
        ScratchMeshes = new List<ChunkMeshData>(64);
    }
}

/// <summary>
/// Deterministic baseline mirror of mainline <c>TEST SEED 3249654f4f44954</c>
/// (<c>0x03249654F4F44954UL</c>). Pure C# (<see cref="System.Numerics"/> only, zero Godot references),
/// fixed 60Hz tick (<c>ulong microTickIndex</c>), and zero steady-state GC allocation.
/// </summary>
public sealed class HollowEarthSeedMirror
{
    /// <summary>Canonical hex string label for the mainline test seed.</summary>
    public const string TestSeedText = "3249654f4f44954";

    /// <summary>Canonical 64-bit numeric seed matching <c>TEST SEED 3249654f4f44954</c>.</summary>
    public const ulong CanonicalTestSeed = 0x03249654F4F44954UL;

    /// <summary>Fixed simulation cadence in Hertz.</summary>
    public const int FixedTickRateHz = 60;

    /// <summary>FNV-1a 64-bit offset basis.</summary>
    public const ulong Fnv1aOffsetBasis = 0xCBF29CE484222325UL;

    /// <summary>FNV-1a 64-bit prime.</summary>
    public const ulong Fnv1aPrime = 0x00000100000001B3UL;

    private HollowEarthBaselineWorld? _activeBaseline;

    public ulong BaseSeed { get; }

    public HollowEarthSeedMirror(ulong seed = CanonicalTestSeed)
    {
        BaseSeed = seed;
    }

    /// <summary>
    /// Parses a hexadecimal seed string (such as <c>"3249654f4f44954"</c>) into a 64-bit seed,
    /// falling back to FNV-1a 64-bit hashing if the string contains non-hex characters.
    /// </summary>
    public static ulong ParseOrHashSeed(ReadOnlySpan<char> seedText)
    {
        if (seedText.IsEmpty)
        {
            return CanonicalTestSeed;
        }

        if (seedText.Length <= 16 && TryParseHexUInt64(seedText, out ulong parsed))
        {
            return parsed;
        }

        ulong hash = Fnv1aOffsetBasis;
        for (int i = 0; i < seedText.Length; i++)
        {
            char c = seedText[i];
            hash ^= (byte)(c & 0xFF);
            hash *= Fnv1aPrime;
            hash ^= (byte)((c >> 8) & 0xFF);
            hash *= Fnv1aPrime;
        }

        return hash;
    }

    /// <summary>
    /// Derives a deterministic domain-isolated 64-bit sub-seed via FNV-1a + SplitMix64 finalizer.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong DeriveSubSeed(ulong baseSeed, ReadOnlySpan<byte> domainTag)
    {
        ulong h = Fnv1aOffsetBasis ^ baseSeed;
        for (int i = 0; i < domainTag.Length; i++)
        {
            h ^= domainTag[i];
            h *= Fnv1aPrime;
        }

        return SplitMix64(h);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    /// <summary>
    /// Creates and populates a deterministic <see cref="HollowEarthBaselineWorld"/> using
    /// <see cref="GeologicalStratigraphyGenerator"/>, <see cref="VoxelWorld"/>, and <see cref="DualContourMesher"/>
    /// over a 3x3x3 chunk window centered on the seed-derived surface elevation at (0, 0).
    /// </summary>
    public HollowEarthBaselineWorld CreateBaselineWorld()
    {
        float surfaceY = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(BaseSeed, 0f, 0f);
        int surfaceChunkY = (int)MathF.Floor(surfaceY / VoxelChunk.SizeY);
        return CreateBaselineWorld(
            new ChunkCoord(-1, surfaceChunkY - 1, -1),
            new ChunkCoord(1, surfaceChunkY + 1, 1));
    }

    /// <summary>
    /// Creates and populates a deterministic <see cref="HollowEarthBaselineWorld"/> over the specified chunk bounds.
    /// </summary>
    public HollowEarthBaselineWorld CreateBaselineWorld(ChunkCoord minChunk, ChunkCoord maxChunk)
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(BaseSeed);
        var world = new VoxelWorld
        {
            Stratigraphy = stratigraphy
        };
        world.GenerateRegion(stratigraphy, minChunk, maxChunk);
        world.MarkAllChunksDirty();

        var mesher = new DualContourMesher(stratigraphy);
        var pool = new ChunkMeshDataPool(maxCapacity: 64);

        var baseline = new HollowEarthBaselineWorld(BaseSeed, minChunk, maxChunk, stratigraphy, world, mesher, pool);
        _activeBaseline = baseline;
        return baseline;
    }

    /// <summary>
    /// Executes a deterministic 60Hz baseline verification tick on the active baseline world
    /// (creating one automatically if not yet initialized). Steady-state calls after warm-up allocate 0 bytes.
    /// </summary>
    public BaselineTickReceipt VerifyBaselineTick(ulong microTickIndex)
    {
        HollowEarthBaselineWorld baseline = _activeBaseline ?? CreateBaselineWorld();
        return VerifyBaselineTick(baseline, microTickIndex);
    }

    /// <summary>
    /// Executes a deterministic 60Hz verification tick against the supplied <paramref name="baseline"/>.
    /// Any dirty chunks are remeshed into pooled buffers and returned immediately; deterministic voxel
    /// probes are hashed into <see cref="BaselineTickReceipt.StateHash"/> with zero steady-state allocations.
    /// </summary>
    public static BaselineTickReceipt VerifyBaselineTick(HollowEarthBaselineWorld baseline, ulong microTickIndex)
    {
        ArgumentNullException.ThrowIfNull(baseline);

        List<ChunkMeshData> meshes = baseline.ScratchMeshes;
        meshes.Clear();

        int remeshed = baseline.World.RemeshDirty(
            baseline.Mesher,
            meshes,
            fogOfWar: null,
            streamer: null,
            meshPool: baseline.MeshPool);

        int totalVerts = 0;
        int totalIndices = 0;
        ulong hash = Fnv1aOffsetBasis ^ baseline.Seed;
        hash = MixUInt64(hash, microTickIndex);

        for (int i = 0; i < meshes.Count; i++)
        {
            ChunkMeshData mesh = meshes[i];
            totalVerts += mesh.VertexCount;
            totalIndices += mesh.IndexCount;

            hash = MixInt32(hash, mesh.Coord.X);
            hash = MixInt32(hash, mesh.Coord.Y);
            hash = MixInt32(hash, mesh.Coord.Z);
            hash = MixInt32(hash, mesh.VertexCount);
            hash = MixInt32(hash, mesh.IndexCount);

            if (mesh.VertexCount > 0)
            {
                Vector3 v0 = mesh.VerticesSpan[0];
                hash = MixSingle(hash, v0.X);
                hash = MixSingle(hash, v0.Y);
                hash = MixSingle(hash, v0.Z);
            }

            mesh.ReturnToPool();
        }
        meshes.Clear();

        baseline.World.AdvanceReaderEpoch();

        int minWorldX = baseline.MinChunk.X * VoxelChunk.SizeX;
        int maxWorldX = (baseline.MaxChunk.X + 1) * VoxelChunk.SizeX - 1;
        int minWorldY = baseline.MinChunk.Y * VoxelChunk.SizeY;
        int maxWorldY = (baseline.MaxChunk.Y + 1) * VoxelChunk.SizeY - 1;
        int minWorldZ = baseline.MinChunk.Z * VoxelChunk.SizeZ;
        int maxWorldZ = (baseline.MaxChunk.Z + 1) * VoxelChunk.SizeZ - 1;

        int spanX = Math.Max(1, maxWorldX - minWorldX + 1);
        int spanY = Math.Max(1, maxWorldY - minWorldY + 1);
        int spanZ = Math.Max(1, maxWorldZ - minWorldZ + 1);

        const int probeCount = 16;
        int solidProbes = 0;
        Vector3 firstProbePos = Vector3.Zero;

        for (int i = 0; i < probeCount; i++)
        {
            ulong probeSeed = SplitMix64(baseline.Seed ^ (microTickIndex * 0x9E3779B97F4A7C15UL) ^ (ulong)i);
            int px = minWorldX + (int)(probeSeed % (ulong)spanX);
            int py = minWorldY + (int)((probeSeed >> 16) % (ulong)spanY);
            int pz = minWorldZ + (int)((probeSeed >> 32) % (ulong)spanZ);

            if (i == 0)
            {
                firstProbePos = new Vector3(px, py, pz);
            }

            Voxel v = baseline.World.GetVoxel(px, py, pz);
            if (v.IsSolid)
            {
                solidProbes++;
            }

            hash = MixInt32(hash, (ushort)v.Material);
            hash = MixInt32(hash, (byte)v.Flags);
            hash = MixInt32(hash, v.FluidVolume);
        }

        return new BaselineTickReceipt(
            microTickIndex,
            baseline.Seed,
            hash,
            baseline.World.ChunkCount,
            remeshed,
            totalVerts,
            totalIndices,
            solidProbes,
            firstProbePos);
    }

    private static bool TryParseHexUInt64(ReadOnlySpan<char> hex, out ulong value)
    {
        value = 0;
        for (int i = 0; i < hex.Length; i++)
        {
            char c = hex[i];
            uint nibble;
            if (c >= '0' && c <= '9') nibble = (uint)(c - '0');
            else if (c >= 'a' && c <= 'f') nibble = (uint)(c - 'a' + 10);
            else if (c >= 'A' && c <= 'F') nibble = (uint)(c - 'A' + 10);
            else return false;

            value = (value << 4) | nibble;
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong MixUInt64(ulong h, ulong value)
    {
        for (int shift = 0; shift < 64; shift += 8)
        {
            h ^= (byte)((value >> shift) & 0xFF);
            h *= Fnv1aPrime;
        }
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong MixInt32(ulong h, int value)
    {
        uint u = unchecked((uint)value);
        h ^= (byte)(u & 0xFF);
        h *= Fnv1aPrime;
        h ^= (byte)((u >> 8) & 0xFF);
        h *= Fnv1aPrime;
        h ^= (byte)((u >> 16) & 0xFF);
        h *= Fnv1aPrime;
        h ^= (byte)((u >> 24) & 0xFF);
        h *= Fnv1aPrime;
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong MixSingle(ulong h, float value) =>
        MixInt32(h, BitConverter.SingleToInt32Bits(value));
}
