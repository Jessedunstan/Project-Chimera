using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Psychology;

/// <summary>
/// Unmanaged 16-byte Colony Wisdom & Folklore Entry.
/// Represents a distilled cultural memory / survival invariant derived from historical trauma.
/// Zero steady-state heap allocations (Pack = 4, Size = 16).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 16)]
public struct ColonyWisdomEntry
{
    // Categorical Hazard & Invariant
    public ushort HazardArchetypeId;  // 0: CaveIn, 1: Magma, 2: RottenSpores, 3: Ambush, 4: SinkingMud
    public ushort InvariantActionId;  // 0: AvoidTile, 1: EquipShield, 2: IgniteTorch, 3: ChannelWater
    
    // Spatial & Emotional Weight
    public int PackedVoxelCoord;      // Encoded (X, Y, Z) coordinate where trauma occurred
    public ushort EmotionalValence;   // Initial trauma / triumph shock (0..65535)
    public ushort CurrentSalience;     // Current vividness after Ebbinghaus decay (0..65535)

    // Chronology & Lineage
    public ushort ScribeGeneration;   // In-game generation index when inscribed
    public ushort TransmissionCount;  // Number of times shared in taverns / written on slabs
}

/// <summary>
/// Unmanaged, zero-allocation Colony Wisdom & Folklore Ledger.
/// Employs a pre-allocated 1,024-entry buffer with Hermann Ebbinghaus forgetting curves
/// and oral tavern transmission. Memory footprint never exceeds 16KB per colony.
/// </summary>
public sealed class ColonyWisdomLedger
{
    public const int MaxEntries = 1024;
    private readonly ColonyWisdomEntry[] _entries = new ColonyWisdomEntry[MaxEntries];
    public int ActiveCount { get; private set; }

    public ReadOnlySpan<ColonyWisdomEntry> Entries => _entries.AsSpan(0, ActiveCount);

    /// <summary>
    /// Records a new trauma event or reinforces an existing incident at the same coordinate.
    /// </summary>
    public bool TryRecordTrauma(
        ushort hazardArchetypeId,
        ushort invariantActionId,
        int packedVoxelCoord,
        ushort emotionalValence,
        ushort scribeGeneration)
    {
        // 1. Check if identical coordinate already tracked
        for (int i = 0; i < ActiveCount; i++)
        {
            if (_entries[i].PackedVoxelCoord == packedVoxelCoord && _entries[i].HazardArchetypeId == hazardArchetypeId)
            {
                // Reinforce existing entry
                _entries[i].EmotionalValence = Math.Max(_entries[i].EmotionalValence, emotionalValence);
                _entries[i].CurrentSalience = Math.Min((ushort)65535, (ushort)(_entries[i].CurrentSalience + emotionalValence / 2));
                _entries[i].TransmissionCount++;
                return true;
            }
        }

        // 2. If room available, add to active list
        if (ActiveCount < MaxEntries)
        {
            _entries[ActiveCount] = new ColonyWisdomEntry
            {
                HazardArchetypeId = hazardArchetypeId,
                InvariantActionId = invariantActionId,
                PackedVoxelCoord = packedVoxelCoord,
                EmotionalValence = emotionalValence,
                CurrentSalience = emotionalValence,
                ScribeGeneration = scribeGeneration,
                TransmissionCount = 0
            };
            ActiveCount++;
            return true;
        }

        // 3. Ring buffer eviction: overwrite the entry with lowest salience
        int lowestIndex = 0;
        ushort lowestSalience = _entries[0].CurrentSalience;
        for (int i = 1; i < ActiveCount; i++)
        {
            if (_entries[i].CurrentSalience < lowestSalience)
            {
                lowestSalience = _entries[i].CurrentSalience;
                lowestIndex = i;
            }
        }

        _entries[lowestIndex] = new ColonyWisdomEntry
        {
            HazardArchetypeId = hazardArchetypeId,
            InvariantActionId = invariantActionId,
            PackedVoxelCoord = packedVoxelCoord,
            EmotionalValence = emotionalValence,
            CurrentSalience = emotionalValence,
            ScribeGeneration = scribeGeneration,
            TransmissionCount = 0
        };
        return true;
    }

    /// <summary>
    /// Evaluates Hermann Ebbinghaus memory decay across discrete simulation ticks or seasonal intervals.
    /// Memories with frequent tavern oral transmissions decay far slower.
    /// </summary>
    public void StepEbbinghausDecay(float decayFraction = 0.05f, float culturalReinforcement = 0.35f)
    {
        for (int i = 0; i < ActiveCount; i++)
        {
            float retentionFactor = 1.0f + (culturalReinforcement * _entries[i].TransmissionCount);
            float effectiveDecay = decayFraction / retentionFactor;

            ushort reduction = (ushort)MathF.Max(1.0f, _entries[i].CurrentSalience * effectiveDecay);
            if (_entries[i].CurrentSalience > reduction)
            {
                _entries[i].CurrentSalience -= reduction;
            }
            else
            {
                _entries[i].CurrentSalience = 0;
            }
        }
    }

    /// <summary>
    /// Oral transmission: Dwarfs drinking ale in a tavern share tales of past disasters,
    /// boosting salience by +30% and incrementing transmission count.
    /// </summary>
    public bool ShareStoryInTavern(int index)
    {
        if (index < 0 || index >= ActiveCount) return false;

        ref var entry = ref _entries[index];
        entry.TransmissionCount = (ushort)Math.Min(65535, entry.TransmissionCount + 1);
        int boost = (int)(entry.CurrentSalience * 0.30f) + 1000;
        entry.CurrentSalience = (ushort)Math.Clamp(entry.CurrentSalience + boost, 0, 65535);
        return true;
    }

    /// <summary>
    /// Prunes forgotten memories whose salience has fallen below the threshold.
    /// Uses 0-allocation swap-with-back.
    /// </summary>
    public void PruneExtinctLore(ushort cutoffSalience = 100)
    {
        for (int i = ActiveCount - 1; i >= 0; i--)
        {
            if (_entries[i].CurrentSalience < cutoffSalience)
            {
                _entries[i] = _entries[ActiveCount - 1];
                ActiveCount--;
            }
        }
    }

    /// <summary>
    /// Returns dynamic tile traversal penalty for A* pathfinding based on remembered trauma.
    /// </summary>
    public float GetTileAvoidancePenalty(int packedCoord)
    {
        for (int i = 0; i < ActiveCount; i++)
        {
            if (_entries[i].PackedVoxelCoord == packedCoord)
            {
                return (_entries[i].CurrentSalience / 65535.0f) * 4.0f; // Up to +4.0 step penalty
            }
        }
        return 0.0f;
    }
}
