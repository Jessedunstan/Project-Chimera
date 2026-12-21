using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Economy;

/// <summary>
/// Specialized artisan and arcane professions operating inside spiral market bubbles.
/// </summary>
public enum NpcProfessionKind : byte
{
    None = 0,
    Craftsman = 1,
    Smith = 2,
    Mason = 3,
    Potter = 4,
    Mage = 5
}

/// <summary>
/// Settlement input descriptor fed into <see cref="SpiralMarketBubbleEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct SpiralSettlementInput
{
    public int SettlementId { get; init; }
    public int CivId { get; init; }
    public float WorldX { get; init; }
    public float WorldZ { get; init; }
    public int WorkstationCount { get; init; }
    public float CommodityPressure { get; init; }

    public SpiralSettlementInput(
        int settlementId,
        int civId,
        float worldX,
        float worldZ,
        int workstationCount,
        float commodityPressure)
    {
        SettlementId = settlementId;
        CivId = civId;
        WorldX = worldX;
        WorldZ = worldZ;
        WorkstationCount = workstationCount;
        CommodityPressure = commodityPressure;
    }
}

/// <summary>
/// Regional market sphere partitioned along a Golden-Angle spiral containing at most 4 main civilizations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MarketBubbleSphere
{
    public int BubbleId;
    public int SpiralRingIndex;
    public float CenterX;
    public float CenterZ;
    public float RadiusMeters;
    public int CivCount;
    public int CivId0;
    public int CivId1;
    public int CivId2;
    public int CivId3;
    public int WorkstationCount;
    public int RefinedSupplyUnits;
    public int RefinedDemandUnits;
    public float BubblePriceFactor;

    public readonly bool ContainsCiv(int civId)
    {
        if (CivCount > 0 && CivId0 == civId) return true;
        if (CivCount > 1 && CivId1 == civId) return true;
        if (CivCount > 2 && CivId2 == civId) return true;
        if (CivCount > 3 && CivId3 == civId) return true;
        return false;
    }
}

/// <summary>
/// Per-bubble profession demand and pricing slot wired to refined materials and minimal workstations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ProfessionDemandRecord
{
    public int BubbleId;
    public NpcProfessionKind Profession;
    public MinimalWorkstationKind StationKind;
    public RefinedMaterialKind OutputKind;
    private byte _pad0;
    public int DemandUnits;
    public int FulfilledUnits;
    public int ActiveWorkers;
    public int UnitPriceCopper;
}

/// <summary>
/// Deterministic Golden-Angle spiral market bubble engine with 0-byte steady-state GC allocation in 60 Hz steps.
/// </summary>
public sealed class SpiralMarketBubbleEngine
{
    public const int MaxCivsPerBubble = 4;
    public const int ProfessionsPerBubble = 5;
    public const int MaxBubbles = 128;
    public const int MaxProfessionDemands = MaxBubbles * ProfessionsPerBubble;

    private const float GoldenAngleRad = 2.399963229728653f;
    private const float TwoPi = MathF.PI * 2.0f;

    private readonly MarketBubbleSphere[] _bubbles = new MarketBubbleSphere[MaxBubbles];
    private readonly ProfessionDemandRecord[] _professions = new ProfessionDemandRecord[MaxProfessionDemands];
    private int _bubbleCount;
    private int _professionCount;
    private ulong _worldSeed;

    private int[] _sortIndices = new int[256];
    private float[] _sortKeys = new float[256];
    private SpiralSettlementInput[] _economyExtractScratch = new SpiralSettlementInput[256];

    public int BubbleCount => _bubbleCount;
    public int ProfessionDemandCount => _professionCount;

    public ReadOnlySpan<MarketBubbleSphere> Bubbles => _bubbles.AsSpan(0, _bubbleCount);
    public ReadOnlySpan<ProfessionDemandRecord> ProfessionDemands => _professions.AsSpan(0, _professionCount);

    public bool TryGetBubble(int bubbleId, out MarketBubbleSphere bubble)
    {
        int idx = FindBubbleIndex(bubbleId);
        if (idx < 0)
        {
            bubble = default;
            return false;
        }
        bubble = _bubbles[idx];
        return true;
    }

    public int FindNearestBubbleId(float worldX, float worldZ)
    {
        if (_bubbleCount == 0) return -1;
        int bestId = _bubbles[0].BubbleId;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < _bubbleCount; i++)
        {
            float dx = _bubbles[i].CenterX - worldX;
            float dz = _bubbles[i].CenterZ - worldZ;
            float dSq = (dx * dx) + (dz * dz);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestId = _bubbles[i].BubbleId;
            }
        }
        return bestId;
    }

    public void PartitionSettlementsIntoSpiralBubbles(ulong worldSeed, MarketWorld marketWorld)
    {
        ArgumentNullException.ThrowIfNull(marketWorld);
        PartitionSettlementsIntoSpiralBubbles(worldSeed, marketWorld.Economy);
    }

    public void PartitionSettlementsIntoSpiralBubbles(ulong worldSeed, MarketEconomy economy)
    {
        ArgumentNullException.ThrowIfNull(economy);
        var markets = economy.Markets;
        if (_economyExtractScratch.Length < markets.Length)
            _economyExtractScratch = new SpiralSettlementInput[markets.Length];

        int count = 0;
        float stoneCost = MathF.Max(1.0f, MarketGoods.UnitCost(MarketGood.Stone));
        float metalCost = MathF.Max(1.0f, MarketGoods.UnitCost(MarketGood.Metal));
        for (int m = 0; m < markets.Length; m++)
        {
            ref readonly var mk = ref markets[m];
            if (!mk.Alive) continue;

            float stonePressure = economy.Price(m, MarketGood.Stone) / stoneCost;
            float metalPressure = economy.Price(m, MarketGood.Metal) / metalCost;
            float pressure = Math.Clamp(0.5f * (stonePressure + metalPressure), 0.4f, 4.0f);
            int stations = Math.Max(1, (int)MathF.Round(mk.Population / 12.0f) + 1);
            int civId = mk.LineageId > 0 ? mk.LineageId : (m + 10000);

            _economyExtractScratch[count++] = new SpiralSettlementInput(
                settlementId: m,
                civId: civId,
                worldX: mk.X,
                worldZ: mk.Z,
                workstationCount: stations,
                commodityPressure: pressure);
        }

        PartitionSettlementsIntoSpiralBubbles(worldSeed, _economyExtractScratch.AsSpan(0, count));
    }

    public void PartitionSettlementsIntoSpiralBubbles(ulong worldSeed, ReadOnlySpan<SpiralSettlementInput> settlements)
    {
        _worldSeed = worldSeed;
        _bubbleCount = 0;
        _professionCount = 0;

        int n = settlements.Length;
        if (n == 0) return;

        if (_sortIndices.Length < n)
        {
            _sortIndices = new int[n];
            _sortKeys = new float[n];
        }

        float sumX = 0.0f;
        float sumZ = 0.0f;
        for (int i = 0; i < n; i++)
        {
            sumX += settlements[i].WorldX;
            sumZ += settlements[i].WorldZ;
        }
        float cx = sumX / n;
        float cz = sumZ / n;

        ulong h = SplitMix64(worldSeed ^ 0x517cc1b727220a95UL);
        float phaseOffset = ((h & 0xFFFFUL) / 65536.0f) * TwoPi;

        for (int i = 0; i < n; i++)
        {
            float dx = settlements[i].WorldX - cx;
            float dz = settlements[i].WorldZ - cz;
            float dist = MathF.Sqrt((dx * dx) + (dz * dz));
            float ring = dist / 250.0f;
            float angle = MathF.Atan2(dz, dx) - phaseOffset - (ring * GoldenAngleRad);
            float normAngle = ((angle % TwoPi) + TwoPi) % TwoPi;

            _sortIndices[i] = i;
            _sortKeys[i] = MathF.Floor(ring) + (normAngle / TwoPi);
        }

        // Deterministic insertion sort (zero GC allocations)
        for (int i = 1; i < n; i++)
        {
            int keyIdx = _sortIndices[i];
            float keyVal = _sortKeys[i];
            int keyId = settlements[keyIdx].SettlementId;
            int j = i - 1;
            while (j >= 0 && (_sortKeys[j] > keyVal || (_sortKeys[j] == keyVal && settlements[_sortIndices[j]].SettlementId > keyId)))
            {
                _sortIndices[j + 1] = _sortIndices[j];
                _sortKeys[j + 1] = _sortKeys[j];
                j--;
            }
            _sortIndices[j + 1] = keyIdx;
            _sortKeys[j + 1] = keyVal;
        }

        int start = 0;
        int ringIndex = 0;
        while (start < n && _bubbleCount < MaxBubbles)
        {
            int civCount = 0;
            int c0 = 0, c1 = 0, c2 = 0, c3 = 0;
            int end = start;

            while (end < n)
            {
                int civ = settlements[_sortIndices[end]].CivId;
                bool known = (civCount > 0 && c0 == civ) ||
                             (civCount > 1 && c1 == civ) ||
                             (civCount > 2 && c2 == civ) ||
                             (civCount > 3 && c3 == civ);
                if (!known)
                {
                    if (civCount >= MaxCivsPerBubble)
                        break;

                    switch (civCount)
                    {
                        case 0: c0 = civ; break;
                        case 1: c1 = civ; break;
                        case 2: c2 = civ; break;
                        case 3: c3 = civ; break;
                    }
                    civCount++;
                }
                end++;
                if ((end - start) >= 8 && _bubbleCount + 1 < MaxBubbles)
                    break;
            }

            float bx = 0.0f, bz = 0.0f, pressureSum = 0.0f;
            int wsTotal = 0;
            int spanCount = end - start;
            for (int k = start; k < end; k++)
            {
                ref readonly var s = ref settlements[_sortIndices[k]];
                bx += s.WorldX;
                bz += s.WorldZ;
                wsTotal += Math.Max(1, s.WorkstationCount);
                pressureSum += Math.Clamp(s.CommodityPressure, 0.25f, 5.0f);
            }
            bx /= spanCount;
            bz /= spanCount;
            float avgPressure = pressureSum / spanCount;

            float maxR = 64.0f;
            for (int k = start; k < end; k++)
            {
                ref readonly var s = ref settlements[_sortIndices[k]];
                float dx = s.WorldX - bx;
                float dz = s.WorldZ - bz;
                float r = MathF.Sqrt((dx * dx) + (dz * dz)) + 32.0f;
                if (r > maxR) maxR = r;
            }

            int bubbleId = _bubbleCount + 1;
            int baseDemand = Math.Max(5, (wsTotal * 4) + (civCount * 6));
            float priceFactor = Math.Clamp(0.85f + (avgPressure - 1.0f) * 0.35f, 0.50f, 3.00f);

            ref var bubble = ref _bubbles[_bubbleCount++];
            bubble = new MarketBubbleSphere
            {
                BubbleId = bubbleId,
                SpiralRingIndex = ringIndex++,
                CenterX = bx,
                CenterZ = bz,
                RadiusMeters = maxR,
                CivCount = civCount,
                CivId0 = c0,
                CivId1 = c1,
                CivId2 = c2,
                CivId3 = c3,
                WorkstationCount = wsTotal,
                RefinedSupplyUnits = Math.Max(1, wsTotal * 2),
                RefinedDemandUnits = baseDemand,
                BubblePriceFactor = priceFactor
            };

            SeedBubbleProfessions(bubbleId, wsTotal, civCount, avgPressure);
            start = end;
        }
    }

    private void SeedBubbleProfessions(int bubbleId, int workstations, int civCount, float pressure)
    {
        AddProfessionSlot(bubbleId, NpcProfessionKind.Craftsman, MinimalWorkstationKind.GrinderWorkbench, RefinedMaterialKind.PlanedTimberBeam,
            demand: Math.Max(2, workstations + civCount), workers: Math.Max(1, civCount), baseCopper: 28, pressure);
        AddProfessionSlot(bubbleId, NpcProfessionKind.Smith, MinimalWorkstationKind.Furnace, RefinedMaterialKind.MetalPipe,
            demand: Math.Max(2, workstations + civCount + 1), workers: Math.Max(1, civCount), baseCopper: 64, pressure);
        AddProfessionSlot(bubbleId, NpcProfessionKind.Mason, MinimalWorkstationKind.GrinderWorkbench, RefinedMaterialKind.StoneSlab,
            demand: Math.Max(2, workstations + civCount), workers: Math.Max(1, civCount), baseCopper: 42, pressure);
        AddProfessionSlot(bubbleId, NpcProfessionKind.Potter, MinimalWorkstationKind.Furnace, RefinedMaterialKind.ThinBrickWall,
            demand: Math.Max(2, workstations + civCount), workers: Math.Max(1, civCount), baseCopper: 24, pressure);
        AddProfessionSlot(bubbleId, NpcProfessionKind.Mage, MinimalWorkstationKind.Furnace, RefinedMaterialKind.RunedAlloyFrame,
            demand: Math.Max(1, civCount), workers: Math.Max(1, civCount / 2), baseCopper: 180, pressure);
    }

    private void AddProfessionSlot(
        int bubbleId,
        NpcProfessionKind profession,
        MinimalWorkstationKind stationKind,
        RefinedMaterialKind outputKind,
        int demand,
        int workers,
        int baseCopper,
        float pressure)
    {
        if (_professionCount >= MaxProfessionDemands) return;
        _professions[_professionCount++] = new ProfessionDemandRecord
        {
            BubbleId = bubbleId,
            Profession = profession,
            StationKind = stationKind,
            OutputKind = outputKind,
            DemandUnits = demand,
            FulfilledUnits = 0,
            ActiveWorkers = workers,
            UnitPriceCopper = Math.Max(1, (int)MathF.Round(baseCopper * pressure))
        };
    }

    public bool RecordRefinedProduction(int bubbleId, RefinedMaterialKind kind, int units)
    {
        if (units <= 0) return false;
        int bIdx = FindBubbleIndex(bubbleId);
        if (bIdx < 0) return false;

        ref var bubble = ref _bubbles[bIdx];
        bubble.RefinedSupplyUnits += units;

        for (int p = 0; p < _professionCount; p++)
        {
            if (_professions[p].BubbleId != bubbleId) continue;
            if (_professions[p].OutputKind == kind || MatchesProfessionCategory(_professions[p].Profession, kind))
            {
                _professions[p].FulfilledUnits += units;
                break;
            }
        }

        RecomputeBubblePrice(ref bubble);
        return true;
    }

    public bool RecordWorkstationOrder(int bubbleId, MinimalWorkstationKind stationKind, RefinedMaterialKind kind = RefinedMaterialKind.None, int units = 1)
    {
        if (units <= 0) return false;
        int bIdx = FindBubbleIndex(bubbleId);
        if (bIdx < 0) return false;

        ref var bubble = ref _bubbles[bIdx];
        bubble.RefinedDemandUnits += units;

        for (int p = 0; p < _professionCount; p++)
        {
            if (_professions[p].BubbleId != bubbleId) continue;
            bool matchKind = kind != RefinedMaterialKind.None && _professions[p].OutputKind == kind;
            bool matchStation = kind == RefinedMaterialKind.None && _professions[p].StationKind == stationKind;
            if (matchKind || matchStation)
            {
                _professions[p].DemandUnits += units;
                break;
            }
        }

        RecomputeBubblePrice(ref bubble);
        return true;
    }

    public void Step60Hz(ulong microTickIndex)
    {
        Step60Hz(microTickIndex, economy: null);
    }

    public void Step60Hz(ulong microTickIndex, MarketEconomy? economy)
    {
        if (_bubbleCount == 0) return;

        // Deterministic 1 Hz macro-bubble demand/supply turnover inside 60 Hz cadence (0B GC)
        if ((microTickIndex % 60UL) != 0UL) return;

        float economyMetalRatio = 1.0f;
        float economyRuneRatio = 1.0f;
        if (economy != null && economy.MarketCount > 0)
        {
            float metalCost = MathF.Max(1.0f, MarketGoods.UnitCost(MarketGood.Metal));
            float runeCost = MathF.Max(1.0f, MarketGoods.UnitCost(MarketGood.RuneStone));
            economyMetalRatio = Math.Clamp(economy.Price(0, MarketGood.Metal) / metalCost, 0.5f, 3.0f);
            economyRuneRatio = Math.Clamp(economy.Price(0, MarketGood.RuneStone) / runeCost, 0.5f, 3.0f);
        }

        for (int b = 0; b < _bubbleCount; b++)
        {
            ref var bubble = ref _bubbles[b];
            ulong h = SplitMix64(_worldSeed ^ ((ulong)bubble.BubbleId * 0x9E3779B97F4A7C15UL) ^ (microTickIndex / 60UL));

            int pulseDelta = (int)(h % 3UL) - 1; // -1, 0, +1 deterministic demand pulse
            bubble.RefinedDemandUnits = Math.Max(bubble.CivCount * 4, bubble.RefinedDemandUnits + pulseDelta);

            if (bubble.RefinedSupplyUnits > bubble.WorkstationCount && ((h >> 8) & 3UL) == 0UL)
            {
                bubble.RefinedSupplyUnits--;
            }

            RecomputeBubblePrice(ref bubble);
            if (economy != null)
            {
                bubble.BubblePriceFactor = Math.Clamp(bubble.BubblePriceFactor * (0.75f + 0.25f * economyMetalRatio), 0.50f, 3.50f);
            }
        }

        for (int p = 0; p < _professionCount; p++)
        {
            ref var rec = ref _professions[p];
            int bIdx = FindBubbleIndex(rec.BubbleId);
            if (bIdx < 0) continue;

            float bubbleFactor = _bubbles[bIdx].BubblePriceFactor;
            float unmetRatio = (rec.DemandUnits + 1.0f) / (rec.FulfilledUnits + 1.0f);
            int baseCopper = BasePriceForProfession(rec.Profession);
            float profMult = rec.Profession == NpcProfessionKind.Mage ? economyRuneRatio : 1.0f;
            rec.UnitPriceCopper = Math.Max(1, (int)MathF.Round(baseCopper * bubbleFactor * Math.Clamp(unmetRatio, 0.65f, 2.50f) * profMult));
        }
    }

    private static void RecomputeBubblePrice(ref MarketBubbleSphere bubble)
    {
        float ratio = (bubble.RefinedDemandUnits + 1.0f) / (bubble.RefinedSupplyUnits + 1.0f);
        bubble.BubblePriceFactor = Math.Clamp(0.65f + (0.45f * ratio), 0.50f, 3.50f);
    }

    private static bool MatchesProfessionCategory(NpcProfessionKind prof, RefinedMaterialKind kind) => prof switch
    {
        NpcProfessionKind.Craftsman => kind is RefinedMaterialKind.PlanedTimberBeam,
        NpcProfessionKind.Smith => kind is RefinedMaterialKind.MetalPipe or RefinedMaterialKind.BentMetalBracket,
        NpcProfessionKind.Mason => kind is RefinedMaterialKind.StoneSlab,
        NpcProfessionKind.Potter => kind is RefinedMaterialKind.ThinBrickWall or RefinedMaterialKind.KilnFiredTile,
        NpcProfessionKind.Mage => kind is RefinedMaterialKind.RunedAlloyFrame or RefinedMaterialKind.ArcaneConduitPipe,
        _ => false
    };

    private static int BasePriceForProfession(NpcProfessionKind prof) => prof switch
    {
        NpcProfessionKind.Craftsman => 28,
        NpcProfessionKind.Smith => 64,
        NpcProfessionKind.Mason => 42,
        NpcProfessionKind.Potter => 24,
        NpcProfessionKind.Mage => 180,
        _ => 20
    };

    private int FindBubbleIndex(int bubbleId)
    {
        for (int i = 0; i < _bubbleCount; i++)
        {
            if (_bubbles[i].BubbleId == bubbleId)
                return i;
        }
        return -1;
    }

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
