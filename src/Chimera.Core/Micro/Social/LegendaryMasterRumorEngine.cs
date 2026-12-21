using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Economy;

namespace Chimera.Core.Micro.Social;

/// <summary>
/// Authoritative unmanaged state of a regional Legendary Master artisan or mage in the world.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct LegendaryMasterRecord
{
    public int MasterId;
    public int BubbleId;
    public NpcProfessionKind Profession;
    public byte UnlockRecipeId;
    public byte Discovered;
    public byte Learned;
    public float WorldX;
    public float WorldY;
    public float WorldZ;
    public ulong NameSeed;
}

/// <summary>
/// Location-grounded town rumor pointing toward a regional Legendary Master via bearing and distance.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TownRumorRecord
{
    public int RumorId;
    public int OriginBubbleId;
    public int TargetMasterId;
    public NpcProfessionKind TargetProfession;
    public byte UnlockRecipeId;
    private byte _pad0;
    private byte _pad1;
    public float BearingDegrees;
    public float DistanceMeters;
    public float TargetWorldX;
    public float TargetWorldZ;
}

/// <summary>
/// Deterministic regional Legendary Master seeding, location-grounded town rumor solver,
/// and proximity mastery teaching engine with 0-byte GC in hot paths.
/// </summary>
public sealed class LegendaryMasterRumorEngine
{
    public const int MaxMasters = 64;

    private static readonly NpcProfessionKind[] ProfessionCycle =
    {
        NpcProfessionKind.Smith,
        NpcProfessionKind.Mage,
        NpcProfessionKind.Mason,
        NpcProfessionKind.Potter,
        NpcProfessionKind.Craftsman
    };

    private readonly LegendaryMasterRecord[] _masters = new LegendaryMasterRecord[MaxMasters];
    private int _masterCount;
    private int _nextRumorId = 1;

    public int MasterCount => _masterCount;
    public ReadOnlySpan<LegendaryMasterRecord> Masters => _masters.AsSpan(0, _masterCount);

    public bool TryGetMaster(int masterId, out LegendaryMasterRecord master)
    {
        int idx = FindMasterIndex(masterId);
        if (idx < 0)
        {
            master = default;
            return false;
        }
        master = _masters[idx];
        return true;
    }

    public void SeedRegionalMasters(
        ulong worldSeed,
        ReadOnlySpan<MarketBubbleSphere> bubbles,
        Func<float, float, float>? surfaceHeightSampler = null)
    {
        _masterCount = 0;
        if (bubbles.Length == 0)
            return;

        // Guarantee all 5 professions exist if there is at least 1 bubble; spread across bubbles when multiple exist.
        int targetCount = Math.Min(MaxMasters, Math.Max(ProfessionCycle.Length, bubbles.Length));

        for (int i = 0; i < targetCount; i++)
        {
            ref readonly var bubble = ref bubbles[i % bubbles.Length];
            NpcProfessionKind profession = ProfessionCycle[i % ProfessionCycle.Length];

            ulong h = SplitMix64(worldSeed ^ ((ulong)(i + 1) * 0x9E3779B97F4A7C15UL) ^ ((ulong)bubble.BubbleId << 16));
            float angle = ((h & 0xFFFFUL) / 65536.0f) * MathF.PI * 2.0f;
            float radiusFrac = 0.25f + (((h >> 16) & 0xFFFFUL) / 65536.0f) * 0.55f;
            float radius = MathF.Max(18.0f, bubble.RadiusMeters) * radiusFrac;

            float wx = bubble.CenterX + (MathF.Cos(angle) * radius);
            float wz = bubble.CenterZ + (MathF.Sin(angle) * radius);
            float wy = surfaceHeightSampler != null ? surfaceHeightSampler(wx, wz) + 1.0f : 1.0f;

            _masters[_masterCount++] = new LegendaryMasterRecord
            {
                MasterId = i + 1,
                BubbleId = bubble.BubbleId,
                Profession = profession,
                UnlockRecipeId = DefaultUnlockRecipeFor(profession),
                Discovered = 0,
                Learned = 0,
                WorldX = wx,
                WorldY = wy,
                WorldZ = wz,
                NameSeed = h
            };
        }
    }

    public bool TryGetLocationGroundedRumor(
        int originBubbleId,
        float listenerX,
        float listenerZ,
        ulong tickSeed,
        out TownRumorRecord rumor)
    {
        if (_masterCount == 0)
        {
            rumor = default;
            return false;
        }

        ulong h = SplitMix64(tickSeed ^ ((ulong)(uint)originBubbleId * 0xBF58476D1CE4E5B9UL));
        int chosenIdx = (int)(h % (ulong)_masterCount);

        // Prefer an unlearned master in or near the origin bubble when available.
        int fallbackOriginIdx = -1;
        for (int offset = 0; offset < _masterCount; offset++)
        {
            int idx = (chosenIdx + offset) % _masterCount;
            if (_masters[idx].BubbleId == originBubbleId)
            {
                if (_masters[idx].Learned == 0)
                {
                    chosenIdx = idx;
                    fallbackOriginIdx = idx;
                    break;
                }
                if (fallbackOriginIdx < 0) fallbackOriginIdx = idx;
            }
        }
        if (fallbackOriginIdx >= 0 && _masters[chosenIdx].BubbleId != originBubbleId)
        {
            chosenIdx = fallbackOriginIdx;
        }

        ref readonly var target = ref _masters[chosenIdx];
        float dx = target.WorldX - listenerX;
        float dz = target.WorldZ - listenerZ;
        float dist = MathF.Sqrt((dx * dx) + (dz * dz));

        // Navigation bearing: 0 deg = North (-Z), 90 deg = East (+X), 180 deg = South (+Z), 270 deg = West (-X)
        float deg = MathF.Atan2(dx, -dz) * (180.0f / MathF.PI);
        if (deg < 0.0f) deg += 360.0f;

        rumor = new TownRumorRecord
        {
            RumorId = _nextRumorId++,
            OriginBubbleId = originBubbleId,
            TargetMasterId = target.MasterId,
            TargetProfession = target.Profession,
            UnlockRecipeId = target.UnlockRecipeId,
            BearingDegrees = deg,
            DistanceMeters = dist,
            TargetWorldX = target.WorldX,
            TargetWorldZ = target.WorldZ
        };
        return true;
    }

    public static string FormatRumorLine(in TownRumorRecord rumor)
    {
        string cardinal = BearingToCardinal(rumor.BearingDegrees);
        return $"Word in the market speaks of a Legendary {rumor.TargetProfession} (#{rumor.TargetMasterId}) {rumor.DistanceMeters:F0}m {cardinal} ({rumor.BearingDegrees:F0}°) near ({rumor.TargetWorldX:F0}, {rumor.TargetWorldZ:F0}), keeper of recipe #{rumor.UnlockRecipeId}.";
    }

    public bool TryLearnFromMaster(
        int masterId,
        float heroX,
        float heroY,
        float heroZ,
        float maxInteractDistMeters,
        ref ulong unlockedRecipeMask,
        out byte unlockedRecipeId)
    {
        unlockedRecipeId = 0;
        if (maxInteractDistMeters <= 0.0f)
            return false;

        int idx = FindMasterIndex(masterId);
        if (idx < 0)
            return false;

        ref var master = ref _masters[idx];
        float dx = master.WorldX - heroX;
        float dy = master.WorldY - heroY;
        float dz = master.WorldZ - heroZ;
        float distSq = (dx * dx) + (dy * dy) + (dz * dz);
        if (distSq > maxInteractDistMeters * maxInteractDistMeters)
            return false;

        master.Discovered = 1;
        master.Learned = 1;
        unlockedRecipeId = master.UnlockRecipeId;
        if (unlockedRecipeId < 64)
        {
            unlockedRecipeMask |= 1UL << unlockedRecipeId;
        }
        return true;
    }

    private int FindMasterIndex(int masterId)
    {
        for (int i = 0; i < _masterCount; i++)
        {
            if (_masters[i].MasterId == masterId)
                return i;
        }
        return -1;
    }

    private static byte DefaultUnlockRecipeFor(NpcProfessionKind profession) => profession switch
    {
        NpcProfessionKind.Smith => 7,     // RunedAlloyFrame
        NpcProfessionKind.Mage => 8,      // ArcaneConduitPipe
        NpcProfessionKind.Mason => 2,     // StoneSlab
        NpcProfessionKind.Potter => 5,    // KilnFiredTile
        NpcProfessionKind.Craftsman => 6, // PlanedTimberBeam
        _ => 1
    };

    private static string BearingToCardinal(float deg) => deg switch
    {
        < 22.5f => "North",
        < 67.5f => "Northeast",
        < 112.5f => "East",
        < 157.5f => "Southeast",
        < 202.5f => "South",
        < 247.5f => "Southwest",
        < 292.5f => "West",
        < 337.5f => "Northwest",
        _ => "North"
    };

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
