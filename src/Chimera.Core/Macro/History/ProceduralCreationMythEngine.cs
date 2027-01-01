using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Fantasy;

namespace Chimera.Core.Macro.History;

/// <summary>Primordial cosmological origin of a generated fantasy world.</summary>
public enum PrimordialOriginKind : byte
{
    AbyssalOcean = 0,
    CosmicGeode = 1,
    EmberVoid = 2,
    LivingRoots = 3,
    WhisperingAether = 4,
    QuicksilverMaelstrom = 5
}

/// <summary>Mythic act that shaped the physical strata and runes of the world.</summary>
public enum CreationActKind : byte
{
    ShatteredAnvil = 0,
    SungIntoStone = 1,
    ForgedInQuicksilver = 2,
    WovenFromShadow = 3,
    KindledByDragonfire = 4,
    CarvedByTitans = 5
}

/// <summary>Divine and elemental spheres governing myths, shrines, and runic workshops.</summary>
public enum MythSphereKind : byte
{
    Forge = 0,
    Stone = 1,
    Aether = 2,
    Ember = 3,
    Frost = 4,
    Shadow = 5,
    Verdant = 6,
    Quicksilver = 7
}

/// <summary>Unmanaged record of a procedural deity in the world's pantheon.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct PantheonDeityRecord
{
    public readonly ushort DeityId;
    public readonly MythSphereKind PrimarySphere;
    public readonly MythSphereKind SecondarySphere;
    public readonly FaithMemeKind AssociatedFaith;
    public readonly float WorldInfluenceWeight;
    public readonly DfFixedString64 Name;
    public readonly DfFixedString64 Epithet;

    public PantheonDeityRecord(
        ushort deityId,
        MythSphereKind primarySphere,
        MythSphereKind secondarySphere,
        FaithMemeKind associatedFaith,
        float worldInfluenceWeight,
        DfFixedString64 name,
        DfFixedString64 epithet)
    {
        DeityId = deityId;
        PrimarySphere = primarySphere;
        SecondarySphere = secondarySphere;
        AssociatedFaith = associatedFaith;
        WorldInfluenceWeight = worldInfluenceWeight;
        Name = name;
        Epithet = epithet;
    }
}

/// <summary>
/// Deterministic pre-history creation myth and pantheon generated once from the world seed.
/// Zero-allocation unmanaged value type usable across 60Hz simulation and presentation snapshots.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WorldCreationMyth
{
    public const int PantheonCapacity = 4;

    public ulong WorldSeed;
    public PrimordialOriginKind Origin;
    public CreationActKind CreationAct;
    public MythSphereKind DominantSphere;
    public MythSphereKind SecondarySphere;
    public MaterialId SacredMaterial;
    public FaithMemeKind DominantFaith;
    public float RunicResonanceMultiplier;
    public float ArtifactQualityBias;
    public float FaithPowerMultiplier;
    public byte DeityCount;

    public PantheonDeityRecord Deity0;
    public PantheonDeityRecord Deity1;
    public PantheonDeityRecord Deity2;
    public PantheonDeityRecord Deity3;

    public readonly PantheonDeityRecord GetDeity(int index) => index switch
    {
        0 => Deity0,
        1 => Deity1,
        2 => Deity2,
        3 => Deity3,
        _ => default
    };
}

/// <summary>
/// Pure C# deterministic generator for Dwarf Fortress "Myth and Magic" style pre-history
/// creation myths, pantheons, and world-rule modifiers. Zero heap allocation.
/// </summary>
public static class ProceduralCreationMythEngine
{
    private static readonly string[] DeityPrefixes =
    {
        "Mor", "Thal", "Kor", "Ael", "Vorn", "Brim", "Syl", "Drak",
        "Kael", "Dur", "Oth", "Vael", "Nyr", "Zul", "Rhu", "Gald"
    };

    private static readonly string[] DeitySuffixes =
    {
        "grim", "aeth", "rak", "orin", "duin", "vash", "mir", "thor",
        "keth", "zar", "wyn", "gath", "ul", "orne", "ith", "bar"
    };

    private static readonly string[] SphereEpithets =
    {
        "Anvil-Born",    // Forge
        "Deep-Delver",   // Stone
        "Star-Weaver",   // Aether
        "Cinder-Heart",  // Ember
        "Rime-Bound",    // Frost
        "Veil-Walker",   // Shadow
        "Root-Singer",   // Verdant
        "Mercurial"      // Quicksilver
    };

    /// <summary>
    /// Deterministically generates the world's pre-history creation myth and pantheon from <paramref name="worldSeed"/>.
    /// </summary>
    public static WorldCreationMyth Generate(ulong worldSeed)
    {
        ulong s = worldSeed ^ 0x9E3779B97F4A7C15UL;
        var origin = (PrimordialOriginKind)(NextUInt(ref s) % 6);
        var act = (CreationActKind)(NextUInt(ref s) % 6);
        var domSphere = (MythSphereKind)(NextUInt(ref s) % 8);
        var secSphere = (MythSphereKind)((((uint)domSphere) + 1 + (NextUInt(ref s) % 7)) % 8);

        MaterialId sacredMat = ResolveSacredMaterial(domSphere);
        FaithMemeKind domFaith = ResolveFaithForSphere(domSphere);

        // Continuous world-rule multipliers derived deterministically from seed & cosmology
        float runicRes = 0.85f + ((NextUInt(ref s) % 51) / 100.0f);     // [0.85, 1.35]
        float artBias = 0.90f + ((NextUInt(ref s) % 41) / 100.0f);      // [0.90, 1.30]
        float faithMult = 0.85f + ((NextUInt(ref s) % 46) / 100.0f);    // [0.85, 1.30]

        var myth = new WorldCreationMyth
        {
            WorldSeed = worldSeed,
            Origin = origin,
            CreationAct = act,
            DominantSphere = domSphere,
            SecondarySphere = secSphere,
            SacredMaterial = sacredMat,
            DominantFaith = domFaith,
            RunicResonanceMultiplier = runicRes,
            ArtifactQualityBias = artBias,
            FaithPowerMultiplier = faithMult,
            DeityCount = WorldCreationMyth.PantheonCapacity,
            Deity0 = BuildDeity(0, domSphere, secSphere, ref s, 1.0f),
            Deity1 = BuildDeity(1, secSphere, domSphere, ref s, 0.82f),
            Deity2 = BuildDeity(2, (MythSphereKind)(((int)domSphere + 3) % 8), secSphere, ref s, 0.65f),
            Deity3 = BuildDeity(3, (MythSphereKind)(((int)secSphere + 5) % 8), domSphere, ref s, 0.52f)
        };

        return myth;
    }

    /// <summary>Formats a concise fantasy summary of the creation myth into <paramref name="dest"/>.</summary>
    public static int FormatOriginSummary(in WorldCreationMyth myth, Span<char> dest)
    {
        string originDesc = myth.Origin switch
        {
            PrimordialOriginKind.AbyssalOcean => "the Abyssal Ocean",
            PrimordialOriginKind.CosmicGeode => "the Cosmic Geode",
            PrimordialOriginKind.EmberVoid => "the Ember Void",
            PrimordialOriginKind.LivingRoots => "the Living Roots",
            PrimordialOriginKind.WhisperingAether => "the Whispering Aether",
            _ => "the Quicksilver Maelstrom"
        };

        string actDesc = myth.CreationAct switch
        {
            CreationActKind.ShatteredAnvil => "shattered the First Anvil",
            CreationActKind.SungIntoStone => "sang the strata into stone",
            CreationActKind.ForgedInQuicksilver => "forged the veins in quicksilver",
            CreationActKind.WovenFromShadow => "wove the caverns from shadow",
            CreationActKind.KindledByDragonfire => "kindled the deep with dragonfire",
            _ => "carved the pillars of the earth"
        };

        return WriteJoined(dest, myth.Deity0.Name.ToString().AsSpan(), " ", myth.Deity0.Epithet.ToString().AsSpan(), " ", actDesc, " from ", originDesc);
    }

    public static MaterialId ResolveSacredMaterial(MythSphereKind sphere) => sphere switch
    {
        MythSphereKind.Forge => MaterialId.MetalAdamantine,
        MythSphereKind.Stone => MaterialId.RockGranite,
        MythSphereKind.Aether => MaterialId.GemSapphire,
        MythSphereKind.Ember => MaterialId.RockObsidian,
        MythSphereKind.Frost => MaterialId.GemDiamond,
        MythSphereKind.Shadow => MaterialId.RockBasalt,
        MythSphereKind.Verdant => MaterialId.WoodOak,
        MythSphereKind.Quicksilver => MaterialId.MetalElectrum,
        _ => MaterialId.MetalSteel
    };

    public static FaithMemeKind ResolveFaithForSphere(MythSphereKind sphere) => sphere switch
    {
        MythSphereKind.Forge or MythSphereKind.Stone => FaithMemeKind.EarthForge,
        MythSphereKind.Verdant => FaithMemeKind.TreeWeaver,
        MythSphereKind.Ember => FaithMemeKind.SunlightPurity,
        MythSphereKind.Shadow => FaithMemeKind.BloodTribe,
        _ => FaithMemeKind.MoonMystery
    };

    public static ReadOnlySpan<char> GetSphereAdjective(MythSphereKind sphere) => sphere switch
    {
        MythSphereKind.Forge => "Runeforged",
        MythSphereKind.Stone => "Deepstone",
        MythSphereKind.Aether => "Aetherbound",
        MythSphereKind.Ember => "Cinderborn",
        MythSphereKind.Frost => "Rimeforged",
        MythSphereKind.Shadow => "Veilspun",
        MythSphereKind.Verdant => "Rootwrought",
        MythSphereKind.Quicksilver => "Quicksilver",
        _ => "Ancient"
    };

    private static PantheonDeityRecord BuildDeity(
        ushort id,
        MythSphereKind primary,
        MythSphereKind secondary,
        ref ulong state,
        float influence)
    {
        string prefix = DeityPrefixes[NextUInt(ref state) % (uint)DeityPrefixes.Length];
        string suffix = DeitySuffixes[NextUInt(ref state) % (uint)DeitySuffixes.Length];
        Span<char> nameBuf = stackalloc char[64];
        int len = 0;
        prefix.AsSpan().CopyTo(nameBuf);
        len += prefix.Length;
        suffix.AsSpan().CopyTo(nameBuf.Slice(len));
        len += suffix.Length;

        string epithet = SphereEpithets[(int)primary % SphereEpithets.Length];
        return new PantheonDeityRecord(
            deityId: (ushort)(id + 1),
            primarySphere: primary,
            secondarySphere: secondary,
            associatedFaith: ResolveFaithForSphere(primary),
            worldInfluenceWeight: influence,
            name: new DfFixedString64(nameBuf.Slice(0, len)),
            epithet: new DfFixedString64(epithet));
    }

    private static int WriteJoined(
        Span<char> dest,
        ReadOnlySpan<char> a,
        ReadOnlySpan<char> b,
        ReadOnlySpan<char> c,
        ReadOnlySpan<char> d,
        ReadOnlySpan<char> e,
        ReadOnlySpan<char> f,
        ReadOnlySpan<char> g)
    {
        int pos = 0;
        pos += CopyClamp(a, dest.Slice(pos));
        pos += CopyClamp(b, dest.Slice(pos));
        pos += CopyClamp(c, dest.Slice(pos));
        pos += CopyClamp(d, dest.Slice(pos));
        pos += CopyClamp(e, dest.Slice(pos));
        pos += CopyClamp(f, dest.Slice(pos));
        pos += CopyClamp(g, dest.Slice(pos));
        return pos;
    }

    private static int CopyClamp(ReadOnlySpan<char> src, Span<char> dst)
    {
        int n = Math.Min(src.Length, dst.Length);
        src.Slice(0, n).CopyTo(dst);
        return n;
    }

    private static uint NextUInt(ref ulong state)
    {
        state ^= state >> 12;
        state ^= state << 25;
        state ^= state >> 27;
        return (uint)((state * 0x2545F4914F6CDD1DUL) >> 32);
    }
}
