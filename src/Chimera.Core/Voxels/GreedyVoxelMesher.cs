using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// High-performance 3D greedy voxel mesher.
/// Merges coplanar adjacent voxel faces into optimal quads across all 3 axes,
/// reducing rendered vertex/triangle count by up to 90% while preserving exact material boundaries,
/// thermal gradients, and bioluminescent states.
/// Supports fractional fluid height meshing (1/7 to 7/7 depth) with continuous corner vertex sloping.
/// Zero steady-state heap allocations.
/// </summary>
public sealed class GreedyVoxelMesher : IVoxelMesher
{
    private const int SlabStride = VoxelChunk.SizeX + 4; // 20 voxels [-1..18] per axis
    private const int SlabVolume = SlabStride * SlabStride * SlabStride; // 8,000 voxels
    private const int MaterialTableCapacity = 512;

    internal const byte MatFlagArchitectural = 1 << 0;
    internal const byte MatFlagGrassSoil = 1 << 1;
    internal const byte MatFlagRock = 1 << 2;
    internal const byte MatFlagOreOrGem = 1 << 3;

    private static readonly byte[] s_materialFlags = BuildMaterialFlags();

    private static byte[] BuildMaterialFlags()
    {
        var table = new byte[MaterialTableCapacity];
        for (int i = 0; i < MaterialTableCapacity; i++)
        {
            var mat = (MaterialId)i;
            if (mat == MaterialId.None) continue;

            byte flags = 0;
            MaterialCategory cat = MaterialRegistry.GetCategory(mat);

            if (mat == MaterialId.WoodOak || mat == MaterialId.WoodPine || mat == MaterialId.WoodRedwood || mat == MaterialId.WoodTowerCap ||
                mat == MaterialId.FloraPlumpHelmet || mat == MaterialId.FloraSporeCap ||
                mat == MaterialId.FloraBioluminescentFungus || mat == MaterialId.FloraCaveWheat ||
                mat == MaterialId.FloraVine || MaterialRegistry.IsLeaf(mat) ||
                cat == MaterialCategory.Metal)
            {
                flags |= MatFlagArchitectural;
            }

            if (mat == MaterialId.SoilLoam || mat == MaterialId.SoilClay || mat == MaterialId.SoilSilt ||
                mat == MaterialId.SoilPeat || mat == MaterialId.SoilHumus)
            {
                flags |= MatFlagGrassSoil;
            }

            if (cat == MaterialCategory.SedimentaryRock || cat == MaterialCategory.MetamorphicRock ||
                cat == MaterialCategory.IgneousExtrusiveRock || cat == MaterialCategory.IgneousIntrusiveRock)
            {
                flags |= MatFlagRock;
            }

            if (cat == MaterialCategory.Ore || cat == MaterialCategory.Gem)
            {
                flags |= MatFlagOreOrGem;
            }

            table[i] = flags;
        }
        return table;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte GetMaterialFlags(MaterialId mat)
    {
        ushort idx = (ushort)mat;
        return idx < MaterialTableCapacity ? s_materialFlags[idx] : (byte)0;
    }

    /// <summary>
    /// Compact 12-byte packed face key for O(1) 2-integer greedy merge comparisons (zero struct-field branching).
    /// </summary>
    private readonly struct FaceMask : IEquatable<FaceMask>
    {
        private const uint FlagExists = 1u << 16;
        private const uint FlagFacingPositive = 1u << 17;
        private const uint FlagIsFluid = 1u << 18;
        private const uint FlagIsFractional = 1u << 19;
        private const uint FlagHasGrassTurf = 1u << 20;
        private const uint FlagIsArchitectural = 1u << 21;
        private const uint FlagIsBuilt = 1u << 22;

        public readonly ulong Key0;
        public readonly uint Key1;

        public bool Exists => (Key1 & FlagExists) != 0;
        public bool FacingPositive => (Key1 & FlagFacingPositive) != 0;
        public bool IsFluid => (Key1 & FlagIsFluid) != 0;
        public bool IsFractional => (Key1 & FlagIsFractional) != 0;
        public bool HasGrassTurf => (Key1 & FlagHasGrassTurf) != 0;
        public bool IsArchitectural => (Key1 & FlagIsArchitectural) != 0;
        public bool IsBuilt => (Key1 & FlagIsBuilt) != 0;

        public MaterialId Material => (MaterialId)(ushort)Key0;
        public ushort TemperatureK => (ushort)(Key0 >> 16);
        public byte Bioluminescence => (byte)(Key0 >> 32);
        public byte MudSilt => (byte)(Key0 >> 40);
        public byte Moisture => (byte)(Key0 >> 48);
        public byte FloraGrowth => (byte)(Key0 >> 56);
        public byte AggregateGravel => (byte)Key1;
        public byte FluidDepth => (byte)(Key1 >> 8);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public FaceMask(
            bool exists,
            bool facingPositive,
            MaterialId material,
            ushort temperatureK,
            byte bioluminescence,
            byte mudSilt = 0,
            bool isFluid = false,
            bool isFractional = false,
            byte fluidDepth = 7,
            bool hasGrassTurf = false,
            byte moisture = 0,
            byte floraGrowth = 0,
            byte aggregateGravel = 0,
            bool isArchitectural = false,
            bool isBuilt = false)
        {
            Key0 = (ulong)(ushort)material
                 | ((ulong)temperatureK << 16)
                 | ((ulong)bioluminescence << 32)
                 | ((ulong)mudSilt << 40)
                 | ((ulong)moisture << 48)
                 | ((ulong)floraGrowth << 56);

            uint flags = 0;
            if (exists) flags |= FlagExists;
            if (facingPositive) flags |= FlagFacingPositive;
            if (isFluid) flags |= FlagIsFluid;
            if (isFractional) flags |= FlagIsFractional;
            if (hasGrassTurf) flags |= FlagHasGrassTurf;
            if (isArchitectural) flags |= FlagIsArchitectural;
            if (isBuilt) flags |= FlagIsBuilt;

            Key1 = (uint)aggregateGravel | ((uint)fluidDepth << 8) | flags;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(FaceMask other)
        {
            return ((Key1 | other.Key1) & FlagIsFractional) == 0 && Key0 == other.Key0 && Key1 == other.Key1;
        }

        /// <summary>Fast merge test when the caller already verified <c>!IsFractional</c>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool EqualsNonFractional(FaceMask other) => Key0 == other.Key0 && Key1 == other.Key1;

        public override bool Equals(object? obj) => obj is FaceMask other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Key0, Key1);
    }

    // Reusable per-thread 2D slice buffer (256 entries) and 20^3 voxel slab so parallel chunk meshing is 100% thread-safe
    [ThreadStatic]
    private static FaceMask[]? t_mask;

    [ThreadStatic]
    private static Voxel[]? t_slab;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static FaceMask[] GetMaskBuffer() => t_mask ??= new FaceMask[VoxelChunk.SizeX * VoxelChunk.SizeY];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Voxel[] GetSlabBuffer() => t_slab ??= new Voxel[SlabVolume];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SlabIdx(int x, int y, int z) => (x + 1) + SlabStride * ((y + 1) + SlabStride * (z + 1));

    /// <summary>UV2.Y of a solid face holds 256 x the look code above the flora growth byte and the gravel fraction.</summary>
    public const float LookCodeStride = 256f;

    private readonly GeologicalStratigraphyGenerator? _stratigraphy;
    private readonly AlpineClimateSettings _climate;

    /// <summary>
    /// Makes a greedy mesher. With a <paramref name="stratigraphy"/>, open-sky solid faces get the Core frost index
    /// in UV2.x (a negative value), the same climate input as <see cref="DualContouring.DualContourMesher"/>.
    /// </summary>
    public GreedyVoxelMesher(GeologicalStratigraphyGenerator? stratigraphy = null, AlpineClimateSettings? climate = null)
    {
        _stratigraphy = stratigraphy;
        _climate = climate ?? AlpineClimateSettings.Default;
    }

    /// <summary>
    /// Frost index [0..1] of an open-sky natural face centre (chunk-local position). Caves, tunnels and the shore get 0,
    /// as in the Dual Contouring mesher.
    /// </summary>
    private float SurfaceFrostIndex(ChunkCoord coord, Vector3 localCenter)
    {
        if (_stratigraphy == null) return 0.0f;
        float wx = (coord.X * VoxelChunk.SizeX) + localCenter.X;
        float wy = (coord.Y * VoxelChunk.SizeY) + localCenter.Y;
        float wz = (coord.Z * VoxelChunk.SizeZ) + localCenter.Z;
        float surfY = _stratigraphy.GetContinuousSurfaceElevation(wx, wz);
        float openSky = SmoothStep(surfY - 4.5f, surfY - 2.5f, wy);
        if (openSky <= 0.0f) return 0.0f;
        float shoreWet = 1.0f - SmoothStep(_stratigraphy.SeaLevelY - 0.5f, _stratigraphy.SeaLevelY + 2.2f, wy);
        float tempK = AlpineSurfaceClimate.SurfaceTemperatureK(_stratigraphy.WorldSeed, wx, wy, wz, _stratigraphy.SeaLevelY, in _climate);
        return AlpineSurfaceClimate.FrostIndex01(tempK, in _climate) * openSky * (1.0f - shoreWet);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }

    /// <summary>
    /// Identifies whether a solid voxel belongs to crisp 90-degree architectural geometry
    /// (buildings, walls, foundations, dams, timber, metals, or player-placed structures).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsArchitecturalVoxel(in Voxel v)
    {
        return v.IsSolid && (v.IsArchitectural || (GetMaterialFlags(v.Material) & MatFlagArchitectural) != 0);
    }

    /// <summary>
    /// Generates greedy-meshed geometry for the target chunk.
    /// Can optionally query neighbor chunks via <paramref name="volume"/> for seamless boundary culling.
    /// </summary>
    public void GenerateMesh(VoxelChunk chunk, ChunkMeshData outputMesh, IVoxelVolume? volume = null)
    {
        GenerateMeshCore(chunk, outputMesh, volume, meshSolids: true, meshFluids: true, resetMesh: true, architecturalOnly: false);
    }

    /// <summary>
    /// Generates greedy-meshed fluid geometry ONLY for the target chunk without resetting solid mesh buffers.
    /// Used by Dual Contouring to composite translucent fluids over smooth terrain isosurfaces.
    /// </summary>
    public void GenerateFluidMeshOnly(VoxelChunk chunk, ChunkMeshData outputMesh, IVoxelVolume? volume = null)
    {
        GenerateMeshCore(chunk, outputMesh, volume, meshSolids: false, meshFluids: true, resetMesh: false, architecturalOnly: false);
    }

    /// <summary>
    /// Generates crisp 90-degree greedy-meshed geometry ONLY for architectural voxels (buildings, walls,
    /// foundations, timber, metals) without resetting existing smooth Dual Contouring terrain vertices.
    /// Culls solely against adjacent architectural voxels so building foundations seat cleanly into
    /// curved organic hillsides with zero hairline seams and zero marshmallow blobbing.
    /// </summary>
    public void GenerateArchitecturalMeshOnly(VoxelChunk chunk, ChunkMeshData outputMesh, IVoxelVolume? volume = null)
    {
        GenerateMeshCore(chunk, outputMesh, volume, meshSolids: true, meshFluids: false, resetMesh: false, architecturalOnly: true);
    }

    private void GenerateMeshCore(
        VoxelChunk chunk,
        ChunkMeshData outputMesh,
        IVoxelVolume? volume,
        bool meshSolids,
        bool meshFluids,
        bool resetMesh,
        bool architecturalOnly)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(outputMesh);

        if (resetMesh)
        {
            outputMesh.Reset(chunk.Coord);
        }

        if (chunk.IsEmpty)
        {
            return;
        }

        if (!meshSolids && !chunk.HasFluids)
        {
            return;
        }

        IVoxelVolume queryVolume = volume ?? chunk;

        // Fast-path pre-scan on contiguous chunk memory (4096 voxels) to skip empty architectural passes
        // and skip all 45 interior slices on fully solid opaque non-microcarved chunks.
        ReadOnlySpan<Voxel> chunkSpan = chunk.AsSpan();
        if (architecturalOnly)
        {
            bool hasAnyArch = false;
            for (int k = 0; k < chunkSpan.Length; k++)
            {
                if (IsArchitecturalVoxel(in chunkSpan[k]))
                {
                    hasAnyArch = true;
                    break;
                }
            }
            if (!hasAnyArch)
            {
                return;
            }
        }

        bool allOpaqueNonMicro = false;
        if (!architecturalOnly && meshSolids && chunk.IsFullySolid && !chunk.HasFluids)
        {
            allOpaqueNonMicro = true;
            for (int k = 0; k < chunkSpan.Length; k++)
            {
                ref readonly Voxel cv = ref chunkSpan[k];
                if (!cv.IsSolid || cv.IsMicroCarved)
                {
                    allOpaqueNonMicro = false;
                    break;
                }
            }
        }

        // Populate flat 20^3 slab covering [-1..18]^3 once so all 3 axes & neighbor queries run without virtual dispatch.
        Span<Voxel> slab = GetSlabBuffer().AsSpan();
        bool isWorldVolume = volume is VoxelWorld;
        int offsetX = isWorldVolume ? chunk.Coord.X * VoxelChunk.SizeX : 0;
        int offsetY = isWorldVolume ? chunk.Coord.Y * VoxelChunk.SizeY : 0;
        int offsetZ = isWorldVolume ? chunk.Coord.Z * VoxelChunk.SizeZ : 0;

        ChunkNeighborhood? cn = queryVolume as ChunkNeighborhood;
        if (cn != null)
        {
            cn.CopySlab20(slab);
        }
        else if (ReferenceEquals(queryVolume, chunk))
        {
            slab.Fill(Voxel.Air);
            for (int ly = 0; ly < VoxelChunk.SizeY; ly++)
            {
                for (int lz = 0; lz < VoxelChunk.SizeZ; lz++)
                {
                    int srcIdx = VoxelChunk.GetIndex(0, ly, lz);
                    int dstIdx = SlabIdx(0, ly, lz);
                    chunkSpan.Slice(srcIdx, VoxelChunk.SizeX).CopyTo(slab.Slice(dstIdx, VoxelChunk.SizeX));
                }
            }
        }
        else
        {
            for (int sz = -1; sz <= VoxelChunk.SizeZ; sz++)
            {
                for (int sy = -1; sy <= VoxelChunk.SizeY; sy++)
                {
                    int rowBase = SlabIdx(-1, sy, sz);
                    for (int sx = -1; sx <= VoxelChunk.SizeX; sx++)
                    {
                        slab[rowBase + (sx + 1)] = queryVolume.GetVoxel(sx + offsetX, sy + offsetY, sz + offsetZ);
                    }
                }
            }
        }

        FaceMask[] mask = GetMaskBuffer();
        Span<ushort> rowBits = stackalloc ushort[VoxelChunk.SizeY];

        bool hasNegXNeighbor = cn == null || cn.HasChunkForVoxel(-1, 0, 0);
        bool hasPosXNeighbor = cn == null || cn.HasChunkForVoxel(VoxelChunk.SizeX, 0, 0);
        bool hasNegZNeighbor = cn == null || cn.HasChunkForVoxel(0, 0, -1);
        bool hasPosZNeighbor = cn == null || cn.HasChunkForVoxel(0, 0, VoxelChunk.SizeZ);

        int chunkWorldY = chunk.Coord.Y * VoxelChunk.SizeY;
        bool canHaveGrassInChunk = !architecturalOnly && (chunkWorldY + VoxelChunk.SizeY - 1) >= 14;
        const int SlabStrideY = SlabStride;
        const int SlabStrideZ = SlabStride * SlabStride;

        // Iterate through all 3 primary axes: 0 = X, 1 = Y, 2 = Z
        for (int d = 0; d < 3; d++)
        {
            int u = (d + 1) % 3;
            int v = (d + 2) % 3;

            int dimD = GetDimension(d);
            int dimU = GetDimension(u);
            int dimV = GetDimension(v);

            int strideD = d == 0 ? 1 : (d == 1 ? SlabStrideY : SlabStrideZ);
            int strideU = d == 0 ? SlabStrideY : (d == 1 ? SlabStrideZ : 1);
            int strideV = d == 0 ? SlabStrideZ : (d == 1 ? 1 : SlabStrideY);

            // Fully solid opaque non-microcarved chunks have zero interior faces in q = [0..14]: visit only q = -1 and q = 15.
            int qStep = allOpaqueNonMicro ? dimD : 1;

            // Sweep through slices from -1 to dimD - 1
            for (int q = -1; q < dimD; q += qStep)
            {
                bool negBorderUnloaded = d != 1 && q < 0 && ((d == 0 && !hasNegXNeighbor) || (d == 2 && !hasNegZNeighbor));
                bool posBorderUnloaded = d != 1 && q >= dimD - 1 && ((d == 0 && !hasPosXNeighbor) || (d == 2 && !hasPosZNeighbor));

                int sliceBase = d == 0 ? SlabIdx(q, 0, 0) : (d == 1 ? SlabIdx(0, q, 0) : SlabIdx(0, 0, q));
                ushort sliceMask = 0;

                // Step 1: Compute face mask across slice
                for (int j = 0; j < dimV; j++)
                {
                    int rowBaseIdx = sliceBase + (j * strideV);
                    int maskRowBase = j * dimU;
                    ushort rowMask = 0;

                    for (int i = 0; i < dimU; i++)
                    {
                        int idxA = rowBaseIdx + (i * strideU);
                        int idxB = idxA + strideD;

                        ref readonly Voxel voxelA = ref slab[idxA];
                        ref readonly Voxel voxelB = ref slab[idxB];

                        // A micro-carved cell is drawn by the brick presenter, so its faces and its neighbours' faces stay open.
                        bool solidA = (architecturalOnly ? IsArchitecturalVoxel(in voxelA) : voxelA.IsSolid) && !voxelA.IsMicroCarved;
                        bool solidB = (architecturalOnly ? IsArchitecturalVoxel(in voxelB) : voxelB.IsSolid) && !voxelB.IsMicroCarved;

                        if (solidA && solidB)
                        {
                            continue;
                        }

                        bool fluidA = !architecturalOnly && voxelA.IsFluid;
                        bool fluidB = !architecturalOnly && voxelB.IsFluid;

                        if (fluidA && fluidB)
                        {
                            continue;
                        }

                        if (fluidA && !solidB)
                        {
                            if (!meshFluids || q < 0 || posBorderUnloaded)
                            {
                                continue;
                            }

                            byte raw = voxelA.CustomData.RawValue;
                            byte depth = raw > 0 ? Math.Min(raw, (byte)7) : (byte)7;
                            (int vx, int vy, int vz) = MapAxes(d, u, v, q, i, j);
                            bool isCapillary = voxelA.FluidVolume > 0 && voxelA.FluidVolume < 255;
                            bool isFrac = depth < 7 || isCapillary || HasUnequalFluidNeighborSlab(slab, vx, vy, vz, depth, voxelA.FluidVolume);

                            mask[maskRowBase + i] = new FaceMask(
                                exists: true,
                                facingPositive: true,
                                material: voxelA.Material,
                                temperatureK: voxelA.TemperatureK,
                                bioluminescence: voxelA.Bioluminescence,
                                mudSilt: 0,
                                isFluid: true,
                                isFractional: isFrac,
                                fluidDepth: depth
                            );
                            rowMask |= (ushort)(1 << i);
                        }
                        else if (fluidB && !solidA)
                        {
                            if (!meshFluids || q >= dimD - 1 || negBorderUnloaded)
                            {
                                continue;
                            }

                            byte raw = voxelB.CustomData.RawValue;
                            byte depth = raw > 0 ? Math.Min(raw, (byte)7) : (byte)7;
                            (int vx, int vy, int vz) = MapAxes(d, u, v, q + 1, i, j);
                            // Bottom face (d == 1) of fluid B is always flat floor at q+1
                            bool isCapillary = voxelB.FluidVolume > 0 && voxelB.FluidVolume < 255;
                            bool isFrac = d != 1 && (depth < 7 || isCapillary || HasUnequalFluidNeighborSlab(slab, vx, vy, vz, depth, voxelB.FluidVolume));

                            mask[maskRowBase + i] = new FaceMask(
                                exists: true,
                                facingPositive: false,
                                material: voxelB.Material,
                                temperatureK: voxelB.TemperatureK,
                                bioluminescence: voxelB.Bioluminescence,
                                mudSilt: 0,
                                isFluid: true,
                                isFractional: isFrac,
                                fluidDepth: depth
                            );
                            rowMask |= (ushort)(1 << i);
                        }
                        else if (!meshSolids || solidA == solidB)
                        {
                            continue;
                        }
                        else if (solidA)
                        {
                            // Solid at q, Air/Fluid at q+1 -> Face on A pointing in +d direction
                            // voxelA is at q. Only emit if voxelA is inside this chunk (q >= 0).
                            if (q < 0)
                            {
                                continue;
                            }

                            byte silt = (d == 1) ? voxelA.CustomData.MudSiltLevel : (byte)0;
                            bool isArchA = architecturalOnly || IsArchitecturalVoxel(in voxelA);
                            bool hasGrassA = false;
                            if (canHaveGrassInChunk && !isArchA)
                            {
                                int ay = d == 0 ? i : (d == 1 ? q : j);
                                if (IsGrassEligibleSoil(voxelA.Material, chunkWorldY + ay))
                                {
                                    if (d == 1)
                                    {
                                        hasGrassA = !solidB && !fluidB;
                                    }
                                    else
                                    {
                                        ref readonly Voxel aboveA = ref slab[idxA + SlabStrideY];
                                        hasGrassA = !aboveA.IsSolid && !aboveA.IsFluid;
                                    }
                                }
                            }
                            byte turfA = hasGrassA ? voxelA.Sliders.FloraTurfGrowthByte : (byte)0;
                            mask[maskRowBase + i] = new FaceMask(
                                exists: true,
                                facingPositive: true,
                                material: voxelA.Material,
                                temperatureK: voxelA.TemperatureK,
                                bioluminescence: voxelA.Bioluminescence,
                                mudSilt: silt,
                                isFluid: false,
                                hasGrassTurf: hasGrassA,
                                moisture: voxelA.Sliders.MoistureByte,
                                floraGrowth: turfA,
                                aggregateGravel: voxelA.Sliders.AggregateGravelByte,
                                isArchitectural: isArchA,
                                isBuilt: voxelA.IsArchitectural || voxelA.IsPlayerBuilt
                            );
                            rowMask |= (ushort)(1 << i);
                        }
                        else
                        {
                            // Air/Fluid at q, Solid at q+1 -> Face on B pointing in -d direction
                            // voxelB is at q+1. Only emit if voxelB is inside this chunk (q < dimD - 1).
                            if (q >= dimD - 1)
                            {
                                continue;
                            }

                            bool isArchB = architecturalOnly || IsArchitecturalVoxel(in voxelB);
                            bool hasGrassB = false;
                            if (canHaveGrassInChunk && !isArchB && d != 1)
                            {
                                int by = d == 0 ? i : j;
                                if (IsGrassEligibleSoil(voxelB.Material, chunkWorldY + by))
                                {
                                    ref readonly Voxel aboveB = ref slab[idxB + SlabStrideY];
                                    hasGrassB = !aboveB.IsSolid && !aboveB.IsFluid;
                                }
                            }
                            byte turfB = hasGrassB ? voxelB.Sliders.FloraTurfGrowthByte : (byte)0;
                            mask[maskRowBase + i] = new FaceMask(
                                exists: true,
                                facingPositive: false,
                                material: voxelB.Material,
                                temperatureK: voxelB.TemperatureK,
                                bioluminescence: voxelB.Bioluminescence,
                                mudSilt: 0,
                                isFluid: false,
                                hasGrassTurf: hasGrassB,
                                moisture: voxelB.Sliders.MoistureByte,
                                floraGrowth: turfB,
                                aggregateGravel: voxelB.Sliders.AggregateGravelByte,
                                isArchitectural: isArchB,
                                isBuilt: voxelB.IsArchitectural || voxelB.IsPlayerBuilt
                            );
                            rowMask |= (ushort)(1 << i);
                        }
                    }

                    rowBits[j] = rowMask;
                    sliceMask |= rowMask;
                }

                if (sliceMask == 0)
                {
                    continue;
                }

                // Step 2: Greedy 2D quad merging over the slice mask using per-row bitmasks
                for (int j = 0; j < dimV; j++)
                {
                    while (rowBits[j] != 0)
                    {
                        int i = BitOperations.TrailingZeroCount(rowBits[j]);
                        int cellIdx = (j * dimU) + i;
                        FaceMask currentFace = mask[cellIdx];

                        // Determine width of continuous matching faces along u axis
                        int width = 1;
                        if (!currentFace.IsFractional)
                        {
                            uint bits = (uint)rowBits[j] >> (i + 1);
                            while ((bits & 1u) != 0 && mask[cellIdx + width].EqualsNonFractional(currentFace))
                            {
                                width++;
                                bits >>= 1;
                            }
                        }

                        // Determine height of continuous matching rows along v axis
                        ushort runMask = (ushort)(((1 << width) - 1) << i);
                        int height = 1;
                        if (!currentFace.IsFractional)
                        {
                            while (j + height < dimV && (rowBits[j + height] & runMask) == runMask)
                            {
                                int checkRowBase = ((j + height) * dimU) + i;
                                bool rowMatches = true;
                                for (int k = 0; k < width; k++)
                                {
                                    if (!mask[checkRowBase + k].EqualsNonFractional(currentFace))
                                    {
                                        rowMatches = false;
                                        break;
                                    }
                                }

                                if (!rowMatches)
                                {
                                    break;
                                }

                                height++;
                            }
                        }

                        // Clear merged bits from row bitmasks (zero mask[] struct writes needed)
                        for (int dy = 0; dy < height; dy++)
                        {
                            rowBits[j + dy] = (ushort)(rowBits[j + dy] & ~runMask);
                        }

                        // Step 3: Construct 3D merged Quad
                        Vector3 normal = Vector3.Zero;
                        if (d == 0) normal = currentFace.FacingPositive ? Vector3.UnitX : -Vector3.UnitX;
                        else if (d == 1) normal = currentFace.FacingPositive ? Vector3.UnitY : -Vector3.UnitY;
                        else if (d == 2) normal = currentFace.FacingPositive ? Vector3.UnitZ : -Vector3.UnitZ;

                        bool isUpward = d == 1 && currentFace.FacingPositive;
                        Vector4 color = VoxelColorPalette.GetVoxelVertexColor(
                            currentFace.Material,
                            currentFace.TemperatureK,
                            currentFace.Bioluminescence,
                            currentFace.MudSilt,
                            isUpward);

                        if (currentFace.IsFluid && currentFace.IsFractional)
                        {
                            if (d == 1 && currentFace.FacingPositive)
                            {
                                // Top sloped fluid quad (X=j, Y=q, Z=i)
                                (int cellX, int cellY, int cellZ) = MapAxes(1, 2, 0, q, i, j);
                                int wx0 = cellX + offsetX;
                                int wy0 = cellY + offsetY;
                                int wz0 = cellZ + offsetZ;
                                float y00 = GetFluidCornerElevation(queryVolume, wx0, wy0, wz0) - offsetY;
                                float y10 = GetFluidCornerElevation(queryVolume, wx0 + 1, wy0, wz0) - offsetY;
                                float y11 = GetFluidCornerElevation(queryVolume, wx0 + 1, wy0, wz0 + 1) - offsetY;
                                float y01 = GetFluidCornerElevation(queryVolume, wx0, wy0, wz0 + 1) - offsetY;

                                Vector3 fv0 = new(cellX, y00, cellZ);
                                Vector3 fv1 = new(cellX, y01, cellZ + 1);
                                Vector3 fv2 = new(cellX + 1, y11, cellZ + 1);
                                Vector3 fv3 = new(cellX + 1, y10, cellZ);

                                float minY = MathF.Min(MathF.Min(y00, y10), MathF.Min(y11, y01));
                                float maxY = MathF.Max(MathF.Max(y00, y10), MathF.Max(y11, y01));
                                bool isFlat = (maxY - minY) < 1e-4f;

                                Vector3 n00 = isFlat ? Vector3.UnitY : ComputeFluidCornerNormal(queryVolume, wx0, wy0, wz0, y00 + offsetY);
                                Vector3 n01 = isFlat ? Vector3.UnitY : ComputeFluidCornerNormal(queryVolume, wx0, wy0, wz0 + 1, y01 + offsetY);
                                Vector3 n11 = isFlat ? Vector3.UnitY : ComputeFluidCornerNormal(queryVolume, wx0 + 1, wy0, wz0 + 1, y11 + offsetY);
                                Vector3 n10 = isFlat ? Vector3.UnitY : ComputeFluidCornerNormal(queryVolume, wx0 + 1, wy0, wz0, y10 + offsetY);

                                Vector3 norm = Vector3.Cross(fv2 - fv0, fv3 - fv1);
                                if (norm.Y < 0) norm = -norm;
                                norm = norm == Vector3.Zero ? Vector3.UnitY : Vector3.Normalize(norm);

                                // Choose flatter quad triangulation diagonal so +X/+Z and -X/-Z shorelines stay symmetric
                                bool flipDiagonal = MathF.Abs(y00 - y11) > MathF.Abs(y10 - y01) + 1e-4f;
                                if (flipDiagonal)
                                {
                                    outputMesh.AddFluidQuad(fv1, fv2, fv3, fv0, norm, color, 1f, 1f);
                                    int baseV = outputMesh.FluidVertexCount - 4;
                                    outputMesh.FluidNormals[baseV + 0] = n01;
                                    outputMesh.FluidNormals[baseV + 1] = n11;
                                    outputMesh.FluidNormals[baseV + 2] = n10;
                                    outputMesh.FluidNormals[baseV + 3] = n00;
                                }
                                else
                                {
                                    outputMesh.AddFluidQuad(fv0, fv1, fv2, fv3, norm, color, 1f, 1f);
                                    int baseV = outputMesh.FluidVertexCount - 4;
                                    outputMesh.FluidNormals[baseV + 0] = n00;
                                    outputMesh.FluidNormals[baseV + 1] = n01;
                                    outputMesh.FluidNormals[baseV + 2] = n11;
                                    outputMesh.FluidNormals[baseV + 3] = n10;
                                }
                            }
                            else if (d == 0)
                            {
                                if (currentFace.FacingPositive)
                                {
                                    // East face (+X)
                                    (int cellX, int cellY, int cellZ) = MapAxes(0, 1, 2, q, i, j);
                                    float y10 = GetFluidCornerElevation(queryVolume, cellX + 1 + offsetX, cellY + offsetY, cellZ + offsetZ) - offsetY;
                                    float y11 = GetFluidCornerElevation(queryVolume, cellX + 1 + offsetX, cellY + offsetY, cellZ + 1 + offsetZ) - offsetY;

                                    Vector3 fv0 = new(cellX + 1, cellY, cellZ);
                                    Vector3 fv1 = new(cellX + 1, y10, cellZ);
                                    Vector3 fv2 = new(cellX + 1, y11, cellZ + 1);
                                    Vector3 fv3 = new(cellX + 1, cellY, cellZ + 1);

                                    outputMesh.AddFluidQuad(fv0, fv1, fv2, fv3, Vector3.UnitX, color, 1f, Math.Max(y10, y11) - cellY);
                                }
                                else
                                {
                                    // West face (-X)
                                    (int cellX, int cellY, int cellZ) = MapAxes(0, 1, 2, q + 1, i, j);
                                    float y00 = GetFluidCornerElevation(queryVolume, cellX + offsetX, cellY + offsetY, cellZ + offsetZ) - offsetY;
                                    float y01 = GetFluidCornerElevation(queryVolume, cellX + offsetX, cellY + offsetY, cellZ + 1 + offsetZ) - offsetY;

                                    Vector3 fv0 = new(cellX, cellY, cellZ);
                                    Vector3 fv1 = new(cellX, cellY, cellZ + 1);
                                    Vector3 fv2 = new(cellX, y01, cellZ + 1);
                                    Vector3 fv3 = new(cellX, y00, cellZ);

                                    outputMesh.AddFluidQuad(fv0, fv1, fv2, fv3, -Vector3.UnitX, color, 1f, Math.Max(y00, y01) - cellY);
                                }
                            }
                            else if (d == 2)
                            {
                                if (currentFace.FacingPositive)
                                {
                                    // South face (+Z)
                                    (int cellX, int cellY, int cellZ) = MapAxes(2, 0, 1, q, i, j);
                                    float y01 = GetFluidCornerElevation(queryVolume, cellX + offsetX, cellY + offsetY, cellZ + 1 + offsetZ) - offsetY;
                                    float y11 = GetFluidCornerElevation(queryVolume, cellX + 1 + offsetX, cellY + offsetY, cellZ + 1 + offsetZ) - offsetY;

                                    Vector3 fv0 = new(cellX, cellY, cellZ + 1);
                                    Vector3 fv1 = new(cellX + 1, cellY, cellZ + 1);
                                    Vector3 fv2 = new(cellX + 1, y11, cellZ + 1);
                                    Vector3 fv3 = new(cellX, y01, cellZ + 1);

                                    outputMesh.AddFluidQuad(fv0, fv1, fv2, fv3, Vector3.UnitZ, color, 1f, Math.Max(y01, y11) - cellY);
                                }
                                else
                                {
                                    // North face (-Z)
                                    (int cellX, int cellY, int cellZ) = MapAxes(2, 0, 1, q + 1, i, j);
                                    float y00 = GetFluidCornerElevation(queryVolume, cellX + offsetX, cellY + offsetY, cellZ + offsetZ) - offsetY;
                                    float y10 = GetFluidCornerElevation(queryVolume, cellX + 1 + offsetX, cellY + offsetY, cellZ + offsetZ) - offsetY;

                                    Vector3 fv0 = new(cellX, cellY, cellZ);
                                    Vector3 fv1 = new(cellX, y00, cellZ);
                                    Vector3 fv2 = new(cellX + 1, y10, cellZ);
                                    Vector3 fv3 = new(cellX + 1, cellY, cellZ);

                                    outputMesh.AddFluidQuad(fv0, fv1, fv2, fv3, -Vector3.UnitZ, color, 1f, Math.Max(y00, y10) - cellY);
                                }
                            }
                        }
                        else
                        {
                            // Standard greedy merged quad for flat fluid or solid terrain
                            Vector3 v0 = CreateVertex(d, u, v, q + 1, i, j);
                            Vector3 v1 = CreateVertex(d, u, v, q + 1, i + width, j);
                            Vector3 v2 = CreateVertex(d, u, v, q + 1, i + width, j + height);
                            Vector3 v3 = CreateVertex(d, u, v, q + 1, i, j + height);

                            // Adjust winding order for facing direction so normal faces outwards
                            float uvWidth = currentFace.HasGrassTurf
                                ? -width
                                : (currentFace.IsArchitectural ? (5000f + width) : width);
                            float moisture01 = currentFace.Moisture / 255.0f;
                            float gravel01 = currentFace.AggregateGravel / 255.0f;
                            // UV2.Y: flora growth (integer 0..255) + gravel fraction, plus 256 x the look code (VoxelSurfaceLookTable:
                            // the material id, + 512 when built). The shader reads the code for the face look of the material.
                            float packedY = currentFace.FloraGrowth + Math.Clamp(gravel01, 0.0f, 0.98f) // 0.98: the float step at the look code band must not round the fraction up to the next integer
                                + (LookCodeStride * VoxelSurfaceLookTable.CodeOf(currentFace.Material, currentFace.IsBuilt));
                            // UV2.X: moisture [0..1], or the frost index as a negative value [-1..0) on frosted ground.
                            float frost = (currentFace.IsFluid || currentFace.IsArchitectural)
                                ? 0.0f
                                : SurfaceFrostIndex(chunk.Coord, (v0 + v2) * 0.5f);
                            Vector2 uv2 = new Vector2(frost > 0.0f ? -frost : moisture01, packedY);

                            if (currentFace.IsFluid)
                            {
                                if (currentFace.FacingPositive)
                                {
                                    outputMesh.AddFluidQuad(v0, v1, v2, v3, normal, color, width, height);
                                }
                                else
                                {
                                    outputMesh.AddFluidQuad(v0, v3, v2, v1, normal, color, width, height);
                                }
                            }
                            else
                            {
                                if (currentFace.FacingPositive)
                                {
                                    outputMesh.AddQuad(v0, v1, v2, v3, normal, color, uvWidth, height, uv2);
                                }
                                else
                                {
                                    outputMesh.AddQuad(v0, v3, v2, v1, normal, color, uvWidth, height, uv2);
                                }
                            }
                        }

                    }
                }
            }
        }
    }

    /// <summary>
    /// Computes the top Y elevation for a fluid corner at grid corner (cornerX, cornerZ) for a cell at cellY.
    /// Smooths corner elevations across multi-neighbor fluid cells (1/7 to 7/7 depth), applies a subtle concave
    /// capillary meniscus lift (+0.05m to +0.075m) along solid terrain contacts, and feathers curved/diagonal
    /// shoreline and waterfall edges symmetrically without emitting tilted 1m squares.
    /// </summary>
    public static float GetFluidCornerElevation(IVoxelVolume volume, int cornerX, int cellY, int cornerZ)
    {
        if (!TryComputeBaseFluidCornerElevation(
                volume, cornerX, cellY, cornerZ,
                out float baseElev, out float avg, out int openEdgeCount, out int solidCount,
                out bool hasFloor, out bool hasDepthVariance, out bool hasDryBank))
        {
            return cellY + 1.0f;
        }

        if (openEdgeCount > 0 && (hasFloor || hasDryBank))
        {
            // Multi-neighbor smoothing along shoreline corners so curved and +X/+Z transitions feather coherently.
            float sum = baseElev * 2.0f;
            int weight = 2;
            for (int dir = 0; dir < 4; dir++)
            {
                int nx = cornerX + (dir == 0 ? -1 : (dir == 1 ? 1 : 0));
                int nz = cornerZ + (dir == 2 ? -1 : (dir == 3 ? 1 : 0));
                if (TryComputeBaseFluidCornerElevation(
                        volume, nx, cellY, nz,
                        out float nbElev, out _, out int nbOpen, out _, out bool nbFloor, out _, out bool nbDryBank) &&
                    nbOpen > 0 &&
                    (hasDryBank ? nbDryBank : nbFloor))
                {
                    sum += nbElev;
                    weight++;
                }
            }

            float minLip = MathF.Min(hasDryBank ? 0.042f : 0.045f, avg);
            float maxCap = hasDryBank ? MathF.Min(0.06f, avg) : avg;
            return Math.Clamp(sum / weight, cellY + minLip, cellY + maxCap);
        }

        if (hasDepthVariance && hasFloor && openEdgeCount == 0 && solidCount == 0)
        {
            // Smooth partial-depth ripples across adjacent non-shoreline fluid corners on solid floors.
            float sum = baseElev * 2.0f;
            int weight = 2;
            for (int dir = 0; dir < 4; dir++)
            {
                int nx = cornerX + (dir == 0 ? -1 : (dir == 1 ? 1 : 0));
                int nz = cornerZ + (dir == 2 ? -1 : (dir == 3 ? 1 : 0));
                if (TryComputeBaseFluidCornerElevation(
                        volume, nx, cellY, nz,
                        out float nbElev, out _, out int nbOpen, out int nbSolid, out _, out _, out _) &&
                    nbOpen == 0 && nbSolid == 0)
                {
                    sum += nbElev;
                    weight++;
                }
            }
            return sum / weight;
        }

        return baseElev;
    }

    private static bool TryComputeBaseFluidCornerElevation(
        IVoxelVolume volume,
        int cornerX,
        int cellY,
        int cornerZ,
        out float elevation,
        out float avg,
        out int openEdgeCount,
        out int solidCount,
        out bool hasFloor,
        out bool hasDepthVariance,
        out bool hasDryBank)
    {
        int fluidCount = 0;
        solidCount = 0;
        int solidWallAboveCount = 0;
        int dryBankCount = 0;
        int waterfallDropCount = 0;
        float depthSum = 0f;
        float minDepth = float.MaxValue;
        float maxDepth = float.MinValue;
        bool hasFluidAbove = false;
        bool hasSolidAboveFluid = false;
        hasFloor = false;

        for (int dz = -1; dz <= 0; dz++)
        {
            for (int dx = -1; dx <= 0; dx++)
            {
                int nx = cornerX + dx;
                int nz = cornerZ + dz;

                Voxel above = volume.GetVoxel(nx, cellY + 1, nz);
                if (above.IsFluid)
                {
                    hasFluidAbove = true;
                }

                Voxel cur = volume.GetVoxel(nx, cellY, nz);
                if (cur.IsFluid)
                {
                    if (above.IsSolid)
                    {
                        hasSolidAboveFluid = true;
                    }
                    if (!hasFloor && volume.GetVoxel(nx, cellY - 1, nz).IsSolid)
                    {
                        hasFloor = true;
                    }

                    float fraction;
                    if (cur.FluidVolume > 0 && cur.FluidVolume < 36)
                    {
                        fraction = Math.Max(0.04f, cur.FluidVolume / 255.0f);
                    }
                    else if (cur.CustomData.RawValue > 0 && cur.CustomData.RawValue <= 7)
                    {
                        fraction = cur.CustomData.RawValue / 7.0f;
                    }
                    else if (cur.FluidVolume > 0)
                    {
                        fraction = cur.FluidVolume / 255.0f;
                    }
                    else
                    {
                        fraction = 1.0f;
                    }
                    depthSum += fraction;
                    if (fraction < minDepth) minDepth = fraction;
                    if (fraction > maxDepth) maxDepth = fraction;
                    fluidCount++;
                }
                else if (cur.IsSolid)
                {
                    solidCount++;
                    if (above.IsSolid)
                    {
                        solidWallAboveCount++;
                    }
                }
                else
                {
                    if (volume.GetVoxel(nx, cellY - 1, nz).IsSolid)
                    {
                        dryBankCount++;
                    }
                    else
                    {
                        waterfallDropCount++;
                    }
                }
            }
        }

        if (hasFluidAbove || fluidCount == 0)
        {
            elevation = cellY + 1.0f;
            avg = 1.0f;
            openEdgeCount = 0;
            hasDepthVariance = false;
            hasDryBank = false;
            return false;
        }

        avg = depthSum / fluidCount;
        hasDepthVariance = (maxDepth - minDepth) > 0.01f;
        openEdgeCount = dryBankCount + waterfallDropCount;
        hasDryBank = dryBankCount > 0;

        if (openEdgeCount > 0 && (hasFloor || hasDryBank))
        {
            if (hasDryBank)
            {
                // Corners touching dry solid terrain taper smoothly down to 0.03f..0.06f above ground contact
                // without leaving a flat/stepped shelf, regardless of FluidVolume == 255.
                float minLip = MathF.Min(0.042f, avg);
                float shoreTarget = openEdgeCount switch
                {
                    1 => 0.058f,
                    2 => 0.048f,
                    _ => 0.042f
                };
                float contoured = Math.Clamp(MathF.Min(avg * 0.55f, shoreTarget), minLip, avg);
                elevation = cellY + contoured;
                return true;
            }

            float minDropLip = MathF.Min(0.045f, avg);
            float taperFactor;
            if (solidCount > 0)
            {
                // Smoothly bridge solid terrain wall contacts to open waterfall drop lips
                taperFactor = openEdgeCount == 1 ? 0.72f : 0.42f;
            }
            else
            {
                taperFactor = openEdgeCount switch
                {
                    1 => 0.55f,
                    2 => 0.14f,
                    _ => 0.06f
                };
            }
            float feathered = Math.Clamp(avg * taperFactor, minDropLip, avg);
            elevation = cellY + feathered;
            return true;
        }

        if (solidCount > 0 && !hasSolidAboveFluid)
        {
            float lift = solidWallAboveCount > 0
                ? (solidCount >= 2 ? 0.075f : 0.060f)
                : (solidCount >= 2 ? 0.060f : 0.050f);
            float maxElevation = solidWallAboveCount > 0 ? 1.08f : (avg < 0.99f ? 1.02f : 1.055f);
            elevation = cellY + MathF.Min(avg + lift, maxElevation);
            return true;
        }

        elevation = cellY + avg;
        return true;
    }

    private static bool HasFluidCorner(IVoxelVolume volume, int cornerX, int cellY, int cornerZ)
    {
        for (int dz = -1; dz <= 0; dz++)
        {
            for (int dx = -1; dx <= 0; dx++)
            {
                if (volume.GetVoxel(cornerX + dx, cellY, cornerZ + dz).IsFluid)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static Vector3 ComputeFluidCornerNormal(IVoxelVolume volume, int cornerX, int cellY, int cornerZ, float centerY)
    {
        bool hasNegX = HasFluidCorner(volume, cornerX - 1, cellY, cornerZ);
        bool hasPosX = HasFluidCorner(volume, cornerX + 1, cellY, cornerZ);
        bool hasNegZ = HasFluidCorner(volume, cornerX, cellY, cornerZ - 1);
        bool hasPosZ = HasFluidCorner(volume, cornerX, cellY, cornerZ + 1);

        float hNegX = hasNegX ? GetFluidCornerElevation(volume, cornerX - 1, cellY, cornerZ) : centerY;
        float hPosX = hasPosX ? GetFluidCornerElevation(volume, cornerX + 1, cellY, cornerZ) : centerY;
        float hNegZ = hasNegZ ? GetFluidCornerElevation(volume, cornerX, cellY, cornerZ - 1) : centerY;
        float hPosZ = hasPosZ ? GetFluidCornerElevation(volume, cornerX, cellY, cornerZ + 1) : centerY;

        float dhdx = (hasNegX && hasPosX) ? (hPosX - hNegX) * 0.5f : (hasPosX ? (hPosX - centerY) : (hasNegX ? (centerY - hNegX) : 0.0f));
        float dhdz = (hasNegZ && hasPosZ) ? (hPosZ - hNegZ) * 0.5f : (hasPosZ ? (hPosZ - centerY) : (hasNegZ ? (centerY - hNegZ) : 0.0f));

        Vector3 grad = new(-dhdx, 1.0f, -dhdz);
        return Vector3.Normalize(grad);
    }

    private static bool HasUnequalFluidNeighborSlab(ReadOnlySpan<Voxel> slab, int x, int y, int z, byte myDepth, byte myVolume)
    {
        int centerIdx = SlabIdx(x, y, z);
        const int strideY = SlabStride;
        const int strideZ = SlabStride * SlabStride;

        // Submerged fluid blocks have a flat top at y + 1.0f and can greedy-merge cleanly
        if (slab[centerIdx + strideY].IsFluid)
        {
            return false;
        }
        bool sourceHasSolidFloor = slab[centerIdx - strideY].IsSolid;
        bool sourceHasSolidAbove = slab[centerIdx + strideY].IsSolid;

        for (int dz = -1; dz <= 1; dz++)
        {
            int rowIdx = centerIdx + (dz * strideZ);
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                int nbIdx = rowIdx + dx;
                ref readonly Voxel nb = ref slab[nbIdx];
                if (nb.IsFluid)
                {
                    byte nDepth = nb.CustomData.RawValue > 0 && nb.CustomData.RawValue <= 7
                        ? nb.CustomData.RawValue
                        : (nb.FluidVolume > 0 ? nb.FluidDepth1To7 : (byte)7);
                    if (nDepth != myDepth) return true;
                    if (nb.FluidVolume != myVolume && (nb.FluidVolume > 0 || myVolume > 0)) return true;
                    if (slab[nbIdx - strideY].IsSolid != sourceHasSolidFloor) return true;
                }
                else if (nb.IsSolid)
                {
                    // Capillary meniscus lift along solid terrain contact edges (when surface is open above)
                    if (!sourceHasSolidAbove)
                    {
                        return true;
                    }
                }
                else if (sourceHasSolidFloor)
                {
                    // Shoreline edge over dry ground or waterfall lip over open drop-off tapers smoothly
                    return true;
                }
            }
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsGrassEligibleSoil(MaterialId mat, int worldY)
    {
        // Only surface soil blocks (Loam, Clay, Silt, Peat, Humus — excluding desert Sand and all rock/wood)
        // at surface elevations (worldY >= 14) with open air directly above grow grass turf!
        return worldY >= 14 && (GetMaterialFlags(mat) & MatFlagGrassSoil) != 0;
    }

    private static int GetDimension(int axis) => axis switch
    {
        0 => VoxelChunk.SizeX,
        1 => VoxelChunk.SizeY,
        2 => VoxelChunk.SizeZ,
        _ => 16
    };

    private static (int X, int Y, int Z) MapAxes(int axisD, int axisU, int axisV, int posD, int posU, int posV)
    {
        return axisD switch
        {
            0 => (posD, posU, posV), // D=X, U=Y, V=Z
            1 => (posV, posD, posU), // D=Y, U=Z, V=X
            _ => (posU, posV, posD)  // D=Z, U=X, V=Y
        };
    }

    private static Vector3 CreateVertex(int axisD, int axisU, int axisV, float posD, float posU, float posV)
    {
        return axisD switch
        {
            0 => new Vector3(posD, posU, posV),
            1 => new Vector3(posV, posD, posU),
            _ => new Vector3(posU, posV, posD)
        };
    }
}
