using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.Voxels;

namespace Chimera.Core.Possession;

/// <summary>
/// Ways a discovered species earns <c>became</c> eligibility in the Numbered Creature Codex (REQ-ORB-12).
/// </summary>
[Flags]
public enum CodexBecamePathMask : byte
{
    None = 0,
    LifecycleOrOffspring = 1 << 0, // (1) Completing its lifecycle / spawning offspring
    PossessionLockIn = 1 << 1,     // (2) Locking in as primary host via orb possession
    EmpathyBefriend = 1 << 2,      // (3) Empathizing / befriending (e.g., feeding or patting)
    All = LifecycleOrOffspring | PossessionLockIn | EmpathyBefriend
}

public enum CodexEventKind : byte
{
    None = 0,
    Discovered = 1,
    AbsorbedByKill = 2,
    BecameConditionEarned = 3,
    RedeemedBecame = 4,
    AppendedNewSpecies = 5
}

/// <summary>
/// Per-species <c>absorbed</c> / <c>became</c> rule record matching <c>docs/CREATURE_REFERENCE_CATALOG.md</c>.
/// Unmanaged struct for 0-byte steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct CodexSpeciesRule
{
    public readonly ushort SequentialCodexId;
    public readonly CreatureSpeciesId SpeciesId;
    public readonly bool CanAbsorbByKill;
    public readonly CodexBecamePathMask AllowedBecamePaths;
    public readonly CodexBecamePathMask PrimaryBecamePath;
    public readonly float EmpathyThreshold;
    public readonly byte OffspringRequirement;

    public CodexSpeciesRule(
        ushort sequentialCodexId,
        CreatureSpeciesId speciesId,
        bool canAbsorbByKill,
        CodexBecamePathMask allowedBecamePaths,
        CodexBecamePathMask primaryBecamePath,
        float empathyThreshold = 1.0f,
        byte offspringRequirement = 1)
    {
        SequentialCodexId = sequentialCodexId;
        SpeciesId = speciesId;
        CanAbsorbByKill = canAbsorbByKill;
        AllowedBecamePaths = allowedBecamePaths;
        PrimaryBecamePath = primaryBecamePath;
        EmpathyThreshold = MathF.Max(0.1f, empathyThreshold);
        OffspringRequirement = Math.Max((byte)1, offspringRequirement);
    }
}

/// <summary>
/// Law V compliant configuration for <see cref="CreatureCodexEngine"/>.
/// Stores <see cref="CodexRedeemMin"/> from <see cref="WorldConfig"/> rather than hardcoding thresholds.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct CreatureCodexSettings
{
    public readonly int CodexRedeemMin;
    public readonly float DefaultEmpathyIncrement;
    public readonly float LifecycleCompletionThreshold01;

    public CreatureCodexSettings(
        int codexRedeemMin,
        float defaultEmpathyIncrement = 0.35f,
        float lifecycleCompletionThreshold01 = 1.0f)
    {
        CodexRedeemMin = Math.Clamp(codexRedeemMin, 1, CreatureCodexEngine.MaxCodexEntries);
        DefaultEmpathyIncrement = Math.Clamp(defaultEmpathyIncrement, 0.05f, 1.0f);
        LifecycleCompletionThreshold01 = Math.Clamp(lifecycleCompletionThreshold01, 0.5f, 1.0f);
    }

    public static CreatureCodexSettings Default => new(30);

    public static CreatureCodexSettings FromWorld(in WorldConfig config) =>
        new(config.CodexRedeemMin);
}

/// <summary>
/// Unmanaged per-species slot in the Numbered <c>CreatureCodex</c>.
/// Sequential IDs are invariant; new additions strictly append at the end.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CreatureCodexEntry
{
    public ushort SequentialCodexId;
    public CreatureSpeciesId SpeciesId;
    public uint CustomSpeciesCode;
    public bool IsRegistered;
    public bool Discovered;
    public bool Absorbed;
    public bool Became;
    public bool LifecycleOrOffspringEarned;
    public bool PossessionLockInEarned;
    public bool EmpathyBefriendEarned;
    public CodexBecamePathMask AllowedBecamePaths;
    public CodexBecamePathMask EarnedBecamePaths;
    public float EmpathyProgress01;
    public float LifecycleProgress01;
    public float EmpathyRequirement;
    public int OffspringCount;
    public int KillCount;
    public ulong FirstDiscoveredTick;
    public ulong AbsorbedTick;
    public ulong BecameTick;

    public readonly bool HasAnyEarnedBecameCondition =>
        (EarnedBecamePaths & AllowedBecamePaths) != CodexBecamePathMask.None;

    public readonly bool CanRedeemNow(bool isGlobalRedeemUnlocked) =>
        IsRegistered && Discovered && isGlobalRedeemUnlocked && !Became && HasAnyEarnedBecameCondition;
}

/// <summary>
/// Lock-free unmanaged summary snapshot of <see cref="CreatureCodexEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CreatureCodexSnapshot
{
    public ulong MicroTick;
    public int TotalRegisteredCount;
    public int DiscoveredCount;
    public int AbsorbedCount;
    public int BecameCount;
    public int RedeemEligibleCount;
    public int CodexRedeemMin;
    public bool IsRedeemUnlocked;
    public ushort LastUpdatedCodexId;
    public CreatureSpeciesId LastUpdatedSpecies;
    public CodexEventKind LastEventKind;
    public ulong LastEventTick;
}

/// <summary>
/// Pre-allocated reference frame wrapper for lock-free <see cref="Chimera.Core.Presentation.DoubleBufferedSnapshot{T}"/>.
/// </summary>
public sealed class CreatureCodexSnapshotFrame
{
    public CreatureCodexSnapshot Data;
}

/// <summary>
/// Pure C# 60Hz Numbered Creature Codex state machine (REQ-ORB-12):
/// - Assigns immutable sequential IDs to every creature/humanoid (new additions append at the end).
/// - Killing a creature unlocks <c>absorbed</c> (absorbing its orb as a newer incarnation).
/// - Discovering at least <c>CodexRedeemMin</c> (default 30) creatures unlocks the <c>Redeem</c> action.
/// - <c>Redeem</c> unlocks <c>became</c> for entries that earned (1) lifecycle/offspring, (2) possession lock-in,
///   or (3) empathy/befriending (e.g., feeding/patting), per <c>docs/CREATURE_REFERENCE_CATALOG.md</c>.
/// Zero Godot references, zero <see cref="System.Random"/>, zero steady-state GC allocations.
/// </summary>
public sealed class CreatureCodexEngine
{
    public const int MaxCodexEntries = 128;

    private static readonly CodexSpeciesRule[] CanonicalRules =
    {
        new(1,  CreatureSpeciesId.Dwarf,                  true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.PossessionLockIn,     1.0f),
        new(2,  CreatureSpeciesId.HighElf,                true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.PossessionLockIn,     1.0f),
        new(3,  CreatureSpeciesId.Human,                  true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.PossessionLockIn,     1.0f),
        new(4,  CreatureSpeciesId.Goblin,                 true, CodexBecamePathMask.LifecycleOrOffspring | CodexBecamePathMask.PossessionLockIn | CodexBecamePathMask.EmpathyBefriend, CodexBecamePathMask.PossessionLockIn, 1.35f),
        new(5,  CreatureSpeciesId.SubterraneanTroglodyte, true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.PossessionLockIn,     1.40f),
        new(6,  CreatureSpeciesId.CavernQuadruped,        true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.EmpathyBefriend,      0.85f),
        new(7,  CreatureSpeciesId.GreenLizard,            true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.EmpathyBefriend,      1.0f),
        new(8,  CreatureSpeciesId.PinkLizard,             true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.EmpathyBefriend,      1.0f),
        new(9,  CreatureSpeciesId.RedLizardApex,          true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.PossessionLockIn,     1.75f),
        new(10, CreatureSpeciesId.WhiteLizard,            true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.EmpathyBefriend,      1.15f),
        new(11, CreatureSpeciesId.CyanLizard,             true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.PossessionLockIn,     1.10f),
        new(12, CreatureSpeciesId.Batfly,                 true, CodexBecamePathMask.LifecycleOrOffspring | CodexBecamePathMask.EmpathyBefriend | CodexBecamePathMask.PossessionLockIn, CodexBecamePathMask.LifecycleOrOffspring, 0.70f),
        new(13, CreatureSpeciesId.ForgottenBeastQuadruped,true, CodexBecamePathMask.LifecycleOrOffspring | CodexBecamePathMask.PossessionLockIn,    CodexBecamePathMask.PossessionLockIn,     2.0f),
        new(14, CreatureSpeciesId.ForgottenBeastSerpent,  true, CodexBecamePathMask.LifecycleOrOffspring | CodexBecamePathMask.PossessionLockIn,    CodexBecamePathMask.PossessionLockIn,     2.0f),
        new(15, CreatureSpeciesId.ForgottenBeastBlob,     true, CodexBecamePathMask.LifecycleOrOffspring | CodexBecamePathMask.PossessionLockIn,    CodexBecamePathMask.PossessionLockIn,     2.0f),
        new(16, CreatureSpeciesId.ForgottenBeastArthropod,true, CodexBecamePathMask.LifecycleOrOffspring | CodexBecamePathMask.PossessionLockIn,    CodexBecamePathMask.PossessionLockIn,     2.0f),
        new(17, CreatureSpeciesId.ForgottenBeastAvian,    true, CodexBecamePathMask.LifecycleOrOffspring | CodexBecamePathMask.PossessionLockIn,    CodexBecamePathMask.PossessionLockIn,     2.0f),
        new(18, CreatureSpeciesId.ForgottenBeastHumanoid, true, CodexBecamePathMask.LifecycleOrOffspring | CodexBecamePathMask.PossessionLockIn,    CodexBecamePathMask.PossessionLockIn,     2.0f),
        new(19, CreatureSpeciesId.ThrallSeveredHand,      true, CodexBecamePathMask.PossessionLockIn,                                              CodexBecamePathMask.PossessionLockIn,     2.0f),
        new(20, CreatureSpeciesId.ThrallSeveredHead,      true, CodexBecamePathMask.PossessionLockIn,                                              CodexBecamePathMask.PossessionLockIn,     2.0f),
        new(21, CreatureSpeciesId.ThrallSkeletalRemains,  true, CodexBecamePathMask.PossessionLockIn,                                              CodexBecamePathMask.PossessionLockIn,     2.0f),
        new(22, CreatureSpeciesId.EvolutionaryRobot,      true, CodexBecamePathMask.PossessionLockIn | CodexBecamePathMask.EmpathyBefriend,          CodexBecamePathMask.PossessionLockIn,     1.20f),
        new(23, CreatureSpeciesId.ReefMantaRay,           true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.EmpathyBefriend,      0.90f),
        new(24, CreatureSpeciesId.AbyssalAngler,          true, CodexBecamePathMask.LifecycleOrOffspring | CodexBecamePathMask.PossessionLockIn,    CodexBecamePathMask.LifecycleOrOffspring, 1.50f),
        new(25, CreatureSpeciesId.AbyssalLeviathan,       true, CodexBecamePathMask.LifecycleOrOffspring | CodexBecamePathMask.PossessionLockIn,    CodexBecamePathMask.PossessionLockIn,     2.0f),
        new(26, CreatureSpeciesId.ArmoredTrenchCrab,      true, CodexBecamePathMask.All,                                                           CodexBecamePathMask.EmpathyBefriend,      1.05f),
    };

    private readonly CreatureCodexEntry[] _entries = new CreatureCodexEntry[MaxCodexEntries];
    private readonly int[] _speciesToIndex = new int[256];
    private int _entryCount;
    private int _discoveredCount;
    private int _absorbedCount;
    private int _becameCount;
    private ushort _lastUpdatedCodexId;
    private CreatureSpeciesId _lastUpdatedSpecies;
    private CodexEventKind _lastEventKind;
    private ulong _lastEventTick;

    public CreatureCodexEngine()
    {
        Reset();
    }

    public int TotalRegisteredCount => _entryCount;
    public int DiscoveredCount => _discoveredCount;
    public int AbsorbedCount => _absorbedCount;
    public int BecameCount => _becameCount;

    public bool IsRedeemUnlocked(in CreatureCodexSettings settings) =>
        _discoveredCount >= settings.CodexRedeemMin;

    public ReadOnlySpan<CreatureCodexEntry> Entries => _entries.AsSpan(0, _entryCount);

    public void Reset()
    {
        Array.Clear(_entries, 0, _entries.Length);
        Array.Fill(_speciesToIndex, -1);
        _entryCount = 0;
        _discoveredCount = 0;
        _absorbedCount = 0;
        _becameCount = 0;
        _lastUpdatedCodexId = 0;
        _lastUpdatedSpecies = CreatureSpeciesId.None;
        _lastEventKind = CodexEventKind.None;
        _lastEventTick = 0;

        for (int i = 0; i < CanonicalRules.Length; i++)
        {
            RegisterRuleInternal(in CanonicalRules[i]);
        }
    }

    /// <summary>
    /// Appends a newly introduced species strictly at the end of the sequential Codex ID table.
    /// Existing IDs never shift.
    /// </summary>
    public ushort AppendNewSpecies(
        uint customSpeciesCode,
        CodexBecamePathMask allowedBecamePaths = CodexBecamePathMask.All,
        float empathyThreshold = 1.0f,
        ulong microTick = 0)
    {
        int existingIdx = FindCustomIndex(customSpeciesCode);
        if (existingIdx >= 0) return _entries[existingIdx].SequentialCodexId;
        if (_entryCount >= MaxCodexEntries || customSpeciesCode == 0) return 0;

        int slot = _entryCount++;
        ushort codexId = (ushort)(slot + 1);
        _entries[slot] = new CreatureCodexEntry
        {
            SequentialCodexId = codexId,
            SpeciesId = CreatureSpeciesId.None,
            CustomSpeciesCode = customSpeciesCode,
            IsRegistered = true,
            AllowedBecamePaths = allowedBecamePaths == CodexBecamePathMask.None ? CodexBecamePathMask.PossessionLockIn : allowedBecamePaths,
            EmpathyRequirement = MathF.Max(0.1f, empathyThreshold)
        };
        RecordEvent(codexId, CreatureSpeciesId.None, CodexEventKind.AppendedNewSpecies, microTick);
        return codexId;
    }

    public bool TryGetEntry(ushort sequentialCodexId, out CreatureCodexEntry entry)
    {
        int idx = sequentialCodexId - 1;
        if ((uint)idx < (uint)_entryCount && _entries[idx].IsRegistered)
        {
            entry = _entries[idx];
            return true;
        }
        entry = default;
        return false;
    }

    public bool TryGetEntryBySpecies(CreatureSpeciesId speciesId, out CreatureCodexEntry entry)
    {
        int idx = EnsureSpeciesIndex(speciesId);
        if (idx >= 0)
        {
            entry = _entries[idx];
            return true;
        }
        entry = default;
        return false;
    }

    /// <summary>Marks a creature discovered in the Codex without unlocking <c>absorbed</c> or <c>became</c>.</summary>
    public bool RecordDiscovery(CreatureSpeciesId speciesId, ulong microTick)
    {
        int idx = EnsureSpeciesIndex(speciesId);
        return idx >= 0 && MarkDiscoveredAtIndex(idx, microTick);
    }

    /// <summary>Marks a dynamically appended custom species discovered.</summary>
    public bool RecordCustomDiscovery(uint customSpeciesCode, ulong microTick)
    {
        int idx = FindCustomIndex(customSpeciesCode);
        if (idx < 0)
        {
            ushort id = AppendNewSpecies(customSpeciesCode, CodexBecamePathMask.All, 1.0f, microTick);
            if (id == 0) return false;
            idx = id - 1;
        }
        return MarkDiscoveredAtIndex(idx, microTick);
    }

    /// <summary>
    /// Killing a creature unlocks <c>absorbed</c> (absorbing its First-Soul orb) and discovers it if unseen.
    /// </summary>
    public bool RecordKillAbsorbed(CreatureSpeciesId speciesId, ulong microTick)
    {
        int idx = EnsureSpeciesIndex(speciesId);
        if (idx < 0) return false;
        return RecordKillAbsorbedAtIndex(idx, microTick);
    }

    public bool RecordCustomKillAbsorbed(uint customSpeciesCode, ulong microTick)
    {
        int idx = FindCustomIndex(customSpeciesCode);
        if (idx < 0)
        {
            ushort id = AppendNewSpecies(customSpeciesCode, CodexBecamePathMask.All, 1.0f, microTick);
            if (id == 0) return false;
            idx = id - 1;
        }
        return RecordKillAbsorbedAtIndex(idx, microTick);
    }

    /// <summary>
    /// Path (1) for <c>became</c>: completing the creature's lifecycle or spawning offspring.
    /// </summary>
    public bool RecordLifecycleOrOffspring(
        CreatureSpeciesId speciesId,
        float lifecycleProgress01,
        bool spawnedOffspring,
        in CreatureCodexSettings settings,
        ulong microTick)
    {
        int idx = EnsureSpeciesIndex(speciesId);
        if (idx < 0) return false;

        MarkDiscoveredAtIndex(idx, microTick);
        ref CreatureCodexEntry entry = ref _entries[idx];
        entry.LifecycleProgress01 = MathF.Max(entry.LifecycleProgress01, Math.Clamp(lifecycleProgress01, 0.0f, 1.0f));
        if (spawnedOffspring) entry.OffspringCount++;

        bool qualified = spawnedOffspring || entry.LifecycleProgress01 >= settings.LifecycleCompletionThreshold01;
        if (!qualified || (entry.AllowedBecamePaths & CodexBecamePathMask.LifecycleOrOffspring) == 0)
            return false;

        if (!entry.LifecycleOrOffspringEarned)
        {
            entry.LifecycleOrOffspringEarned = true;
            entry.EarnedBecamePaths |= CodexBecamePathMask.LifecycleOrOffspring;
            RecordEvent(entry.SequentialCodexId, entry.SpeciesId, CodexEventKind.BecameConditionEarned, microTick);
        }
        return true;
    }

    /// <summary>
    /// Path (2) for <c>became</c>: locking in a creature/humanoid as primary host via orb possession.
    /// </summary>
    public bool RecordPossessionLockIn(CreatureSpeciesId speciesId, ulong microTick)
    {
        int idx = EnsureSpeciesIndex(speciesId);
        if (idx < 0) return false;

        MarkDiscoveredAtIndex(idx, microTick);
        ref CreatureCodexEntry entry = ref _entries[idx];
        if ((entry.AllowedBecamePaths & CodexBecamePathMask.PossessionLockIn) == 0)
            return false;

        if (!entry.PossessionLockInEarned)
        {
            entry.PossessionLockInEarned = true;
            entry.EarnedBecamePaths |= CodexBecamePathMask.PossessionLockIn;
            RecordEvent(entry.SequentialCodexId, entry.SpeciesId, CodexEventKind.BecameConditionEarned, microTick);
        }
        return true;
    }

    /// <summary>
    /// Path (3) for <c>became</c>: empathizing/befriending (e.g., feeding or patting a creature).
    /// </summary>
    public bool RecordEmpathyInteraction(
        CreatureSpeciesId speciesId,
        float empathyAmount,
        in CreatureCodexSettings settings,
        ulong microTick)
    {
        int idx = EnsureSpeciesIndex(speciesId);
        if (idx < 0) return false;

        MarkDiscoveredAtIndex(idx, microTick);
        ref CreatureCodexEntry entry = ref _entries[idx];
        float delta = empathyAmount > 0.0f ? empathyAmount : settings.DefaultEmpathyIncrement;
        float req = MathF.Max(0.1f, entry.EmpathyRequirement);
        entry.EmpathyProgress01 = Math.Clamp(entry.EmpathyProgress01 + (delta / req), 0.0f, 1.0f);

        if ((entry.AllowedBecamePaths & CodexBecamePathMask.EmpathyBefriend) == 0)
            return false;

        if (entry.EmpathyProgress01 >= 1.0f - 1e-4f && !entry.EmpathyBefriendEarned)
        {
            entry.EmpathyBefriendEarned = true;
            entry.EarnedBecamePaths |= CodexBecamePathMask.EmpathyBefriend;
            RecordEvent(entry.SequentialCodexId, entry.SpeciesId, CodexEventKind.BecameConditionEarned, microTick);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Attempts to press the <c>Redeem</c> button for a specific sequential Codex ID to unlock <c>became</c>.
    /// Requires <c>DiscoveredCount >= CodexRedeemMin</c> (default 30) AND a qualifying <c>became</c> feat.
    /// </summary>
    public bool TryRedeemBecame(ushort sequentialCodexId, in CreatureCodexSettings settings, ulong microTick)
    {
        if (!IsRedeemUnlocked(in settings)) return false;

        int idx = sequentialCodexId - 1;
        if ((uint)idx >= (uint)_entryCount) return false;

        ref CreatureCodexEntry entry = ref _entries[idx];
        if (!entry.CanRedeemNow(isGlobalRedeemUnlocked: true)) return false;

        entry.Became = true;
        entry.BecameTick = microTick;
        _becameCount++;
        RecordEvent(entry.SequentialCodexId, entry.SpeciesId, CodexEventKind.RedeemedBecame, microTick);
        return true;
    }

    /// <summary>
    /// Redeems all eligible Codex entries when the <c>Redeem</c> button is unlocked and invoked.
    /// </summary>
    public int TryRedeemAllEligible(in CreatureCodexSettings settings, ulong microTick)
    {
        if (!IsRedeemUnlocked(in settings)) return 0;

        int redeemed = 0;
        for (int i = 0; i < _entryCount; i++)
        {
            ref CreatureCodexEntry entry = ref _entries[i];
            if (!entry.CanRedeemNow(isGlobalRedeemUnlocked: true)) continue;

            entry.Became = true;
            entry.BecameTick = microTick;
            _becameCount++;
            redeemed++;
            RecordEvent(entry.SequentialCodexId, entry.SpeciesId, CodexEventKind.RedeemedBecame, microTick);
        }
        return redeemed;
    }

    public int CountRedeemEligible(in CreatureCodexSettings settings)
    {
        bool unlocked = IsRedeemUnlocked(in settings);
        int count = 0;
        for (int i = 0; i < _entryCount; i++)
        {
            if (_entries[i].HasAnyEarnedBecameCondition && !_entries[i].Became && (_entries[i].Discovered || unlocked))
            {
                if (unlocked && _entries[i].Discovered) count++;
            }
        }
        return count;
    }

    public void CopySnapshotTo(ref CreatureCodexSnapshot dest, in CreatureCodexSettings settings, ulong microTick)
    {
        bool unlocked = IsRedeemUnlocked(in settings);
        int eligible = 0;
        for (int i = 0; i < _entryCount; i++)
        {
            if (_entries[i].CanRedeemNow(unlocked)) eligible++;
        }

        dest.MicroTick = microTick;
        dest.TotalRegisteredCount = _entryCount;
        dest.DiscoveredCount = _discoveredCount;
        dest.AbsorbedCount = _absorbedCount;
        dest.BecameCount = _becameCount;
        dest.RedeemEligibleCount = eligible;
        dest.CodexRedeemMin = settings.CodexRedeemMin;
        dest.IsRedeemUnlocked = unlocked;
        dest.LastUpdatedCodexId = _lastUpdatedCodexId;
        dest.LastUpdatedSpecies = _lastUpdatedSpecies;
        dest.LastEventKind = _lastEventKind;
        dest.LastEventTick = _lastEventTick;
    }

    public static bool TryGetRule(CreatureSpeciesId speciesId, out CodexSpeciesRule rule)
    {
        for (int i = 0; i < CanonicalRules.Length; i++)
        {
            if (CanonicalRules[i].SpeciesId == speciesId)
            {
                rule = CanonicalRules[i];
                return true;
            }
        }
        rule = default;
        return false;
    }

    private void RegisterRuleInternal(in CodexSpeciesRule rule)
    {
        if (_entryCount >= MaxCodexEntries) return;
        int slot = _entryCount++;
        _entries[slot] = new CreatureCodexEntry
        {
            SequentialCodexId = (ushort)(slot + 1),
            SpeciesId = rule.SpeciesId,
            IsRegistered = true,
            AllowedBecamePaths = rule.AllowedBecamePaths,
            EmpathyRequirement = rule.EmpathyThreshold
        };
        _speciesToIndex[(byte)rule.SpeciesId] = slot;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int EnsureSpeciesIndex(CreatureSpeciesId speciesId)
    {
        if (speciesId == CreatureSpeciesId.None) return -1;
        int idx = _speciesToIndex[(byte)speciesId];
        if (idx >= 0) return idx;
        if (_entryCount >= MaxCodexEntries) return -1;

        int slot = _entryCount++;
        _entries[slot] = new CreatureCodexEntry
        {
            SequentialCodexId = (ushort)(slot + 1),
            SpeciesId = speciesId,
            IsRegistered = true,
            AllowedBecamePaths = CodexBecamePathMask.All,
            EmpathyRequirement = 1.0f
        };
        _speciesToIndex[(byte)speciesId] = slot;
        RecordEvent((ushort)(slot + 1), speciesId, CodexEventKind.AppendedNewSpecies, _lastEventTick);
        return slot;
    }

    private int FindCustomIndex(uint customSpeciesCode)
    {
        if (customSpeciesCode == 0) return -1;
        for (int i = 0; i < _entryCount; i++)
        {
            if (_entries[i].CustomSpeciesCode == customSpeciesCode) return i;
        }
        return -1;
    }

    private bool MarkDiscoveredAtIndex(int idx, ulong microTick)
    {
        ref CreatureCodexEntry entry = ref _entries[idx];
        if (entry.Discovered) return false;
        entry.Discovered = true;
        entry.FirstDiscoveredTick = microTick;
        _discoveredCount++;
        RecordEvent(entry.SequentialCodexId, entry.SpeciesId, CodexEventKind.Discovered, microTick);
        return true;
    }

    private bool RecordKillAbsorbedAtIndex(int idx, ulong microTick)
    {
        MarkDiscoveredAtIndex(idx, microTick);
        ref CreatureCodexEntry entry = ref _entries[idx];
        entry.KillCount++;
        if (entry.Absorbed) return false;
        entry.Absorbed = true;
        entry.AbsorbedTick = microTick;
        _absorbedCount++;
        RecordEvent(entry.SequentialCodexId, entry.SpeciesId, CodexEventKind.AbsorbedByKill, microTick);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RecordEvent(ushort codexId, CreatureSpeciesId speciesId, CodexEventKind kind, ulong microTick)
    {
        _lastUpdatedCodexId = codexId;
        _lastUpdatedSpecies = speciesId;
        _lastEventKind = kind;
        _lastEventTick = microTick;
    }
}
