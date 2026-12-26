using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Gameplay;

/// <summary>
/// Deterministic reason fast-travel / skyship departure is blocked or denied.
/// </summary>
public enum FastTravelBlockCode : byte
{
    None = 0,
    InsufficientFootsteps = 1,
    InsufficientCampNights = 2,
    InsufficientTribeStanding = 3,
    NotAtAirshipDock = 4,
    InCombatOrHazard = 5,
    SubterraneanCeiling = 6
}

/// <summary>
/// Seed-permuted ritual action types for contextual environmental mysteries.
/// </summary>
public enum RitualActionKind : byte
{
    StrikeFlint = 0,
    PourSpringWater = 1,
    BurnSporeIncense = 2,
    RingBronzeChime = 3,
    CarveRune = 4,
    ScatterObsidianDust = 5
}

/// <summary>
/// Deep grounded traversal milestones required before long-range skyship travel unlocks.
/// Never shortcuts early traversal or turns fast travel into a free anywhere-teleport.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct GroundedMilestoneRequirements
{
    public readonly float RequiredFootstepsMeters;
    public readonly int RequiredCampNights;
    public readonly float RequiredTribeStanding01;

    public GroundedMilestoneRequirements(
        float requiredFootstepsMeters,
        int requiredCampNights,
        float requiredTribeStanding01)
    {
        RequiredFootstepsMeters = MathF.Max(100.0f, requiredFootstepsMeters);
        RequiredCampNights = Math.Max(1, requiredCampNights);
        RequiredTribeStanding01 = Math.Clamp(requiredTribeStanding01, 0.05f, 1.0f);
    }

    public static GroundedMilestoneRequirements Default => new(
        requiredFootstepsMeters: 2500.0f,
        requiredCampNights: 3,
        requiredTribeStanding01: 0.70f);
}

/// <summary>
/// Anti-guide contextual mystery puzzle generated strictly from world seed + local biome + local geology.
/// Permutes glyph, ritual, and alchemical recipe combinations per seed and region cell so online
/// walkthroughs cannot provide a universal answer. Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct SeedContextualMystery : IEquatable<SeedContextualMystery>
{
    public const int GlyphAlphabetSize = 8;
    public const int RitualAlphabetSize = 6;

    public readonly ulong WorldSeed;
    public readonly BiomeId Biome;
    public readonly StratigraphicLayerType GeologyLayer;
    public readonly MaterialId KeystoneMaterial;
    public readonly int RegionCellX;
    public readonly int RegionCellZ;

    public readonly byte Glyph0;
    public readonly byte Glyph1;
    public readonly byte Glyph2;
    public readonly byte Glyph3;

    public readonly RitualActionKind Ritual0;
    public readonly RitualActionKind Ritual1;
    public readonly RitualActionKind Ritual2;

    public readonly byte CatalystSlot;
    public readonly byte VesselSlot;
    public readonly byte ThermalTier;
    public readonly uint MysterySignature;

    private SeedContextualMystery(
        ulong worldSeed,
        BiomeId biome,
        StratigraphicLayerType geologyLayer,
        MaterialId keystoneMaterial,
        int regionCellX,
        int regionCellZ,
        byte glyph0,
        byte glyph1,
        byte glyph2,
        byte glyph3,
        RitualActionKind ritual0,
        RitualActionKind ritual1,
        RitualActionKind ritual2,
        byte catalystSlot,
        byte vesselSlot,
        byte thermalTier,
        uint mysterySignature)
    {
        WorldSeed = worldSeed;
        Biome = biome;
        GeologyLayer = geologyLayer;
        KeystoneMaterial = keystoneMaterial;
        RegionCellX = regionCellX;
        RegionCellZ = regionCellZ;
        Glyph0 = glyph0;
        Glyph1 = glyph1;
        Glyph2 = glyph2;
        Glyph3 = glyph3;
        Ritual0 = ritual0;
        Ritual1 = ritual1;
        Ritual2 = ritual2;
        CatalystSlot = catalystSlot;
        VesselSlot = vesselSlot;
        ThermalTier = thermalTier;
        MysterySignature = mysterySignature;
    }

    /// <summary>
    /// Deterministically permutes a contextual mystery using world seed, biome, stratigraphic geology,
    /// and 64m region cell coordinates. Uses stack-only Fisher-Yates permutation (0-byte GC).
    /// </summary>
    public static SeedContextualMystery Generate(
        ulong worldSeed,
        BiomeId biome,
        StratigraphicLayerType geology,
        int regionCellX,
        int regionCellZ,
        MaterialId keystoneMaterial = MaterialId.None)
    {
        ulong state = MixSeedContext(worldSeed, biome, geology, keystoneMaterial, regionCellX, regionCellZ);

        // Permute 8 glyph symbols on stack and take first 4 distinct glyphs
        Span<byte> glyphs = stackalloc byte[GlyphAlphabetSize];
        for (int i = 0; i < GlyphAlphabetSize; i++) glyphs[i] = (byte)i;
        for (int i = GlyphAlphabetSize - 1; i > 0; i--)
        {
            state = SplitMix64(state);
            int j = (int)(state % (uint)(i + 1));
            (glyphs[i], glyphs[j]) = (glyphs[j], glyphs[i]);
        }

        // Permute 6 ritual actions on stack and take first 3 distinct ritual steps
        Span<byte> rituals = stackalloc byte[RitualAlphabetSize];
        for (int i = 0; i < RitualAlphabetSize; i++) rituals[i] = (byte)i;
        for (int i = RitualAlphabetSize - 1; i > 0; i--)
        {
            state = SplitMix64(state);
            int j = (int)(state % (uint)(i + 1));
            (rituals[i], rituals[j]) = (rituals[j], rituals[i]);
        }

        state = SplitMix64(state);
        byte catalystSlot = (byte)(state % 5U);
        state = SplitMix64(state);
        byte vesselSlot = (byte)(state % 4U);
        state = SplitMix64(state);
        byte thermalTier = (byte)(1U + (state % 4U));

        MaterialId resolvedKeystone = keystoneMaterial != MaterialId.None
            ? keystoneMaterial
            : DeriveKeystoneMaterial(geology, state);

        state = SplitMix64(state);
        uint signature = (uint)(state ^ (state >> 32));

        return new SeedContextualMystery(
            worldSeed,
            biome,
            geology,
            resolvedKeystone,
            regionCellX,
            regionCellZ,
            glyphs[0],
            glyphs[1],
            glyphs[2],
            glyphs[3],
            (RitualActionKind)rituals[0],
            (RitualActionKind)rituals[1],
            (RitualActionKind)rituals[2],
            catalystSlot,
            vesselSlot,
            thermalTier,
            signature);
    }

    public bool MatchesGlyphSequence(byte g0, byte g1, byte g2, byte g3) =>
        Glyph0 == g0 && Glyph1 == g1 && Glyph2 == g2 && Glyph3 == g3;

    public bool MatchesRitualSequence(RitualActionKind r0, RitualActionKind r1, RitualActionKind r2) =>
        Ritual0 == r0 && Ritual1 == r1 && Ritual2 == r2;

    public bool Equals(SeedContextualMystery other) =>
        WorldSeed == other.WorldSeed &&
        Biome == other.Biome &&
        GeologyLayer == other.GeologyLayer &&
        KeystoneMaterial == other.KeystoneMaterial &&
        RegionCellX == other.RegionCellX &&
        RegionCellZ == other.RegionCellZ &&
        MysterySignature == other.MysterySignature;

    public override bool Equals(object? obj) => obj is SeedContextualMystery other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(WorldSeed, Biome, GeologyLayer, RegionCellX, RegionCellZ, MysterySignature);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong MixSeedContext(
        ulong worldSeed,
        BiomeId biome,
        StratigraphicLayerType geology,
        MaterialId keystone,
        int cellX,
        int cellZ)
    {
        ulong h = worldSeed ^ 0x9E3779B97F4A7C15UL;
        h = SplitMix64(h ^ ((ulong)biome * 0xBF58476D1CE4E5B9UL));
        h = SplitMix64(h ^ ((ulong)geology * 0x94D049BB133111EBUL));
        h = SplitMix64(h ^ ((ulong)keystone * 0xD6E8FEB86659FD93UL));
        h = SplitMix64(h ^ ((ulong)(uint)cellX | ((ulong)(uint)cellZ << 32)));
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    private static MaterialId DeriveKeystoneMaterial(StratigraphicLayerType geology, ulong state) => geology switch
    {
        StratigraphicLayerType.Soil => MaterialId.SoilClay,
        StratigraphicLayerType.Sedimentary => (state & 1UL) == 0 ? MaterialId.RockLimestone : MaterialId.RockSandstone,
        StratigraphicLayerType.Metamorphic => (state & 1UL) == 0 ? MaterialId.RockMarble : MaterialId.RockSlate,
        StratigraphicLayerType.IgneousExtrusive => (state & 1UL) == 0 ? MaterialId.RockBasalt : MaterialId.RockObsidian,
        StratigraphicLayerType.IgneousIntrusive => MaterialId.RockGranite,
        StratigraphicLayerType.PlutonicCore => MaterialId.RockSlade,
        _ => MaterialId.RockLimestone
    };
}

/// <summary>
/// Unmanaged telemetry snapshot for <see cref="GroundedLivingWorldEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct GroundedWorldSnapshot
{
    public float FootstepsMeters;
    public int CampNightsSurvived;
    public float LocalTribeStanding01;
    public FastTravelBlockCode BlockCode;
    public bool AirshipLicenseEarned;
    public int MysteriesSolvedCount;
    public SeedContextualMystery ActiveMystery;
    public ulong LastUpdatedTick;
}

/// <summary>
/// Pure C# engine enforcing grounded living-world traversal, milestone-gated skyship licenses
/// (anti-fast-travel), and seed + biome + geology contextual mysteries (anti-guide).
/// Zero Godot references and 0-byte steady-state GC allocations.
/// </summary>
public sealed class GroundedLivingWorldEngine
{
    public const float MaxSingleTickFootstepMeters = 4.0f;

    private double _footstepsAccumulatedMeters;
    private ulong _worldSeed;

    public float FootstepsMeters => (float)_footstepsAccumulatedMeters;
    public int CampNightsSurvived { get; private set; }
    public float LocalTribeStanding01 { get; private set; }
    public FastTravelBlockCode FastTravelBlockCode { get; private set; } = FastTravelBlockCode.InsufficientFootsteps;
    public bool AirshipLicenseEarned { get; private set; }
    public int MysteriesSolvedCount { get; private set; }
    public GroundedMilestoneRequirements Requirements { get; private set; } = GroundedMilestoneRequirements.Default;
    public SeedContextualMystery CurrentMystery { get; private set; }

    /// <summary>
    /// Pre-allocated compile-time literal describing why long-range fast travel is blocked (0B GC).
    /// </summary>
    public string FastTravelBlockedReason => GetBlockReasonText(FastTravelBlockCode);

    public void Reset(ulong worldSeed, in GroundedMilestoneRequirements? requirements = null)
    {
        _worldSeed = worldSeed;
        Requirements = requirements ?? GroundedMilestoneRequirements.Default;
        _footstepsAccumulatedMeters = 0.0;
        CampNightsSurvived = 0;
        LocalTribeStanding01 = 0.0f;
        AirshipLicenseEarned = false;
        MysteriesSolvedCount = 0;
        CurrentMystery = SeedContextualMystery.Generate(
            worldSeed,
            BiomeId.Plains,
            StratigraphicLayerType.Sedimentary,
            0,
            0);
        EvaluateLicenseAndBlockState();
    }

    /// <summary>
    /// Credits grounded walking distance. Ignores airborne skips, teleports, or non-finite deltas.
    /// </summary>
    public float RecordGroundedStep(
        in Vector3 previousPos,
        in Vector3 currentPos,
        bool isGrounded,
        bool isTeleportOrWarp = false)
    {
        if (!isGrounded || isTeleportOrWarp)
        {
            EvaluateLicenseAndBlockState();
            return 0.0f;
        }

        float dx = currentPos.X - previousPos.X;
        float dz = currentPos.Z - previousPos.Z;
        if (!float.IsFinite(dx) || !float.IsFinite(dz)) return 0.0f;

        float horizontalMeters = MathF.Sqrt((dx * dx) + (dz * dz));
        if (horizontalMeters <= 1e-4f || horizontalMeters > MaxSingleTickFootstepMeters)
        {
            return 0.0f;
        }

        _footstepsAccumulatedMeters += horizontalMeters;
        EvaluateLicenseAndBlockState();
        return horizontalMeters;
    }

    /// <summary>
    /// Records a real survived camp night (requires an active campfire or grounded camp rest).
    /// </summary>
    public bool RecordCampNightSurvived(bool wasCampfireLit, bool wasRested)
    {
        if (!wasCampfireLit && !wasRested)
        {
            EvaluateLicenseAndBlockState();
            return false;
        }

        CampNightsSurvived++;
        EvaluateLicenseAndBlockState();
        return true;
    }

    public void AddTribeStandingDelta(float delta)
    {
        if (!float.IsFinite(delta)) return;
        LocalTribeStanding01 = Math.Clamp(LocalTribeStanding01 + delta, 0.0f, 1.0f);
        EvaluateLicenseAndBlockState();
    }

    /// <summary>
    /// Recomputes <see cref="AirshipLicenseEarned"/> and <see cref="FastTravelBlockCode"/>
    /// strictly from earned grounded traversal, survival, and tribe standing milestones.
    /// </summary>
    public void EvaluateLicenseAndBlockState()
    {
        bool footstepsMet = FootstepsMeters >= Requirements.RequiredFootstepsMeters;
        bool nightsMet = CampNightsSurvived >= Requirements.RequiredCampNights;
        bool standingMet = LocalTribeStanding01 >= Requirements.RequiredTribeStanding01;

        AirshipLicenseEarned = footstepsMet && nightsMet && standingMet;

        if (!footstepsMet)
        {
            FastTravelBlockCode = FastTravelBlockCode.InsufficientFootsteps;
        }
        else if (!nightsMet)
        {
            FastTravelBlockCode = FastTravelBlockCode.InsufficientCampNights;
        }
        else if (!standingMet)
        {
            FastTravelBlockCode = FastTravelBlockCode.InsufficientTribeStanding;
        }
        else
        {
            FastTravelBlockCode = FastTravelBlockCode.None;
        }
    }

    /// <summary>
    /// Evaluates whether an airship departure is allowed right now. Even after earning
    /// <see cref="AirshipLicenseEarned"/>, departure still requires a real airship dock,
    /// clear sky overhead, and zero active combat/hazard (never free arbitrary fast travel).
    /// </summary>
    public bool TryAuthorizeAirshipDeparture(
        bool atAirshipDock,
        bool inCombatOrHazard,
        bool hasClearSkyAbove,
        out FastTravelBlockCode blockCode)
    {
        EvaluateLicenseAndBlockState();
        if (!AirshipLicenseEarned)
        {
            blockCode = FastTravelBlockCode;
            return false;
        }

        if (inCombatOrHazard)
        {
            blockCode = FastTravelBlockCode.InCombatOrHazard;
            return false;
        }

        if (!hasClearSkyAbove)
        {
            blockCode = FastTravelBlockCode.SubterraneanCeiling;
            return false;
        }

        if (!atAirshipDock)
        {
            blockCode = FastTravelBlockCode.NotAtAirshipDock;
            return false;
        }

        blockCode = FastTravelBlockCode.None;
        return true;
    }

    /// <summary>
    /// Updates <see cref="CurrentMystery"/> for the player's current world seed, biome,
    /// stratigraphic geology layer, and 64m precinct cell. Zero allocations.
    /// </summary>
    public SeedContextualMystery UpdateContextualMystery(
        ulong worldSeed,
        BiomeId biome,
        StratigraphicLayerType geology,
        int worldX,
        int worldZ,
        MaterialId keystoneMaterial = MaterialId.None)
    {
        _worldSeed = worldSeed;
        int cellX = worldX >> 6;
        int cellZ = worldZ >> 6;

        if (CurrentMystery.WorldSeed != worldSeed ||
            CurrentMystery.Biome != biome ||
            CurrentMystery.GeologyLayer != geology ||
            CurrentMystery.RegionCellX != cellX ||
            CurrentMystery.RegionCellZ != cellZ ||
            (keystoneMaterial != MaterialId.None && CurrentMystery.KeystoneMaterial != keystoneMaterial))
        {
            CurrentMystery = SeedContextualMystery.Generate(
                worldSeed,
                biome,
                geology,
                cellX,
                cellZ,
                keystoneMaterial);
        }

        return CurrentMystery;
    }

    /// <summary>
    /// Validates a player's glyph + ritual attempt against the active seed-contextual mystery.
    /// Awards tribe standing on success without allocating.
    /// </summary>
    public bool TrySolveActiveMystery(
        byte g0,
        byte g1,
        byte g2,
        byte g3,
        RitualActionKind r0,
        RitualActionKind r1,
        RitualActionKind r2)
    {
        if (!CurrentMystery.MatchesGlyphSequence(g0, g1, g2, g3) ||
            !CurrentMystery.MatchesRitualSequence(r0, r1, r2))
        {
            return false;
        }

        MysteriesSolvedCount++;
        AddTribeStandingDelta(0.08f);
        return true;
    }

    public GroundedWorldSnapshot BuildSnapshot(ulong microTickIndex) => new()
    {
        FootstepsMeters = FootstepsMeters,
        CampNightsSurvived = CampNightsSurvived,
        LocalTribeStanding01 = LocalTribeStanding01,
        BlockCode = FastTravelBlockCode,
        AirshipLicenseEarned = AirshipLicenseEarned,
        MysteriesSolvedCount = MysteriesSolvedCount,
        ActiveMystery = CurrentMystery,
        LastUpdatedTick = microTickIndex
    };

    public static string GetBlockReasonText(FastTravelBlockCode code) => code switch
    {
        FastTravelBlockCode.None => "Airship license earned; departure permitted from an open-sky airship dock.",
        FastTravelBlockCode.InsufficientFootsteps => "Blocked: walk more of the living world on foot before airship licensing.",
        FastTravelBlockCode.InsufficientCampNights => "Blocked: survive more nights camped in the wild before airship licensing.",
        FastTravelBlockCode.InsufficientTribeStanding => "Blocked: earn deeper standing with local tribes before airship licensing.",
        FastTravelBlockCode.NotAtAirshipDock => "Blocked: skyship travel requires boarding at a physical airship mooring dock.",
        FastTravelBlockCode.InCombatOrHazard => "Blocked: cannot launch skyship while in combat or environmental hazard.",
        FastTravelBlockCode.SubterraneanCeiling => "Blocked: subterranean roof overhead; ascend to open sky first.",
        _ => "Blocked: grounded world travel requirements not met."
    };
}
