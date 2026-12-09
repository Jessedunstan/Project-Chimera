using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.History;

/// <summary>
/// Unmanaged record of a dark obsidian slab or necromantic grimoire inscribed with the secrets of life and death.
/// Pure C# Core, zero Godot dependencies, unmanaged struct (Law I, IV, XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct NecromancerGrimoireSlab
{
    public uint SlabId;
    public DfFixedString64 Title;
    public uint AuthorEntityId;
    public ushort PrimaryMaterialId; // RockObsidian = 151
    public byte MasteryLevel;        // 1 = Acolyte, 2 = Master, 3 = Demilich
    public byte Flags;
    public ulong InscriptionMicroTick;

    public NecromancerGrimoireSlab(
        uint slabId,
        DfFixedString64 title,
        uint authorEntityId,
        ushort primaryMaterialId,
        byte masteryLevel,
        ulong inscriptionMicroTick)
    {
        SlabId = slabId;
        Title = title;
        AuthorEntityId = authorEntityId;
        PrimaryMaterialId = primaryMaterialId;
        MasteryLevel = masteryLevel;
        Flags = 0;
        InscriptionMicroTick = inscriptionMicroTick;
    }
}

/// <summary>
/// Autonomous procedural engine for necromancer grimoires, dark slab inscriptions,
/// and chronicle event recording.
/// Enforces Law I (Pure C# Core), Law IV (Voxel & Material Primacy), and Law XI (DF Living History).
/// Zero steady-state heap allocations.
/// </summary>
public static class DfNecromancerGrimoireEngine
{
    private static readonly string[] GrimoireTitles =
    [
        "Secrets of Life and Death",
        "The Obsidian Litany of Mortality",
        "Treatise on the Undying Pulse",
        "Chronicles of the Pale Spire",
        "The Black Codex of Bone",
        "Grimoire of the Endless Dusk",
        "Tome of the Silent Shroud",
        "Discourse on the Reanimated Vessel"
    ];

    /// <summary>
    /// Deterministically generates a necromancer grimoire slab from world seed and author ID.
    /// Pure C#, zero heap allocations in inner loop.
    /// </summary>
    public static NecromancerGrimoireSlab GenerateGrimoireSlab(
        ulong seed,
        uint authorId,
        ulong microTick)
    {
        // 64-bit SplitMix hash derivation
        ulong z = (seed ^ (ulong)authorId ^ 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        ulong hash = z ^ (z >> 31);

        int titleIndex = (int)(hash % (ulong)GrimoireTitles.Length);
        byte mastery = (byte)(1 + (hash >> 8) % 3);
        uint slabId = (uint)((hash >> 16) & 0x7FFFFFFFUL) + 1;

        return new NecromancerGrimoireSlab(
            slabId,
            new DfFixedString64(GrimoireTitles[titleIndex].AsSpan()),
            authorId,
            (ushort)MaterialId.RockObsidian,
            mastery,
            microTick
        );
    }

    /// <summary>
    /// Records the founding of a necromancer tower and the inscription of its dark grimoire slab
    /// into the living historical chronicle ledger.
    /// </summary>
    public static bool RecordTowerAndGrimoireInChronicle(
        DfHistoricalLedger ledger,
        in NecromancerGrimoireSlab slab,
        int chunkX,
        int chunkZ,
        ulong microTick,
        out ulong towerEventId,
        out ulong grimoireEventId)
    {
        ArgumentNullException.ThrowIfNull(ledger);

        // 1. Record Tower Founding
        Span<char> towerDesc = stackalloc char[64];
        int written = 0;
        "Necromancer Spire raised at [".AsSpan().CopyTo(towerDesc);
        written += 28;
        if (chunkX.TryFormat(towerDesc[written..], out int cxLen)) written += cxLen;
        if (written < 63) towerDesc[written++] = ',';
        if (chunkZ.TryFormat(towerDesc[written..], out int czLen)) written += czLen;
        if (written < 63) towerDesc[written++] = ']';

        bool okTower = ledger.TryRecordEvent(
            microTick,
            DfHistoricalEventType.NecromancerTowerRaised,
            (ushort)slab.AuthorEntityId,
            0,
            towerDesc[..written],
            out towerEventId
        );

        // 2. Record Grimoire Inscription (0-byte GC stackalloc copy)
        Span<char> slabBuf = stackalloc char[64];
        int titleLen = slab.Title.CopyTo(slabBuf);
        bool okGrimoire = ledger.TryRecordEvent(
            microTick,
            DfHistoricalEventType.SecretsOfLifeAndDeathWritten,
            (ushort)slab.AuthorEntityId,
            (ushort)slab.SlabId,
            slabBuf[..titleLen],
            out grimoireEventId
        );

        return okTower && okGrimoire;
    }

    /// <summary>
    /// Unified live-ledger bridge: records Necromancer Spire + Dark Slab inscription directly into
    /// the main world's <see cref="HistoricalLedger"/> so /chronicle and _miniMapHud stay 100% synchronized.
    /// </summary>
    public static void RecordTowerAndGrimoireInLiveLedger(
        HistoricalLedger ledger,
        in NecromancerGrimoireSlab slab,
        int worldX,
        int worldY,
        int worldZ,
        long year)
    {
        if (ledger == null) return;
        Span<char> nameBuf = stackalloc char[64];
        int len = slab.Title.CopyTo(nameBuf);
        ledger.RecordEvent(HistoricalEventType.NecromancerTowerErected, year, (int)slab.AuthorEntityId, 0, worldX, worldY, worldZ, "Obsidian Spire".AsSpan());
        ledger.RecordEvent(HistoricalEventType.SlabEngraved, year, (int)slab.AuthorEntityId, 0, worldX, worldY + 10, worldZ, nameBuf[..len]);
    }
}
