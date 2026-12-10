using System;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// A copy of a <see cref="SimItemContainer"/> that its owner thread publishes and another thread reads.
/// The reader never sees a half-changed container. A short lock guards the copy; no allocation after construction.
/// </summary>
public sealed class PublishedContainerCopy
{
    private readonly object _gate = new();
    private readonly SimItemContainer _copy;
    private int _version; // changes only when the published content changes

    public PublishedContainerCopy(SimItemContainer source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _copy = new SimItemContainer(source.ContainerId, source.Name, source.Capacity, source.MaxWeightCapacityKg,
            source.VoxelX, source.VoxelY, source.VoxelZ);
        _copy.CopyFrom(source);
    }

    /// <summary>Owner thread: publishes the current state of <paramref name="source"/>.</summary>
    public void Publish(SimItemContainer source)
    {
        lock (_gate)
        {
            if (_copy.ContentEquals(source)) return;
            _copy.CopyFrom(source);
            _version++;
        }
    }

    /// <summary>Reader thread: copies the last published state into <paramref name="view"/> (same capacity).</summary>
    public void CopyTo(SimItemContainer view)
    {
        lock (_gate) view.CopyFrom(_copy);
    }

    /// <summary>
    /// Reader thread: copies the last published state into <paramref name="view"/> if it changed since
    /// <paramref name="seenVersion"/>. True if the view changed (for example: redraw the menu).
    /// </summary>
    public bool CopyToIfChanged(SimItemContainer view, ref int seenVersion)
    {
        lock (_gate)
        {
            if (seenVersion == _version) return false;
            view.CopyFrom(_copy);
            seenVersion = _version;
            return true;
        }
    }

    /// <summary>Reader thread: a new view with the same identity, filled with the last published state.</summary>
    public SimItemContainer CreateView()
    {
        lock (_gate)
        {
            var view = new SimItemContainer(_copy.ContainerId, _copy.Name, _copy.Capacity, _copy.MaxWeightCapacityKg,
                _copy.VoxelX, _copy.VoxelY, _copy.VoxelZ);
            view.CopyFrom(_copy);
            return view;
        }
    }
}
