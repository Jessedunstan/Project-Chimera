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
    private const int PoolSize = 16;
    private const int StreamPowerIterations = 12;
    private const float TimeStep = 0.40f;
    private const float OverlapBlendHalfWidth = 64.0f; // 4 cells inside the 8-cell (128m) apron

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
        public readonly float[] Runoff = new float[CellCount];
        public readonly float[] ThermalProximity = new float[CellCount];
        public readonly float[] SedimentCapacity = new float[CellCount];
        public readonly float[] LatticeFactor = new float[CellCount];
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
    /// Samples the macro geomorphology field at infinite (worldX, worldZ) coordinates using seamless
    /// overlapping apron boundary blending across adjacent 768m tiles (zero tile-seam valley pinching).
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
        float localX = worldX - (tileX * CoreWorldSize);
        float localZ = worldZ - (tileZ * CoreWorldSize);

        // Seamless overlapping apron weights across 768m seams (C1 partition of unity within the 128m apron).
        int tx0 = tileX, tx1 = tileX;
        float wx0 = 1.0f, wx1 = 0.0f;
        if (localX < OverlapBlendHalfWidth)
        {
            tx0 = tileX - 1;
            tx1 = tileX;
            float t = SmoothStep01((localX + OverlapBlendHalfWidth) / (2.0f * OverlapBlendHalfWidth));
            wx0 = 1.0f - t;
            wx1 = t;
        }
        else if (localX > CoreWorldSize - OverlapBlendHalfWidth)
        {
            tx0 = tileX;
            tx1 = tileX + 1;
            float d = CoreWorldSize - localX;
            float t = SmoothStep01((OverlapBlendHalfWidth - d) / (2.0f * OverlapBlendHalfWidth));
            wx0 = 1.0f - t;
            wx1 = t;
        }

        int tz0 = tileZ, tz1 = tileZ;
        float wz0 = 1.0f, wz1 = 0.0f;
        if (localZ < OverlapBlendHalfWidth)
        {
            tz0 = tileZ - 1;
            tz1 = tileZ;
            float t = SmoothStep01((localZ + OverlapBlendHalfWidth) / (2.0f * OverlapBlendHalfWidth));
            wz0 = 1.0f - t;
            wz1 = t;
        }
        else if (localZ > CoreWorldSize - OverlapBlendHalfWidth)
        {
            tz0 = tileZ;
            tz1 = tileZ + 1;
            float d = CoreWorldSize - localZ;
            float t = SmoothStep01((OverlapBlendHalfWidth - d) / (2.0f * OverlapBlendHalfWidth));
            wz0 = 1.0f - t;
            wz1 = t;
        }

        erodedDelta = 0.0f;
        drainageArea = 0.0f;
        sedimentDepth = 0.0f;
        lakeWaterY = float.NegativeInfinity;
        float weightSum = 0.0f;

        AccumulateTileSample(worldSeed, tx0, tz0, wx0 * wz0, worldX, worldZ,
            ref erodedDelta, ref drainageArea, ref sedimentDepth, ref lakeWaterY, ref weightSum);
        if (wx1 > 0.0001f)
        {
            AccumulateTileSample(worldSeed, tx1, tz0, wx1 * wz0, worldX, worldZ,
                ref erodedDelta, ref drainageArea, ref sedimentDepth, ref lakeWaterY, ref weightSum);
        }
        if (wz1 > 0.0001f)
        {
            AccumulateTileSample(worldSeed, tx0, tz1, wx0 * wz1, worldX, worldZ,
                ref erodedDelta, ref drainageArea, ref sedimentDepth, ref lakeWaterY, ref weightSum);
        }
        if (wx1 > 0.0001f && wz1 > 0.0001f)
        {
            AccumulateTileSample(worldSeed, tx1, tz1, wx1 * wz1, worldX, worldZ,
                ref erodedDelta, ref drainageArea, ref sedimentDepth, ref lakeWaterY, ref weightSum);
        }

        if (weightSum > 0.0001f && MathF.Abs(weightSum - 1.0f) > 0.0001f)
        {
            float inv = 1.0f / weightSum;
            erodedDelta *= inv;
            drainageArea *= inv;
            sedimentDepth *= inv;
        }
    }

    private static void AccumulateTileSample(
        ulong worldSeed,
        int tileX,
        int tileZ,
        float weight,
        float worldX,
        float worldZ,
        ref float erodedDelta,
        ref float drainageArea,
        ref float sedimentDepth,
        ref float lakeWaterY,
        ref float weightSum)
    {
        if (weight <= 0.0001f) return;

        GeomorphTile tile = GetOrBakeTile(worldSeed, tileX, tileZ);
        SampleSingleTile(tile, worldX, worldZ, out float ed, out float da, out float sd, out float ly);

        erodedDelta += ed * weight;
        drainageArea += da * weight;
        sedimentDepth += sd * weight;
        weightSum += weight;

        if (weight > 0.05f && float.IsFinite(ly) && ly > lakeWaterY)
        {
            lakeWaterY = ly;
        }
    }

    private static void SampleSingleTile(
        GeomorphTile tile,
        float worldX,
        float worldZ,
        out float erodedDelta,
        out float drainageArea,
        out float sedimentDepth,
        out float lakeWaterY)
    {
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

        drainageArea = MathF.Pow(2.0f, Bilerp(
            MathF.Log2(MathF.Max(1e-3f, tile.DrainageArea[i00])),
            MathF.Log2(MathF.Max(1e-3f, tile.DrainageArea[i10])),
            MathF.Log2(MathF.Max(1e-3f, tile.DrainageArea[i01])),
            MathF.Log2(MathF.Max(1e-3f, tile.DrainageArea[i11])),
            tx, tz));

        sedimentDepth = Bilerp(
            tile.Sediment[i00], tile.Sediment[i10],
            tile.Sediment[i01], tile.Sediment[i11], tx, tz);

        float l00 = tile.LakeWaterY[i00];
        float l10 = tile.LakeWaterY[i10];
        float l01 = tile.LakeWaterY[i01];
        float l11 = tile.LakeWaterY[i11];
        float w00 = (1.0f - tx) * (1.0f - tz);
        float w10 = tx * (1.0f - tz);
        float w01 = (1.0f - tx) * tz;
        float w11 = tx * tz;
        float lakeWSum = 0.0f;
        float lakeValSum = 0.0f;
        if (float.IsFinite(l00)) { lakeWSum += w00; lakeValSum += l00 * w00; }
        if (float.IsFinite(l10)) { lakeWSum += w10; lakeValSum += l10 * w10; }
        if (float.IsFinite(l01)) { lakeWSum += w01; lakeValSum += l01 * w01; }
        if (float.IsFinite(l11)) { lakeWSum += w11; lakeValSum += l11 * w11; }
        lakeWaterY = lakeWSum >= 0.5f ? (lakeValSum / lakeWSum) : float.NegativeInfinity;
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

        // 1. Sample tectonic base elevation, uplift rate U, precipitation/runoff, thermal/volcanic proximity,
        //    and world-Y-anchored bedrock erodibility K(M) into the weighted multi-factor geology lattice.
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
                tile.SedimentCapacity[idx] = 0.0f;
                tile.FlowReceiver[idx] = -1;
                tile.Visited[idx] = 0;

                // Thermal / volcanic proximity: volcanic province field + active plate boundary arc/rift heat
                float volcanicField = DeterministicNoise3D.Noise2D(worldSeed + 404UL, wx * 0.005f, wz * 0.005f);
                float volcanicProx = SmoothStep01(Math.Clamp((volcanicField - 0.10f) / 0.60f, 0.0f, 1.0f));
                float tectonicHeat = plate.BoundaryProximity * MathF.Min(1.0f, MathF.Abs(plate.Convergence) * 1.25f);
                float thermalProx = Math.Clamp((volcanicProx * 0.72f) + (tectonicHeat * 0.45f), 0.0f, 1.0f);
                tile.ThermalProximity[idx] = thermalProx;

                // Precipitation / runoff: climate moisture minus rain shadow + orographic mountain lift + altitude cooling
                float rawMoist = DeterministicNoise3D.Noise2D(worldSeed + 2002UL, wx * 0.0010f, wz * 0.0010f) * 1.6f;
                float effMoist01 = Math.Clamp(((rawMoist - (plate.RainShadow * 0.65f)) + 1.0f) * 0.5f, 0.0f, 1.0f);
                float orographic = MathF.Max(0.0f, plate.Convergence) * plate.BoundaryProximity * 0.45f;
                float altRain = SmoothStep01(Math.Clamp((baseH - seaLevelF) / 140.0f, 0.0f, 1.0f)) * 0.35f;
                float runoff = Math.Clamp(0.28f + (effMoist01 * 1.15f) + orographic + altRain, 0.25f, 2.25f);
                tile.Runoff[idx] = runoff;
                tile.DrainageArea[idx] = runoff; // Strictly > 0 so topological accumulation monotonically increases

                // Tectonic uplift U: convergent continental orogeny + thermal/magmatic buoyancy + crustal background
                float uplift = (!plate.IsOceanic && plate.Convergence > 0.05f)
                    ? (plate.Convergence * plate.BoundaryProximity * 0.72f)
                    : 0.028f;
                uplift += thermalProx * (!plate.IsOceanic ? 0.14f : 0.04f);
                tile.Uplift[idx] = uplift;

                MaterialId hostRock = GeologicalStratigraphyGenerator.SampleWorldAnchoredRockStatic(worldSeed, (int)wx, (int)baseH - 4, (int)wz);
                float baseK = ComputeErodibilityFromMaterial(hostRock);
                // Thermal fracturing increases local bedrock susceptibility unless masked by dense basalt
                float thermalWeathering = 1.0f + (0.30f * thermalProx);
                tile.Erodibility[idx] = baseK * thermalWeathering;
                tile.LatticeFactor[idx] = tile.Erodibility[idx];
            }
        }

        // 2. Priority-Flood depression filling (Barnes 2014) + spillway lakes + D8 routing
        int popCount = RunPriorityFloodAndRouting(tile, seaLevelF);

        // 3. Reverse topological order runoff-weighted drainage accumulation A[i] (strictly increases downstream)
        for (int p = popCount - 1; p >= 0; p--)
        {
            int idx = tile.PopOrder[p];
            int rec = tile.FlowReceiver[idx];
            if (rec >= 0 && rec != idx)
            {
                tile.DrainageArea[rec] += tile.DrainageArea[idx];
            }
        }

        // 4. Time-stepped implicit Stream Power Law driven by the weighted multi-factor geology lattice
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

                float slope = MathF.Max(0.0f, zCur - zRec) / CellSize;
                float aTerm = MathF.Sqrt(MathF.Max(0.25f, tile.DrainageArea[idx]));

                // Weighted interaction lattice: erodibility * slope shear * thermal fracturing * alluvial sediment armoring
                float slopeWeight = 0.65f + (0.65f * SmoothStep01(Math.Clamp((slope - 0.02f) / 0.42f, 0.0f, 1.0f)));
                float thermalFactor = 1.0f + (0.28f * tile.ThermalProximity[idx]);
                float sedimentShield = 1.0f / (1.0f + (0.45f * tile.Sediment[idx]));
                float kEff = tile.Erodibility[idx] * slopeWeight * thermalFactor * sedimentShield;
                tile.LatticeFactor[idx] = kEff;

                float c = (TimeStep * 5.0f * kEff * aTerm) / CellSize;
                float uEff = tile.Uplift[idx] * (1.0f + (0.20f * tile.ThermalProximity[idx]));
                float zNew = (zCur + (TimeStep * 1.5f * uEff) + (c * zRec)) / (1.0f + c);

                // Deeper mountain valley incision + tall convergent ridge growth while protecting low coastal plains
                float heightAboveSea = MathF.Max(0.0f, tile.BaseElev[idx] - seaLevelF);
                float maxIncision = 16.0f + MathF.Min(34.0f, heightAboveSea * 0.35f);
                float maxUpliftGrow = 10.0f + MathF.Min(22.0f, tile.Uplift[idx] * 28.0f);
                float minAllowed = MathF.Max(seaLevelF - 4.0f, tile.BaseElev[idx] - maxIncision);
                float maxAllowed = MathF.Min(ContinuousBiomeBlender.MaxWorldElevationY, tile.BaseElev[idx] + maxUpliftGrow);
                zNew = Math.Clamp(zNew, minAllowed, maxAllowed);

                float eroded = zCur - zNew;
                tile.Elev[idx] = zNew;

                float capacity = 0.85f * aTerm * MathF.Pow(MathF.Max(0.002f, slope), 1.10f) * (1.0f + (0.25f * tile.Runoff[idx]));
                tile.SedimentCapacity[idx] = capacity;

                if (eroded > 0.01f)
                {
                    float incoming = tile.Sediment[idx] + eroded;
                    if (incoming > capacity)
                    {
                        float deposit = (incoming - capacity) * 0.38f;
                        tile.Sediment[rec] = MathF.Min(8.0f, tile.Sediment[rec] + deposit);
                        // Gentle alluvial aggradation on flat floodplains/deltas
                        if (slope < 0.07f && tile.Elev[rec] > seaLevelF - 2.0f)
                        {
                            tile.Elev[rec] = MathF.Min(tile.BaseElev[rec] + 4.0f, tile.Elev[rec] + MathF.Min(0.25f, deposit * 0.12f));
                        }
                    }
                    else
                    {
                        tile.Sediment[rec] = MathF.Min(8.0f, tile.Sediment[rec] + (eroded * 0.22f));
                    }
                }
            }
        }

        // 5. Hillslope colluvial diffusion pass (2 iterations) so deep valley walls relax naturally
        //    and 16m cell transitions never create artificial tile-grid cliffs.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int z = 1; z < TileGrid - 1; z++)
            {
                int row = z * TileGrid;
                for (int x = 1; x < TileGrid - 1; x++)
                {
                    int idx = row + x;
                    if (tile.BaseElev[idx] <= seaLevelF + 1.0f) continue;

                    float zc = tile.Elev[idx];
                    float avgN = 0.25f * (tile.Elev[idx - 1] + tile.Elev[idx + 1] + tile.Elev[idx - TileGrid] + tile.Elev[idx + TileGrid]);
                    float diff = avgN - zc;
                    // Stronger diffusion on steep concave/convex edges or softer rock
                    float relaxRate = Math.Clamp(0.08f + (tile.Erodibility[idx] * 2.5f), 0.08f, 0.22f);
                    tile.FilledElev[idx] = zc + (diff * relaxRate);
                }
            }

            for (int z = 1; z < TileGrid - 1; z++)
            {
                int row = z * TileGrid;
                for (int x = 1; x < TileGrid - 1; x++)
                {
                    int idx = row + x;
                    if (tile.BaseElev[idx] <= seaLevelF + 1.0f) continue;
                    tile.Elev[idx] = tile.FilledElev[idx];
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
                    if (filled - rawElev > 0.35f && filled > seaLevelF + 4.0f && rawElev > seaLevelF + 1.5f)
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

    private static float SmoothStep01(float t)
    {
        t = Math.Clamp(t, 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }
}
