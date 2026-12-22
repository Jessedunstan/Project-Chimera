using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Geology;

/// <summary>
/// Infinite, pooled, zero-allocation macro geomorphology tile cache executing:
/// 1) Priority-Flood depression filling (Barnes 2014) with spillway lake water tables.
/// 2) D8 steepest-descent routing and topological upstream drainage accumulation A.
/// 3) Implicit time-stepped Stream Power Law: dz/dt = U - K(M) * A^m * S, where K(M)
///    is derived inversely from world-Y-anchored bedrock CompressiveFracture/ShearFracture in MaterialRegistry.
/// 4) Sediment transport/capacity deposition (alluvial silt/sand deltas & floodplains).
/// Uses a lock-free [ThreadStatic] pool of 8 tiles (64x64 cells @ 16m spacing, 768m core + 128m apron).
/// </summary>
public static class MacroGeomorphologyTileCache
{
    public const int TileGrid = 64;
    public const int ApronCells = 8;
    public const int CoreStride = TileGrid - (ApronCells * 2); // 48 cells
    public const float CellSize = 16.0f;
    public const float CoreWorldSize = CoreStride * CellSize;   // 768.0m
    private const int CellCount = TileGrid * TileGrid;
    private const int PoolSize = 8;
    private const int StreamPowerIterations = 5;
    private const float TimeStep = 0.35f;

    public sealed class GeomorphTile
    {
        public bool Valid;
        public ulong Seed;
        public int TileX;
        public int TileZ;
        public ulong LastUseTick;
        public float OriginWorldX;
        public float OriginWorldZ;

        public readonly float[] BaseElev = new float[CellCount];
        public readonly float[] Elev = new float[CellCount];
        public readonly float[] FilledElev = new float[CellCount];
        public readonly float[] LakeWaterY = new float[CellCount];
        public readonly float[] Uplift = new float[CellCount];
        public readonly float[] Erodibility = new float[CellCount];
        public readonly float[] DrainageArea = new float[CellCount];
        public readonly float[] Sediment = new float[CellCount];
        public readonly int[] FlowReceiver = new int[CellCount];
        public readonly int[] PopOrder = new int[CellCount];
        public readonly byte[] Visited = new byte[CellCount];
        public readonly int[] HeapIdx = new int[CellCount];
        public readonly float[] HeapElev = new float[CellCount];
    }

    private sealed class ThreadPoolState
    {
        public readonly GeomorphTile[] Slots = new GeomorphTile[PoolSize];
        public ulong UseCounter;

        public ThreadPoolState()
        {
            for (int i = 0; i < PoolSize; i++)
            {
                Slots[i] = new GeomorphTile();
            }
        }
    }

    [ThreadStatic]
    private static ThreadPoolState? t_pool;

    private static readonly int[] Dx8 = { -1, 0, 1, -1, 1, -1, 0, 1 };
    private static readonly int[] Dz8 = { -1, -1, -1, 0, 0, 1, 1, 1 };
    private static readonly float[] Dist8 =
    {
        CellSize * 1.4142135f, CellSize, CellSize * 1.4142135f,
        CellSize,                         CellSize,
        CellSize * 1.4142135f, CellSize, CellSize * 1.4142135f
    };

    private static ThreadPoolState GetPool() => t_pool ??= new ThreadPoolState();

    /// <summary>
    /// Samples the macro geomorphology field at infinite (worldX, worldZ) coordinates.
    /// Zero heap allocations after thread pool warm-up.
    /// </summary>
    public static void Sample(
        ulong worldSeed,
        float worldX,
        float worldZ,
        out float erodedDelta,
        out float drainageArea,
        out float sedimentDepth,
        out float lakeWaterY)
    {
        int tileX = (int)MathF.Floor(worldX / CoreWorldSize);
        int tileZ = (int)MathF.Floor(worldZ / CoreWorldSize);
        GeomorphTile tile = GetOrBakeTile(worldSeed, tileX, tileZ);

        float fx = (worldX - tile.OriginWorldX) / CellSize;
        float fz = (worldZ - tile.OriginWorldZ) / CellSize;
        fx = Math.Clamp(fx, 0.0f, TileGrid - 1.001f);
        fz = Math.Clamp(fz, 0.0f, TileGrid - 1.001f);

        int ix = (int)MathF.Floor(fx);
        int iz = (int)MathF.Floor(fz);
        float tx = fx - ix;
        float tz = fz - iz;

        int i00 = (iz * TileGrid) + ix;
        int i10 = i00 + 1;
        int i01 = i00 + TileGrid;
        int i11 = i01 + 1;

        float d00 = tile.Elev[i00] - tile.BaseElev[i00];
        float d10 = tile.Elev[i10] - tile.BaseElev[i10];
        float d01 = tile.Elev[i01] - tile.BaseElev[i01];
        float d11 = tile.Elev[i11] - tile.BaseElev[i11];
        erodedDelta = Bilerp(d00, d10, d01, d11, tx, tz);

        drainageArea = Bilerp(
            tile.DrainageArea[i00], tile.DrainageArea[i10],
            tile.DrainageArea[i01], tile.DrainageArea[i11], tx, tz);

        sedimentDepth = Bilerp(
            tile.Sediment[i00], tile.Sediment[i10],
            tile.Sediment[i01], tile.Sediment[i11], tx, tz);

        float l00 = tile.LakeWaterY[i00];
        float l10 = tile.LakeWaterY[i10];
        float l01 = tile.LakeWaterY[i01];
        float l11 = tile.LakeWaterY[i11];
        lakeWaterY = MathF.Max(MathF.Max(l00, l10), MathF.Max(l01, l11));

        // Softly taper the geomorphology delta toward 0 across the outermost 2 core cells so tile edges are always seamless.
        float localCoreX = (worldX - (tileX * CoreWorldSize)) / CoreWorldSize;
        float localCoreZ = (worldZ - (tileZ * CoreWorldSize)) / CoreWorldSize;
        float edgeFadeX = SmoothEdgeFade(localCoreX, 0.06f);
        float edgeFadeZ = SmoothEdgeFade(localCoreZ, 0.06f);
        float borderWeight = edgeFadeX * edgeFadeZ;
        erodedDelta *= borderWeight;
        sedimentDepth *= borderWeight;
        if (borderWeight < 0.15f)
        {
            lakeWaterY = float.NegativeInfinity;
        }
    }

    /// <summary>
    /// Exposes the baked tile containing (worldX, worldZ) for automated verification and diagnostics.
    /// </summary>
    public static GeomorphTile GetOrBakeTileForWorld(ulong worldSeed, float worldX, float worldZ)
    {
        int tileX = (int)MathF.Floor(worldX / CoreWorldSize);
        int tileZ = (int)MathF.Floor(worldZ / CoreWorldSize);
        return GetOrBakeTile(worldSeed, tileX, tileZ);
    }

    /// <summary>
    /// Runs an isolated 1D/2D equilibrium check for the Stream Power Law solver with explicit constant
    /// uplift U and bedrock erodibility K(M) derived from MaterialRegistry.ShearFracture.
    /// </summary>
    public static float ComputeStreamPowerEquilibriumSlope(float uplift, MaterialId bedrock, float drainageArea)
    {
        float k = ComputeErodibilityFromMaterial(bedrock);
        float aTerm = MathF.Max(1.0f, MathF.Sqrt(drainageArea));
        return uplift / MathF.Max(1e-6f, k * aTerm);
    }

    /// <summary>
    /// Maps MaterialRegistry rock fracture strength (CompressiveFracture, using ShearFracture if higher)
    /// inversely to fluvial erodibility K(M): softer rock (Shale = 50k) erodes much faster than hard rock
    /// (Granite = 130k, Basalt = 150k).
    /// </summary>
    public static float ComputeErodibilityFromMaterial(MaterialId bedrock)
    {
        var props = MaterialRegistry.GetProperties(bedrock);
        float strength = MathF.Max(10000.0f, MathF.Max(props.CompressiveFracture, props.ShearFracture));
        // Normalized relative to typical limestone (~80,000 kPa)
        return Math.Clamp(0.016f * (80000.0f / strength), 0.002f, 0.06f);
    }

    private static GeomorphTile GetOrBakeTile(ulong worldSeed, int tileX, int tileZ)
    {
        ThreadPoolState pool = GetPool();
        pool.UseCounter++;

        int evictIdx = 0;
        ulong oldestTick = ulong.MaxValue;

        for (int i = 0; i < PoolSize; i++)
        {
            GeomorphTile slot = pool.Slots[i];
            if (slot.Valid && slot.Seed == worldSeed && slot.TileX == tileX && slot.TileZ == tileZ)
            {
                slot.LastUseTick = pool.UseCounter;
                return slot;
            }

            if (!slot.Valid)
            {
                evictIdx = i;
                oldestTick = 0;
            }
            else if (slot.LastUseTick < oldestTick)
            {
                oldestTick = slot.LastUseTick;
                evictIdx = i;
            }
        }

        GeomorphTile target = pool.Slots[evictIdx];
        BakeTile(target, worldSeed, tileX, tileZ, pool.UseCounter);
        return target;
    }

    private static void BakeTile(GeomorphTile tile, ulong worldSeed, int tileX, int tileZ, ulong useTick)
    {
        tile.Valid = true;
        tile.Seed = worldSeed;
        tile.TileX = tileX;
        tile.TileZ = tileZ;
        tile.LastUseTick = useTick;
        tile.OriginWorldX = (tileX * CoreWorldSize) - (ApronCells * CellSize);
        tile.OriginWorldZ = (tileZ * CoreWorldSize) - (ApronCells * CellSize);

        float seaLevelF = GeologicalStratigraphyGenerator.DefaultSeaLevelY;

        // 1. Sample tectonic base elevation, uplift rate U, and world-Y-anchored bedrock erodibility K(M)
        for (int z = 0; z < TileGrid; z++)
        {
            float wz = tile.OriginWorldZ + (z * CellSize);
            int row = z * TileGrid;
            for (int x = 0; x < TileGrid; x++)
            {
                float wx = tile.OriginWorldX + (x * CellSize);
                int idx = row + x;

                float baseH = ContinuousBiomeBlender.CalculateTectonicBaseElevation(worldSeed, wx, wz, out TectonicPlateSample plate);
                tile.BaseElev[idx] = baseH;
                tile.Elev[idx] = baseH;
                tile.FilledElev[idx] = baseH;
                tile.LakeWaterY[idx] = float.NegativeInfinity;
                tile.Sediment[idx] = 0.0f;
                tile.DrainageArea[idx] = 1.0f;
                tile.FlowReceiver[idx] = -1;
                tile.Visited[idx] = 0;

                float uplift = (!plate.IsOceanic && plate.Convergence > 0.05f)
                    ? (plate.Convergence * plate.BoundaryProximity * 0.45f)
                    : 0.02f;
                tile.Uplift[idx] = uplift;

                MaterialId hostRock = GeologicalStratigraphyGenerator.SampleWorldAnchoredRockStatic(worldSeed, (int)wx, (int)baseH - 4, (int)wz);
                tile.Erodibility[idx] = ComputeErodibilityFromMaterial(hostRock);
            }
        }

        // 2. Priority-Flood depression filling (Barnes 2014) + spillway lakes + D8 routing
        int popCount = RunPriorityFloodAndRouting(tile, seaLevelF);

        // 3. Reverse topological order drainage accumulation A[i] (strictly increases downstream)
        for (int p = popCount - 1; p >= 0; p--)
        {
            int idx = tile.PopOrder[p];
            int rec = tile.FlowReceiver[idx];
            if (rec >= 0 && rec != idx)
            {
                tile.DrainageArea[rec] += tile.DrainageArea[idx];
            }
        }

        // 4. Time-stepped implicit Stream Power Law (stable erosion toward fluvial valley profile)
        for (int iter = 0; iter < StreamPowerIterations; iter++)
        {
            for (int p = 0; p < popCount; p++)
            {
                int idx = tile.PopOrder[p];
                float zCur = tile.Elev[idx];
                if (zCur <= seaLevelF) continue;

                int rec = tile.FlowReceiver[idx];
                if (rec < 0 || rec == idx) continue;

                float zRec = tile.Elev[rec];
                if (zRec >= zCur) continue;

                float aTerm = MathF.Sqrt(tile.DrainageArea[idx]);
                float k = tile.Erodibility[idx];
                float dx = CellSize;
                float c = (TimeStep * k * aTerm) / dx;
                float zNew = (zCur + (TimeStep * tile.Uplift[idx]) + (c * zRec)) / (1.0f + c);

                // Bound incision per tile pass to preserve smooth continuous valleys (max delta <= 14m relative to base)
                float minAllowed = MathF.Max(seaLevelF - 4.0f, tile.BaseElev[idx] - 14.0f);
                float maxAllowed = tile.BaseElev[idx] + 6.0f;
                zNew = Math.Clamp(zNew, minAllowed, maxAllowed);

                float eroded = zCur - zNew;
                tile.Elev[idx] = zNew;

                if (eroded > 0.02f)
                {
                    // Advect eroded sediment downstream and deposit where local slope drops (alluvial fans / floodplains)
                    float recSlope = MathF.Max(0.0f, zCur - zRec) / dx;
                    float capacity = aTerm * recSlope * 0.65f;
                    float incoming = tile.Sediment[idx] + eroded;
                    if (incoming > capacity)
                    {
                        float deposit = (incoming - capacity) * 0.35f;
                        tile.Sediment[rec] = MathF.Min(6.0f, tile.Sediment[rec] + deposit);
                    }
                    else
                    {
                        tile.Sediment[rec] = MathF.Min(6.0f, tile.Sediment[rec] + (eroded * 0.2f));
                    }
                }
            }
        }
    }

    private static int RunPriorityFloodAndRouting(GeomorphTile tile, float seaLevelF)
    {
        int heapSize = 0;
        int popCount = 0;

        // Seed min-heap with all perimeter cells and submerged ocean cells
        for (int z = 0; z < TileGrid; z++)
        {
            int row = z * TileGrid;
            for (int x = 0; x < TileGrid; x++)
            {
                int idx = row + x;
                bool isBorder = (x == 0 || z == 0 || x == TileGrid - 1 || z == TileGrid - 1);
                if (isBorder || tile.BaseElev[idx] <= seaLevelF)
                {
                    tile.Visited[idx] = 1;
                    tile.FilledElev[idx] = tile.BaseElev[idx];
                    HeapPush(tile.HeapIdx, tile.HeapElev, ref heapSize, idx, tile.FilledElev[idx]);
                }
            }
        }

        while (heapSize > 0)
        {
            HeapPop(tile.HeapIdx, tile.HeapElev, ref heapSize, out int cur, out float curElev);
            tile.PopOrder[popCount++] = cur;

            int cx = cur % TileGrid;
            int cz = cur / TileGrid;

            for (int dir = 0; dir < 8; dir++)
            {
                int nx = cx + Dx8[dir];
                int nz = cz + Dz8[dir];
                if ((uint)nx >= TileGrid || (uint)nz >= TileGrid) continue;

                int nIdx = (nz * TileGrid) + nx;
                if (tile.Visited[nIdx] != 0) continue;

                tile.Visited[nIdx] = 1;
                tile.FlowReceiver[nIdx] = cur;

                float rawElev = tile.BaseElev[nIdx];
                if (rawElev < curElev + 0.002f)
                {
                    float filled = curElev + 0.002f;
                    tile.FilledElev[nIdx] = filled;
                    if (filled - rawElev > 0.35f && filled > seaLevelF + 2.0f)
                    {
                        tile.LakeWaterY[nIdx] = filled;
                    }
                    HeapPush(tile.HeapIdx, tile.HeapElev, ref heapSize, nIdx, filled);
                }
                else
                {
                    tile.FilledElev[nIdx] = rawElev;
                    HeapPush(tile.HeapIdx, tile.HeapElev, ref heapSize, nIdx, rawElev);
                }
            }
        }

        return popCount;
    }

    private static void HeapPush(int[] heapIdx, float[] heapElev, ref int size, int cellIdx, float elev)
    {
        int i = size++;
        heapIdx[i] = cellIdx;
        heapElev[i] = elev;

        while (i > 0)
        {
            int parent = (i - 1) >> 1;
            if (heapElev[parent] <= heapElev[i]) break;
            (heapIdx[parent], heapIdx[i]) = (heapIdx[i], heapIdx[parent]);
            (heapElev[parent], heapElev[i]) = (heapElev[i], heapElev[parent]);
            i = parent;
        }
    }

    private static void HeapPop(int[] heapIdx, float[] heapElev, ref int size, out int cellIdx, out float elev)
    {
        cellIdx = heapIdx[0];
        elev = heapElev[0];
        size--;
        if (size == 0) return;

        heapIdx[0] = heapIdx[size];
        heapElev[0] = heapElev[size];
        int i = 0;
        while (true)
        {
            int left = (i << 1) + 1;
            if (left >= size) break;
            int right = left + 1;
            int smallest = (right < size && heapElev[right] < heapElev[left]) ? right : left;
            if (heapElev[i] <= heapElev[smallest]) break;
            (heapIdx[i], heapIdx[smallest]) = (heapIdx[smallest], heapIdx[i]);
            (heapElev[i], heapElev[smallest]) = (heapElev[smallest], heapElev[i]);
            i = smallest;
        }
    }

    private static float Bilerp(float v00, float v10, float v01, float v11, float tx, float tz)
    {
        float a = v00 + ((v10 - v00) * tx);
        float b = v01 + ((v11 - v01) * tx);
        return a + ((b - a) * tz);
    }

    private static float SmoothEdgeFade(float u, float width)
    {
        float distFromEdge = MathF.Min(u, 1.0f - u);
        if (distFromEdge >= width) return 1.0f;
        if (distFromEdge <= 0.0f) return 0.0f;
        float t = distFromEdge / width;
        return t * t * (3.0f - (2.0f * t));
    }
}
