using System;
using System.Collections.Generic;
using Chimera.Core.Voxels;

namespace Chimera.Core.Presentation.Foveation;

/// <summary>
/// Runs the budgeted <see cref="ObserverDetailScorer.SelectBatch"/> over the loaded chunks, keeps the last level of each chunk
/// (for hysteresis), assigns the new levels to the <see cref="FoveatedDetailMesher"/> and returns the chunks that must get a
/// new mesh. At most <see cref="FoveationSettings.MaxRemeshPerSelect"/> chunks change in one call, the best-scored first.
/// It writes no voxels: the caller marks the returned chunks dirty. Zero allocation after the chunk set is known.
/// </summary>
public sealed class FoveatedChunkSelector
{
    private readonly DetailTarget[] _targets;
    private readonly byte[] _levels;
    private readonly int[] _order;
    private readonly ulong[] _scratch;
    private readonly Dictionary<ChunkCoord, byte> _lastLevels = new();

    public FoveatedChunkSelector(int capacity)
    {
        Capacity = Math.Max(1, capacity);
        _targets = new DetailTarget[Capacity];
        _levels = new byte[Capacity];
        _order = new int[Capacity];
        _scratch = new ulong[Capacity];
    }

    /// <summary>The largest number of chunks in one selection. Chunks after it are not scored.</summary>
    public int Capacity { get; }

    /// <summary>Number of chunks at each level (index 0 to 2) in the last selection.</summary>
    public readonly int[] LevelCounts = new int[ObserverDetailScorer.CoarsestLevel + 1];

    /// <summary>
    /// Scores <paramref name="chunks"/>, assigns the changed levels to <paramref name="mesher"/> and writes the changed chunks
    /// to <paramref name="changed"/>. Returns the number of changed chunks.
    /// </summary>
    public int Select(in ObserverView view, bool settled, in FoveationSettings settings, ReadOnlySpan<ChunkCoord> chunks,
        FoveatedDetailMesher mesher, Span<ChunkCoord> changed)
    {
        ArgumentNullException.ThrowIfNull(mesher);

        int count = Math.Min(chunks.Length, Capacity);
        for (int i = 0; i < count; i++)
        {
            _targets[i] = FoveatedDetailMesher.ChunkTarget(chunks[i]);
            _levels[i] = _lastLevels.TryGetValue(chunks[i], out byte last) ? last : ObserverDetailScorer.NoLastLevel;
        }

        ObserverDetailScorer.SelectBatch(in view, settled, in settings,
            _targets.AsSpan(0, count), _levels.AsSpan(0, count), _order.AsSpan(0, count), _scratch.AsSpan(0, count));

        Array.Clear(LevelCounts);
        int maxChanged = Math.Min(Math.Max(0, settings.MaxRemeshPerSelect), changed.Length);
        int changedCount = 0;
        for (int k = 0; k < count; k++)
        {
            int index = _order[k];
            ChunkCoord coord = chunks[index];
            byte level = _levels[index];
            bool known = _lastLevels.TryGetValue(coord, out byte last);
            if (!known || last != level)
            {
                if (changedCount >= maxChanged)
                {
                    // Over the remesh limit: the chunk keeps its mesh and its last level, and gets a turn in a later call.
                    if (known)
                    {
                        LevelCounts[last]++;
                    }

                    continue;
                }

                _lastLevels[coord] = level;
                mesher.SetAssignedLevel(coord, level);
                changed[changedCount++] = coord;
            }

            LevelCounts[level]++;
        }

        return changedCount;
    }
}
