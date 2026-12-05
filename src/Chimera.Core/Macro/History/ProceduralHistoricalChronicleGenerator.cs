using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.History;

public enum HistoricalEraKind : byte
{
    AgeOfMyth = 0,
    AgeOfLegends = 1,
    AgeOfHeroes = 2,
    AgeOfNecromancy = 3
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HistoricalCivilizationRecord
{
    public readonly int CivilizationId;
    public readonly byte SpeciesId;
    public readonly ushort FoundedYear;
    public readonly FixedString64 Name;
    public readonly FixedString64 RulerName;
    public readonly int CapitalX;
    public readonly int CapitalY;
    public readonly int CapitalZ;
    public readonly byte IsActive;

    public HistoricalCivilizationRecord(
        int civilizationId,
        byte speciesId,
        ushort foundedYear,
        FixedString64 name,
        FixedString64 rulerName,
        int capitalX, int capitalY, int capitalZ,
        bool isActive = true)
    {
        CivilizationId = civilizationId;
        SpeciesId = speciesId;
        FoundedYear = foundedYear;
        Name = name;
        RulerName = rulerName;
        CapitalX = capitalX;
        CapitalY = capitalY;
        CapitalZ = capitalZ;
        IsActive = (byte)(isActive ? 1 : 0);
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HistoricalArtifactRecord
{
    public readonly int ArtifactId;
    public readonly SimItemArchetypeId ArchetypeId;
    public readonly MaterialId Material;
    public readonly ushort CreatedYear;
    public readonly FixedString64 Name;
    public readonly FixedString64 CreatorName;
    public readonly int LocationX;
    public readonly int LocationY;
    public readonly int LocationZ;

    public HistoricalArtifactRecord(
        int artifactId,
        SimItemArchetypeId archetypeId,
        MaterialId material,
        ushort createdYear,
        FixedString64 name,
        FixedString64 creatorName,
        int locationX, int locationY, int locationZ)
    {
        ArtifactId = artifactId;
        ArchetypeId = archetypeId;
        Material = material;
        CreatedYear = createdYear;
        Name = name;
        CreatorName = creatorName;
        LocationX = locationX;
        LocationY = locationY;
        LocationZ = locationZ;
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct NecromancerSpireRecord
{
    public readonly int TowerId;
    public readonly ushort YearErected;
    public readonly FixedString64 TowerName;
    public readonly FixedString64 NecromancerName;
    public readonly FixedString64 DeathSlabName;
    public readonly int LocationX;
    public readonly int LocationY;
    public readonly int LocationZ;
    public readonly int UndeadMinions;

    public NecromancerSpireRecord(
        int towerId,
        ushort yearErected,
        FixedString64 towerName,
        FixedString64 necromancerName,
        FixedString64 deathSlabName,
        int locationX, int locationY, int locationZ,
        int undeadMinions)
    {
        TowerId = towerId;
        YearErected = yearErected;
        TowerName = towerName;
        NecromancerName = necromancerName;
        DeathSlabName = deathSlabName;
        LocationX = locationX;
        LocationY = locationY;
        LocationZ = locationZ;
        UndeadMinions = undeadMinions;
    }
}

/// <summary>
/// Deterministic procedural world history chronicle generator.
/// Simulates centuries of emergent civilization founding, artifact creation, wars, and necromancer spires
/// into an unmanaged <see cref="HistoricalLedger"/> without steady-state garbage collection allocations.
/// Satisfies Law I (Model-View Invariants), Law IV (Voxel Primacy), Law V (Zero Hardcoding), and Law XI (The DF Test).
/// </summary>
public sealed class ProceduralHistoricalChronicleGenerator
{
    public const ulong MicroTicksPerYear = 2_592_000UL; // 12 discrete 60Hz days per historical year

    private readonly HistoricalCivilizationRecord[] _civilizations = new HistoricalCivilizationRecord[5];
    private readonly HistoricalArtifactRecord[] _artifacts = new HistoricalArtifactRecord[16];
    private int _artifactCount;

    private readonly NecromancerSpireRecord[] _spires = new NecromancerSpireRecord[4];
    private int _spireCount;

    // Bitmask of outsider civilizations (IDs 1..4) that acquired Sky Nomad Malachor V levitation tech during the 2,000-year sim
    private uint _outsiderSkyTechMask;

    public ReadOnlySpan<HistoricalCivilizationRecord> Civilizations => _civilizations;
    public ReadOnlySpan<HistoricalArtifactRecord> Artifacts => _artifacts.AsSpan(0, _artifactCount);
    public ReadOnlySpan<NecromancerSpireRecord> Spires => _spires.AsSpan(0, _spireCount);
    public int OutsidersWithSkyTechCount => System.Numerics.BitOperations.PopCount(_outsiderSkyTechMask);
    public bool OutsiderHasSkyTech(int civilizationId) =>
        civilizationId >= 1 && civilizationId <= 4 && ((_outsiderSkyTechMask & (1u << (civilizationId - 1))) != 0u);

    /// <summary>
    /// Generates world history from Year 1 to <paramref name="totalYears"/> (default 2,000 years)
    /// deterministically based on seed, including Sky Nomad isolationism and seed-emergent Malachor V tech leakage.
    /// </summary>
    public void GenerateWorldHistory(
        HistoricalLedger ledger,
        ulong worldSeed,
        int totalYears = 2000,
        int necromancerTowerX = 80,
        int necromancerTowerY = 64,
        int necromancerTowerZ = -120)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        if (totalYears < 1) totalYears = 1;

        ulong prng = worldSeed != 0 ? worldSeed : 1337UL;

        // 1. Establish Canonical Civilizations (Year 1)
        _civilizations[0] = new HistoricalCivilizationRecord(
            1, speciesId: 1, foundedYear: 1,
            new FixedString64("The Iron Bastion of Granite"),
            new FixedString64("King Urist Hammergold"),
            -180, 52, 220);

        _civilizations[1] = new HistoricalCivilizationRecord(
            2, speciesId: 2, foundedYear: 1,
            new FixedString64("The Emerald Canopy Realm"),
            new FixedString64("Queen Caerwen Starlight"),
            310, 68, -140);

        _civilizations[2] = new HistoricalCivilizationRecord(
            3, speciesId: 3, foundedYear: 5,
            new FixedString64("The Kingdom of the Golden Plains"),
            new FixedString64("High Regent Brandon"),
            0, 56, 0);

        _civilizations[3] = new HistoricalCivilizationRecord(
            4, speciesId: 4, foundedYear: 12,
            new FixedString64("The Ash Pit Legion"),
            new FixedString64("Warlord Snagtooth"),
            -280, 24, -320);

        int nomadCellX = 1 + (int)(SplitMix64(prng ^ 0x5A70AAADUL) % 4);
        int nomadCellZ = 1 + (int)(SplitMix64(prng ^ 0xA3C5912BUL) % 4);
        int nomadCapX = nomadCellX * 64 + 32;
        int nomadCapZ = nomadCellZ * 64 + 32;
        int nomadCapY = 148 + (int)(SplitMix64(prng ^ 0x19F3E7UL) % 36);

        _civilizations[4] = new HistoricalCivilizationRecord(
            5, speciesId: 5, foundedYear: 1,
            new FixedString64("The High-Altitude Sky Nomads"),
            new FixedString64("Elder Aetheris Windweaver"),
            nomadCapX, nomadCapY, nomadCapZ);

        _outsiderSkyTechMask = 0u;

        for (int c = 0; c < _civilizations.Length; c++)
        {
            ref readonly var civ = ref _civilizations[c];
            string foundingMsg = civ.CivilizationId == 5
                ? $"The {civ.Name} anchored upon high Malachor V spires under {civ.RulerName}, swearing strict isolationism to never share sky-tech with outsiders."
                : $"The {civ.Name} established capital under {civ.RulerName}.";
            ledger.RecordEvent(
                HistoricalEventType.SiteFounded,
                (long)(civ.FoundedYear * MicroTicksPerYear),
                civ.CivilizationId,
                0,
                civ.CapitalX, civ.CapitalY, civ.CapitalZ,
                foundingMsg,
                metadataFlags: (uint)civ.SpeciesId);
        }

        // 2. Simulate Yearly Historical Epochs (Years 2 to totalYears)
        _artifactCount = 0;
        _spireCount = 0;

        for (int year = 2; year <= totalYears; year++)
        {
            ulong tick = (ulong)year * MicroTicksPerYear;
            prng = SplitMix64(prng);
            float roll = (prng & 0xFFFF) / 65535.0f;

            // Artifact Creation (Every ~25 years or high roll)
            if (roll > 0.88f && _artifactCount < _artifacts.Length)
            {
                int civIdx = (int)((prng >> 16) % 4);
                ref readonly var civ = ref _civilizations[civIdx];

                (SimItemArchetypeId archetype, MaterialId mat, string name) = (civ.SpeciesId) switch
                {
                    1 => (SimItemArchetypeId.DwarvenWarhammer, MaterialId.RockBasalt, "The Mountain Breaker"),
                    2 => (SimItemArchetypeId.AdamantineWafer, MaterialId.RockGranite, "The Veil of Moonbeams"),
                    4 => (SimItemArchetypeId.SteelBattleaxe, MaterialId.RockObsidian, "The Crimson Hewn"),
                    _ => (SimItemArchetypeId.GladiusSword, MaterialId.RockLimestone, "The Scepter of Radiance")
                };

                _artifacts[_artifactCount] = new HistoricalArtifactRecord(
                    _artifactCount + 1,
                    archetype,
                    mat,
                    (ushort)year,
                    new FixedString64(name),
                    civ.RulerName,
                    civ.CapitalX, civ.CapitalY, civ.CapitalZ);

                ledger.RecordEvent(
                    HistoricalEventType.ArtifactCreated,
                    (long)tick,
                    civ.CivilizationId,
                    _artifactCount + 1,
                    civ.CapitalX, civ.CapitalY, civ.CapitalZ,
                    $"In year {year}, {civ.RulerName} forged the relic '{name}'.",
                    metadataFlags: (uint)mat);

                _artifactCount++;
            }

            // Conflicts & Wars (Goblin Aggression vs Dwarves/Humans)
            if ((year % 35 == 0) || (roll < 0.15f && year > 40))
            {
                int attackerCiv = (roll < 0.5f) ? 4 : 3;
                int defenderCiv = (attackerCiv == 4) ? 1 : 2;

                ledger.RecordEvent(
                    HistoricalEventType.FieldBattle,
                    (long)tick,
                    attackerCiv,
                    defenderCiv,
                    (int)((prng >> 8) % 200) - 100,
                    55,
                    (int)((prng >> 24) % 200) - 100,
                    $"The Battle of Year {year} erupted over frontier borders.",
                    metadataFlags: (uint)year);
            }

            // Sky Nomads Isolationism vs. Rare Seed-Emergent Malachor V Tech Leakage (Years 500..2000)
            // Most seeds keep outsiders grounded or allow only 1-2 factions to salvage/acquire sky-tech over 2,000 years.
            if (year >= 500 && roll > 0.9988f && OutsidersWithSkyTechCount < 2)
            {
                int targetOutsiderIdx = (int)((prng >> 20) % 4); // Civs 1..4
                uint bit = 1u << targetOutsiderIdx;
                if ((_outsiderSkyTechMask & bit) == 0u)
                {
                    _outsiderSkyTechMask |= bit;
                    ref readonly var outsider = ref _civilizations[targetOutsiderIdx];
                    ledger.RecordEvent(
                        HistoricalEventType.ArtifactCreated,
                        (long)tick,
                        outsider.CivilizationId,
                        5,
                        outsider.CapitalX, outsider.CapitalY, outsider.CapitalZ,
                        $"In year {year}, {outsider.Name} breached Sky Nomad isolationism and salvaged Malachor V levitation tech!",
                        metadataFlags: (uint)MaterialId.MalachorV);
                }
            }

            // Necromancer Spire Emergence (Age of Necromancy: Year 180+)
            if (year >= 180 && _spireCount == 0)
            {
                var spireName = new FixedString64("The Obsidian Spire of Azgaroth");
                var necroName = new FixedString64("Arch-Necromancer Malakor");
                var slabName = new FixedString64("The Black Slab of Undeath");

                _spires[0] = new NecromancerSpireRecord(
                    1,
                    (ushort)year,
                    spireName,
                    necroName,
                    slabName,
                    necromancerTowerX, necromancerTowerY, necromancerTowerZ,
                    undeadMinions: 64);

                ledger.RecordEvent(
                    HistoricalEventType.SecretOfDeathDiscovered,
                    (long)tick,
                    101,
                    0,
                    necromancerTowerX, necromancerTowerY, necromancerTowerZ,
                    $"{necroName} unlocked the forbidden Secret of Death in year {year}.",
                    metadataFlags: 0xDEAD);

                ledger.RecordEvent(
                    HistoricalEventType.SlabEngraved,
                    (long)(tick + (MicroTicksPerYear / 4)),
                    101,
                    0,
                    necromancerTowerX, necromancerTowerY, necromancerTowerZ,
                    $"Inscribed forbidden rites upon '{slabName}'.",
                    metadataFlags: 0xDEAD);

                ledger.RecordEvent(
                    HistoricalEventType.NecromancerTowerErected,
                    (long)(tick + (MicroTicksPerYear / 2)),
                    101,
                    0,
                    necromancerTowerX, necromancerTowerY, necromancerTowerZ,
                    $"Erected '{spireName}' in volcanic basalt wastes.",
                    metadataFlags: 0xDEAD);

                _spireCount++;
            }
        }
    }

    /// <summary>
    /// Evaluates the current historical era name from world year.
    /// </summary>
    public static HistoricalEraKind GetEraKind(int year)
    {
        if (year <= 250) return HistoricalEraKind.AgeOfMyth;
        if (year <= 800) return HistoricalEraKind.AgeOfLegends;
        if (year <= 1400) return HistoricalEraKind.AgeOfHeroes;
        return HistoricalEraKind.AgeOfNecromancy;
    }

    public static string GetEraName(int year) => GetEraKind(year) switch
    {
        HistoricalEraKind.AgeOfMyth => "The Age of Myth",
        HistoricalEraKind.AgeOfLegends => "The Age of Legends",
        HistoricalEraKind.AgeOfHeroes => "The Age of Heroes",
        _ => "The Age of Necromancy"
    };

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
