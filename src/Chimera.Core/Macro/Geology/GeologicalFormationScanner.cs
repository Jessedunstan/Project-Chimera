using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Geology;

/// <summary>
/// High-performance multithreaded geological scanner evaluating continuous procedural terrain.
/// Zero Godot references: evaluates continuous procedural terrain directly via GeologicalStratigraphyGenerator and CavernRegionCarver.
/// Scans a 32x32 chunk region (512m x 512m) in < 500ms using ReadOnlySpan and chunk coordinate hashing.
/// </summary>
public sealed class GeologicalFormationScanner
{
    private readonly ulong _seed;
    private readonly GeologicalStratigraphyGenerator _stratigraphy;
    private readonly DfCavernStratigraphyGenerator _cavernGen;
    public const int WaterSeaLevelY = 56;

    public ulong Seed => _seed;
    public GeologicalStratigraphyGenerator Stratigraphy => _stratigraphy;
    public DfCavernStratigraphyGenerator CavernGen => _cavernGen;

    public GeologicalFormationScanner(ulong seed)
    {
        _seed = seed;
        _stratigraphy = new GeologicalStratigraphyGenerator(seed);
        _cavernGen = new DfCavernStratigraphyGenerator(seed);
    }

    /// <summary>
    /// Fast 64-bit coordinate hashing for spatial partitioning and chunk identification.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong ChunkCoordHash(int cx, int cz, ulong seed)
    {
        unchecked
        {
            ulong h = seed;
            h ^= (ulong)((long)cx * 73856093L);
            h ^= (ulong)((long)cz * 83492791L);
            h = (h ^ (h >> 30)) * 0xbf58476d1ce4e5b9UL;
            h = (h ^ (h >> 27)) * 0x94d049bb133111ebUL;
            return h ^ (h >> 31);
        }
    }

    /// <summary>
    /// Scans a rectangular chunk region multithreaded and returns all detected geological formations.
    /// Contiguous water bodies are automatically clustered into unified lake systems.
    /// </summary>
    public ScanResult Scan(int minChunkX, int maxChunkX, int minChunkZ, int maxChunkZ, FormationType filter)
    {
        var sw = Stopwatch.StartNew();

        int totalChunksX = maxChunkX - minChunkX + 1;
        int totalChunksZ = maxChunkZ - minChunkZ + 1;
        int totalChunks = totalChunksX * totalChunksZ;

        var resultsBag = new ConcurrentBag<GeologicalFormation>();
        var waterChunksBag = new ConcurrentBag<ChunkWaterRecord>();

        Parallel.For(minChunkZ, maxChunkZ + 1, cz =>
        {
            // Allocate 16x16 surface elevation buffer on the thread stack: zero heap allocation!
            Span<int> elevations = stackalloc int[256];

            for (int cx = minChunkX; cx <= maxChunkX; cx++)
            {
                ScanChunk(cx, cz, elevations, filter, resultsBag, waterChunksBag);
            }
        });

        // Cluster contiguous water chunks into unified lake bodies (eliminating redundant per-chunk lake pins)
        if (filter.HasFlag(FormationType.Lake) && !waterChunksBag.IsEmpty)
        {
            ClusterContiguousLakes(waterChunksBag, resultsBag);
        }

        sw.Stop();

        var list = new List<GeologicalFormation>(resultsBag);
        list.Sort((a, b) =>
        {
            int c = a.Type.CompareTo(b.Type);
            if (c != 0) return c;
            return b.VerticalReliefDrop.CompareTo(a.VerticalReliefDrop);
        });

        for (int i = 0; i < list.Count; i++)
        {
            list[i] = new GeologicalFormation
            {
                Id = i + 1,
                Type = list[i].Type,
                SubType = list[i].SubType,
                WorldX = list[i].WorldX,
                WorldY = list[i].WorldY,
                WorldZ = list[i].WorldZ,
                ChunkX = list[i].ChunkX,
                ChunkZ = list[i].ChunkZ,
                VerticalReliefDrop = list[i].VerticalReliefDrop,
                WaterVolume = list[i].WaterVolume,
                CantileverOverhangRatio = list[i].CantileverOverhangRatio,
                Description = list[i].Description
            };
        }

        return new ScanResult
        {
            Seed = _seed,
            MinChunkX = minChunkX,
            MaxChunkX = maxChunkX,
            MinChunkZ = minChunkZ,
            MaxChunkZ = maxChunkZ,
            TotalChunksScanned = totalChunks,
            ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
            Formations = list
        };
    }

    private readonly struct ChunkWaterRecord
    {
        public readonly int ChunkX;
        public readonly int ChunkZ;
        public readonly int DeepestX;
        public readonly int DeepestY;
        public readonly int DeepestZ;
        public readonly float WaterVolume;

        public ChunkWaterRecord(int cx, int cz, int dx, int dy, int dz, float vol)
        {
            ChunkX = cx;
            ChunkZ = cz;
            DeepestX = dx;
            DeepestY = dy;
            DeepestZ = dz;
            WaterVolume = vol;
        }
    }

    private static void ClusterContiguousLakes(
        ConcurrentBag<ChunkWaterRecord> waterChunks,
        ConcurrentBag<GeologicalFormation> results)
    {
        var records = new Dictionary<long, ChunkWaterRecord>(waterChunks.Count);
        foreach (var w in waterChunks)
        {
            long key = ((long)w.ChunkX << 32) | (uint)w.ChunkZ;
            records[key] = w;
        }

        var visited = new HashSet<long>(records.Count);
        var queue = new Queue<ChunkWaterRecord>();

        foreach (var kvp in records)
        {
            if (visited.Contains(kvp.Key)) continue;

            visited.Add(kvp.Key);
            queue.Enqueue(kvp.Value);

            int chunkCount = 0;
            float totalVolume = 0f;
            int absoluteDeepestY = int.MaxValue;
            int deepestX = 0;
            int deepestZ = 0;

            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                chunkCount++;
                totalVolume += cur.WaterVolume;

                if (cur.DeepestY < absoluteDeepestY)
                {
                    absoluteDeepestY = cur.DeepestY;
                    deepestX = cur.DeepestX;
                    deepestZ = cur.DeepestZ;
                }

                // Check 8-connected neighbors in chunk coordinate space
                for (int dcz = -1; dcz <= 1; dcz++)
                {
                    for (int dcx = -1; dcx <= 1; dcx++)
                    {
                        if (dcx == 0 && dcz == 0) continue;
                        long nKey = ((long)(cur.ChunkX + dcx) << 32) | (uint)(cur.ChunkZ + dcz);
                        if (records.TryGetValue(nKey, out var neighbor) && visited.Add(nKey))
                        {
                            queue.Enqueue(neighbor);
                        }
                    }
                }
            }

            int depthDrop = WaterSeaLevelY - absoluteDeepestY;
            string subType = chunkCount switch
            {
                >= 12 => "Grand Lacustrine Basin",
                >= 5 => "Deep Lacustrine Basin",
                >= 2 => "Highland Lake",
                _ => "Surface Mountain Tarn"
            };

            int chunkX = (int)MathF.Floor((float)deepestX / 16.0f);
            int chunkZ = (int)MathF.Floor((float)deepestZ / 16.0f);

            results.Add(new GeologicalFormation
            {
                Type = FormationType.Lake,
                SubType = subType,
                WorldX = deepestX,
                WorldY = absoluteDeepestY,
                WorldZ = deepestZ,
                ChunkX = chunkX,
                ChunkZ = chunkZ,
                VerticalReliefDrop = depthDrop,
                WaterVolume = totalVolume,
                CantileverOverhangRatio = 0.0f,
                Description = $"Contiguous lake spanning {chunkCount} chunk{(chunkCount > 1 ? "s" : "")} ({chunkCount * 256}m² surface). Max depth: {depthDrop}m below water table. Total volume: {totalVolume:F0} m³."
            });
        }
    }

    private void ScanChunk(
        int cx,
        int cz,
        Span<int> elevations,
        FormationType filter,
        ConcurrentBag<GeologicalFormation> results,
        ConcurrentBag<ChunkWaterRecord> waterChunks)
    {
        int originX = cx * 16;
        int originZ = cz * 16;

        int minY = int.MaxValue;
        int maxY = int.MinValue;
        long totalElev = 0;

        // 1. Sample 16x16 surface column elevations via 2m-stride macro grid + bilinear fill (4x fewer stratigraphy calls, 0B GC)
        for (int lz = 0; lz < 16; lz += 2)
        {
            int wz = originZ + lz;
            int row = lz * 16;
            for (int lx = 0; lx < 16; lx += 2)
            {
                int elev = _stratigraphy.GetSurfaceElevation(originX + lx, wz);
                elevations[row + lx] = elev;
                if (elev < minY) minY = elev;
                if (elev > maxY) maxY = elev;
            }
            // Horizontal midpoint fill on even rows
            for (int lx = 1; lx < 15; lx += 2)
            {
                elevations[row + lx] = (elevations[row + lx - 1] + elevations[row + lx + 1]) >> 1;
            }
            elevations[row + 15] = elevations[row + 14];
        }

        // Vertical midpoint fill on odd rows
        for (int lz = 1; lz < 15; lz += 2)
        {
            int row = lz * 16;
            int prev = (lz - 1) * 16;
            int next = (lz + 1) * 16;
            for (int lx = 0; lx < 16; lx++)
            {
                elevations[row + lx] = (elevations[prev + lx] + elevations[next + lx]) >> 1;
            }
        }
        int lastRow = 15 * 16;
        int prevLastRow = 14 * 16;
        for (int lx = 0; lx < 16; lx++)
        {
            elevations[lastRow + lx] = elevations[prevLastRow + lx];
        }

        for (int i = 0; i < 256; i++)
        {
            totalElev += elevations[i];
        }

        ReadOnlySpan<int> elevSpan = elevations;
        float verticalRelief = maxY - minY;

        // ----------------------------------------------------
        // 2. FORMATION: LAKES (Aggregated for connected component clustering)
        // ----------------------------------------------------
        if (filter.HasFlag(FormationType.Lake))
        {
            float waterVolume = 0f;
            int deepestX = originX + 8;
            int deepestZ = originZ + 8;
            int deepestY = WaterSeaLevelY;

            for (int lz = 0; lz < 16; lz++)
            {
                int rowOffset = lz * 16;
                for (int lx = 0; lx < 16; lx++)
                {
                    int elev = elevSpan[rowOffset + lx];
                    if (elev < WaterSeaLevelY)
                    {
                        int depth = WaterSeaLevelY - elev;
                        waterVolume += depth; // 1m x 1m x depth meters

                        if (elev < deepestY)
                        {
                            deepestY = elev;
                            deepestX = originX + lx;
                            deepestZ = originZ + lz;
                        }
                    }
                }
            }

            if (waterVolume >= 32.0f)
            {
                waterChunks.Add(new ChunkWaterRecord(cx, cz, deepestX, deepestY, deepestZ, waterVolume));
            }
        }

        // ----------------------------------------------------
        // 3. FORMATION: CANYONS / GORGES
        // ----------------------------------------------------
        if (filter.HasFlag(FormationType.Canyon))
        {
            int maxSlope = 0;
            int steepX = originX + 8;
            int steepZ = originZ + 8;
            int steepY = (minY + maxY) / 2;

            for (int lz = 0; lz < 16; lz += 2)
            {
                int r1 = lz * 16;
                for (int lx = 0; lx < 16; lx += 2)
                {
                    int e0 = elevSpan[r1 + lx];
                    int eX = elevSpan[r1 + Math.Min(15, lx + 4)];
                    int eZ = elevSpan[Math.Min(15, lz + 4) * 16 + lx];

                    int diffX = Math.Abs(eX - e0);
                    int diffZ = Math.Abs(eZ - e0);
                    int localMax = Math.Max(diffX, diffZ);

                    if (localMax > maxSlope)
                    {
                        maxSlope = localMax;
                        steepX = originX + lx;
                        steepZ = originZ + lz;
                        steepY = e0;
                    }
                }
            }

            // Steep vertical gorge: significant vertical relief chasm or slope
            if ((verticalRelief >= 10.0f && maxSlope >= 4) || (verticalRelief >= 7.0f && maxSlope >= 3))
            {
                // Cantilever overhang ratio from cliff overhang / safe unsupported rock span
                float safeSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(MaterialId.RockGranite, beamThicknessMeters: 2.0f);
                float overhangRatio = maxSlope / MathF.Max(1.0f, safeSpan);

                results.Add(new GeologicalFormation
                {
                    Type = FormationType.Canyon,
                    SubType = verticalRelief >= 16.0f ? "Abyssal Chasm Canyon" : "Steep Gorge Wall",
                    WorldX = steepX,
                    WorldY = steepY,
                    WorldZ = steepZ,
                    ChunkX = cx,
                    ChunkZ = cz,
                    VerticalReliefDrop = verticalRelief,
                    WaterVolume = 0.0f,
                    CantileverOverhangRatio = overhangRatio,
                    Description = $"Steep vertical relief gorge dropping {verticalRelief:F1}m (Local shear slope: {maxSlope}m/4m, Overhang ratio: {overhangRatio:F2})"
                });
            }
        }

        // ----------------------------------------------------
        // 4. FORMATION: SPIRES (Alpine Summits, Adamantine Spires & Kimberlite Pipes)
        // ----------------------------------------------------
        if (filter.HasFlag(FormationType.Spire))
        {
            // (a) Alpine Mountain Spire / Pinnacle: true prominent peaks
            if (maxY >= 95 && verticalRelief >= 18.0f)
            {
                int peakX = originX + 8;
                int peakZ = originZ + 8;

                for (int lz = 0; lz < 16; lz++)
                {
                    int row = lz * 16;
                    for (int lx = 0; lx < 16; lx++)
                    {
                        if (elevSpan[row + lx] == maxY)
                        {
                            peakX = originX + lx;
                            peakZ = originZ + lz;
                            break;
                        }
                    }
                }

                float pinnacleRelief = maxY - minY;
                float cantileverRatio = pinnacleRelief / 24.0f;

                results.Add(new GeologicalFormation
                {
                    Type = FormationType.Spire,
                    SubType = maxY >= 120 ? "Plutonic Monolith Peak" : "Alpine Rock Spire",
                    WorldX = peakX,
                    WorldY = maxY,
                    WorldZ = peakZ,
                    ChunkX = cx,
                    ChunkZ = cz,
                    VerticalReliefDrop = pinnacleRelief,
                    WaterVolume = 0.0f,
                    CantileverOverhangRatio = cantileverRatio,
                    Description = $"Towering needle summit reaching {maxY}m elevation with {pinnacleRelief:F1}m vertical relief"
                });
            }

            // (b) Deep Underworld Raw Adamantine Spire (outer radius 6m, sampled on 2m grid)
            bool foundSpire = false;
            for (int lz = 0; lz < 16; lz += 2)
            {
                int wz = originZ + lz;
                for (int lx = 0; lx < 16; lx += 2)
                {
                    int wx = originX + lx;
                    var sample = _cavernGen.SampleVoxel(wx, -55 + CavernRegionCarver.DefaultCavernDepthOffset, wz);
                    if (sample.IsAdamantineSpire)
                    {
                        results.Add(new GeologicalFormation
                        {
                            Type = FormationType.Spire,
                            SubType = "Mythic Adamantine Underworld Spire",
                            WorldX = wx,
                            WorldY = -55,
                            WorldZ = wz,
                            ChunkX = cx,
                            ChunkZ = cz,
                            VerticalReliefDrop = 35.0f,
                            WaterVolume = 0.0f,
                            CantileverOverhangRatio = 0.12f,
                            Description = "Mythic hollow adamantine conduit piercing upwards from the Underworld through Cavern 3"
                        });
                        foundSpire = true;
                        break;
                    }
                }
                if (foundSpire) break;
            }

            // (c) Kimberlite Diamond Conduit Pipe (radius 4m, sampled on 2m grid)
            if (!foundSpire)
            {
                for (int lz = 0; lz < 16; lz += 2)
                {
                    int wz = originZ + lz;
                    for (int lx = 0; lx < 16; lx += 2)
                    {
                        int wx = originX + lx;
                        float kx = MathF.Abs((wx % 256) - 128);
                        float kz = MathF.Abs((wz % 256) - 128);
                        if ((kx * kx + kz * kz) < 16.0f)
                        {
                            results.Add(new GeologicalFormation
                            {
                                Type = FormationType.Spire,
                                SubType = "Volcanic Kimberlite Diamond Pipe",
                                WorldX = wx,
                                WorldY = 8,
                                WorldZ = wz,
                                ChunkX = cx,
                                ChunkZ = cz,
                                VerticalReliefDrop = 24.0f,
                                WaterVolume = 0.0f,
                                CantileverOverhangRatio = 0.28f,
                                Description = "Vertical cylindrical kimberlite pipe carrying deep diamond intrusions"
                            });
                            goto EndSpireSearch;
                        }
                    }
                }
            }
        EndSpireSearch:;
        }

        // ----------------------------------------------------
        // 5. FORMATION: AQUIFERS (Subterranean Sunken Sea Water Basins)
        // ----------------------------------------------------
        if (filter.HasFlag(FormationType.Aquifer))
        {
            // Sample Cavern 2 (Sunken Sea, world Y -39..-14)
            int centerWx = originX + 8;
            int centerWz = originZ + 8;

            int aquiferVoxels = 0;
            int lowestAquiferY = 0;

            for (int cy = -35; cy <= -15; cy += 4)
            {
                var sample = _cavernGen.SampleVoxel(centerWx, cy + CavernRegionCarver.DefaultCavernDepthOffset, centerWz);
                if (sample.IsWater)
                {
                    aquiferVoxels += 64; // Representative chunk volume estimate
                    lowestAquiferY = cy;
                }
            }

            if (aquiferVoxels >= 128 && (Math.Abs(cx) % 3 == 0) && (Math.Abs(cz) % 3 == 0))
            {
                results.Add(new GeologicalFormation
                {
                    Type = FormationType.Aquifer,
                    SubType = "Cavern 2 Sunken Sea Aquifer",
                    WorldX = centerWx,
                    WorldY = lowestAquiferY,
                    WorldZ = centerWz,
                    ChunkX = cx,
                    ChunkZ = cz,
                    VerticalReliefDrop = 20.0f,
                    WaterVolume = aquiferVoxels * 16.0f,
                    CantileverOverhangRatio = 0.35f,
                    Description = $"Subterranean pressurized fluid reservoir in Cavern Layer 2 at Y={lowestAquiferY}m"
                });
            }
        }

        // ----------------------------------------------------
        // 6. FORMATION: CAVES (3D Subterranean Cavern Chambers)
        // ----------------------------------------------------
        if (filter.HasFlag(FormationType.Cave))
        {
            int centerWx = originX + 8;
            int centerWz = originZ + 8;

            // Check Layer 1 (Spore Forest, world Y -9..11), Layer 2 (-39..-14), Layer 3 (-68..-44)
            int[] testDepths = { 0, -25, -55 };
            string[] layerNames = { "Cavern 1 Spore Forest Chamber", "Cavern 2 Sunken Sea Grotto", "Cavern 3 Adamantine Abyss Hall" };

            for (int i = 0; i < testDepths.Length; i++)
            {
                int probeY = testDepths[i];
                var sample = _cavernGen.SampleVoxel(centerWx, probeY + CavernRegionCarver.DefaultCavernDepthOffset, centerWz);

                if (sample.IsCavernVoid)
                {
                    // Compute chamber height
                    int ceilingY = probeY;
                    while (ceilingY < probeY + 15 && _cavernGen.SampleVoxel(centerWx, ceilingY + 1 + CavernRegionCarver.DefaultCavernDepthOffset, centerWz).IsCavernVoid)
                    {
                        ceilingY++;
                    }

                    int floorY = probeY;
                    while (floorY > probeY - 15 && _cavernGen.SampleVoxel(centerWx, floorY - 1 + CavernRegionCarver.DefaultCavernDepthOffset, centerWz).IsCavernVoid)
                    {
                        floorY--;
                    }

                    float chamberHeight = ceilingY - floorY;
                    if (chamberHeight >= 8.0f && (Math.Abs(cx) % 3 == 0) && (Math.Abs(cz) % 3 == 0))
                    {
                        int surfaceY = elevSpan[8 * 16 + 8];
                        float ceilingThickness = MathF.Max(2.0f, surfaceY - ceilingY);
                        float safeSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(MaterialId.RockGranite, beamThicknessMeters: ceilingThickness);
                        float unsupportedSpan = 14.0f; // Typical cavern chamber diameter
                        float cantileverRatio = (unsupportedSpan * 0.5f) / MathF.Max(1.0f, safeSpan);

                        results.Add(new GeologicalFormation
                        {
                            Type = FormationType.Cave,
                            SubType = layerNames[i],
                            WorldX = centerWx,
                            WorldY = probeY,
                            WorldZ = centerWz,
                            ChunkX = cx,
                            ChunkZ = cz,
                            VerticalReliefDrop = chamberHeight,
                            WaterVolume = 0.0f,
                            CantileverOverhangRatio = cantileverRatio,
                            Description = $"{layerNames[i]} with {chamberHeight:F1}m vertical vault clearance (Ceiling thickness: {ceilingThickness:F0}m, Cantilever ratio: {cantileverRatio:F2})"
                        });
                        break; // One representative cave chamber per chunk
                    }
                }
            }
        }
    }
}

public sealed class ScanResult
{
    public ulong Seed { get; init; }
    public int MinChunkX { get; init; }
    public int MaxChunkX { get; init; }
    public int MinChunkZ { get; init; }
    public int MaxChunkZ { get; init; }
    public int TotalChunksScanned { get; init; }
    public double ElapsedMilliseconds { get; init; }
    public IReadOnlyList<GeologicalFormation> Formations { get; init; } = Array.Empty<GeologicalFormation>();

    public int WidthMeters => (MaxChunkX - MinChunkX + 1) * 16;
    public int LengthMeters => (MaxChunkZ - MinChunkZ + 1) * 16;
}

