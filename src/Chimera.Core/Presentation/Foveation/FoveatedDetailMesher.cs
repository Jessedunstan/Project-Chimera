using System;
using System.Collections.Frozen;
using System.Threading;
using Chimera.Core.Common;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;

namespace Chimera.Core.Presentation.Foveation;

/// <summary>
/// An <see cref="IVoxelMesher"/> that sets the QEF collapse of a <see cref="DualContourMesher"/> for each chunk from the
/// observer gaze (<see cref="ObserverDetailScorer"/>). Level 0 gives the mesh of the inner mesher without change.
/// Level 1 multiplies the collapse residual threshold. Level 2 also turns on the Level-2 4x4x4 collapse.
/// A level that the caller publishes (<see cref="PublishAssignedLevels"/>, from a budgeted batch) wins over the own score of a chunk.
/// When <see cref="FoveationSettings.Enabled"/> is false, or no observer is published, the output is the inner mesh.
/// It reads the voxels only; it never writes them.
/// </summary>
public sealed class FoveatedDetailMesher : IVoxelMesher
{
    private readonly object _observerLock = new();
    private ObserverView _view;
    private bool _settled = true;
    private bool _hasObserver;
    private FoveationSettings _settings;
    private volatile FrozenDictionary<ChunkCoord, byte>? _assignedLevels;
    private const int MeshedLevelCapacity = 4096; // buffer capacity: the scan bound of the chunk selection
    private readonly System.Collections.Generic.Dictionary<ChunkCoord, byte> _meshedLevels = new(MeshedLevelCapacity);

    public FoveatedDetailMesher(DualContourMesher inner, in FoveationSettings settings)
    {
        Inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _settings = settings;
    }

    /// <summary>The wrapped mesher.</summary>
    public DualContourMesher Inner { get; }

    /// <summary>Number of chunks meshed at each level (index 0 to 2) since the start. Atomic increments: safe when two threads mesh.</summary>
    public readonly int[] LevelCounts = new int[ObserverDetailScorer.CoarsestLevel + 1];

    /// <summary>Level of the last chunk meshed with the observer active, or <see cref="ObserverDetailScorer.NoLastLevel"/>.</summary>
    public byte LastLevel { get; private set; } = ObserverDetailScorer.NoLastLevel;

    /// <summary>The current settings. Safe to call from any thread.</summary>
    public FoveationSettings Settings
    {
        get { lock (_observerLock) return _settings; }
        set { lock (_observerLock) _settings = value; }
    }

    /// <summary>Publishes the observer that the next meshes use. Safe to call from any thread.</summary>
    public void PublishObserver(in ObserverView view, bool settled)
    {
        lock (_observerLock)
        {
            _view = view;
            _settled = settled;
            _hasObserver = true;
        }
    }

    /// <summary>
    /// Publishes the chunk levels of a budgeted selection (<see cref="FoveatedChunkSelector"/>). The next mesh of a chunk in
    /// the table uses its level in place of its own score. The table is immutable: the selection thread builds a new table
    /// and swaps the reference, and the meshing thread reads the reference once for each chunk. Null removes all levels.
    /// </summary>
    public void PublishAssignedLevels(FrozenDictionary<ChunkCoord, byte>? levels)
    {
        _assignedLevels = levels;
    }

    /// <summary>
    /// The level of the last mesh of a chunk. A chunk with no record has the full mesh (level 0): the inner mesher made it,
    /// or this mesher made it while it was off. Safe to call from any thread.
    /// </summary>
    public byte MeshedLevel(ChunkCoord coord)
    {
        lock (_observerLock)
        {
            return _meshedLevels.TryGetValue(coord, out byte level) ? level : (byte)0;
        }
    }

    /// <summary>Removes the record of a chunk (for example when it unloads). Safe to call from any thread.</summary>
    public void ForgetChunk(ChunkCoord coord)
    {
        lock (_observerLock)
        {
            _meshedLevels.Remove(coord);
        }
    }

    public void GenerateMesh(VoxelChunk chunk, ChunkMeshData outputMesh, IVoxelVolume? volume = null)
    {
        ArgumentNullException.ThrowIfNull(chunk);

        ObserverView view;
        bool settled;
        bool active;
        FoveationSettings settings;
        byte assigned;
        lock (_observerLock)
        {
            view = _view;
            settled = _settled;
            active = _hasObserver && _settings.Enabled;
            settings = _settings;
        }

        FrozenDictionary<ChunkCoord, byte>? table = _assignedLevels;
        assigned = table != null && table.TryGetValue(chunk.Coord, out byte a) ? a : ObserverDetailScorer.NoLastLevel;

        if (!active)
        {
            lock (_observerLock)
            {
                _meshedLevels.Remove(chunk.Coord); // the full mesh: level 0
            }

            Inner.GenerateMesh(chunk, outputMesh, volume);
            return;
        }

        DetailTarget target = ChunkTarget(chunk.Coord);
        byte level = assigned <= ObserverDetailScorer.CoarsestLevel
            ? assigned
            : ObserverDetailScorer.Score(in view, settled, in target, ObserverDetailScorer.NoLastLevel, in settings).Level;
        LastLevel = level;
        lock (_observerLock)
        {
            if (level == 0) _meshedLevels.Remove(chunk.Coord);
            else _meshedLevels[chunk.Coord] = level;
        }

        Interlocked.Increment(ref LevelCounts[Math.Min(level, ObserverDetailScorer.CoarsestLevel)]);

        if (level == 0)
        {
            Inner.GenerateMesh(chunk, outputMesh, volume);
            return;
        }

        float threshold = Inner.AdaptiveCollapseResidualThreshold;
        bool adaptive = Inner.EnableAdaptiveOctreeCollapse;
        bool level2 = Inner.EnableDistantLevel2OctreeCollapse;
        try
        {
            Inner.EnableAdaptiveOctreeCollapse = true;
            Inner.AdaptiveCollapseResidualThreshold = threshold * MathF.Max(1f, settings.CoarseResidualScale);
            Inner.EnableDistantLevel2OctreeCollapse = level2 || level >= ObserverDetailScorer.CoarsestLevel;
            Inner.GenerateMesh(chunk, outputMesh, volume);
        }
        finally
        {
            Inner.AdaptiveCollapseResidualThreshold = threshold;
            Inner.EnableAdaptiveOctreeCollapse = adaptive;
            Inner.EnableDistantLevel2OctreeCollapse = level2;
        }
    }

    /// <summary>The bounding sphere of a chunk in world metres.</summary>
    public static DetailTarget ChunkTarget(ChunkCoord coord)
    {
        const float half = VoxelChunk.SizeX * 0.5f;
        return new DetailTarget
        {
            Centre = new System.Numerics.Vector3(
                ((coord.X * VoxelChunk.SizeX) + half) * SimulationConstants.VoxelSizeMeters,
                ((coord.Y * VoxelChunk.SizeY) + half) * SimulationConstants.VoxelSizeMeters,
                ((coord.Z * VoxelChunk.SizeZ) + half) * SimulationConstants.VoxelSizeMeters),
            Radius = half * SimulationConstants.VoxelSizeMeters * 1.7320508f, // half of the cube diagonal: half * sqrt(3)
            VoxelSize = SimulationConstants.VoxelSizeMeters,
        };
    }
}
