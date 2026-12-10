using System.Collections.Concurrent;
using Chimera.Core.Macro.Hydrology;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The sluice gate and the flume hydraulics step on the main thread, but the flume water and blade are voxels, and the
/// simulation worker is the only voxel writer. The main thread sends a copy of the flume state; the worker writes it.
/// </summary>
public partial class MainWorld
{
    private readonly record struct FlumeVoxelRequest(TorricelliFlumeEngineState State, FlumeChuteSegmentState[] Segments,
        int DamX, int SurfaceY, int DamZ, int FarmX, int FarmZ);

    // Main thread -> simulation worker. A request is made only when the blade moves (a player action), so its copy is rare.
    private readonly ConcurrentQueue<FlumeVoxelRequest> _pendingFlumeVoxelRequests = new();

    /// <summary>Main thread: asks the worker to write the flume voxels for the current flume state.</summary>
    private void RequestFlumeVoxelUpdate(int damX, int surfaceY, int damZ, int farmX, int farmZ) =>
        _pendingFlumeVoxelRequests.Enqueue(new FlumeVoxelRequest(_flumeEngineState, (FlumeChuteSegmentState[])_flumeSegments.Clone(),
            damX, surfaceY, damZ, farmX, farmZ));

    /// <summary>Simulation worker: writes the flume voxels of each waiting request, in order.</summary>
    private void ServiceFlumeVoxelRequestsOnWorker()
    {
        while (_pendingFlumeVoxelRequests.TryDequeue(out var r))
        {
            TorricelliFlumeEngineState state = r.State; // a local: a record property cannot be passed by reference
            TorricelliSluiceFlumeEngine.ApplyFlumeVoxelUpdates(in state, r.Segments, _voxelWorld, r.DamX, r.SurfaceY, r.DamZ, r.FarmX, r.FarmZ);
            RequestRemesh(RemeshWriter.Flume);
        }
    }
}
