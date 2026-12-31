using Godot;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for chunk streaming, waypoint beacons, the Detonate bridge and the chunk mesh handoff.
/// </summary>
public partial class MainWorld
{
    private readonly object _detonateObserverLock = new();
    private System.Numerics.Vector3 _detonateObserverPos;
    private bool _hasDetonateObserverPos;
    private readonly List<ChunkMeshData> _meshHandoffBatch = new(64);

    /// <summary>Moves the chunk streaming center to the hero, the possessed creature or the Commander target.</summary>
    private void UpdateStreamingCenter()
    {
        // 0. Dynamic Minecraft-Scale Chunk Streaming around Hero/Camera position (thread-safe handoff to 60Hz worker)
        if (_cameraController != null && !_isPaused)
        {
            Vector3 centerPos;
            if (_cameraController.Mode == CameraMode.CommanderOrbit)
            {
                // In Commander Orbit, center streaming directly on CommanderTarget on the ground to prevent voids
                centerPos = _cameraController.CommanderTarget;
            }
            else if (!TryGetPossessionStreamingAnchor(out centerPos) && !TryGetSimBotObserverStreamingAnchor(out centerPos))
            {
                centerPos = _cameraController.HeroPosition;
            }
            lock (_detonateObserverLock)
            {
                _detonateObserverPos = new System.Numerics.Vector3(centerPos.X, centerPos.Y, centerPos.Z);
                _hasDetonateObserverPos = true;
            }
            _streamingCenterChunkX = (int)MathF.Floor(centerPos.X / 16.0f);
            _streamingCenterChunkY = (int)MathF.Floor(centerPos.Y / 16.0f);
            _streamingCenterChunkZ = (int)MathF.Floor(centerPos.Z / 16.0f);
            _voxelPresentation?.SetStreamingCenter(new ChunkCoord(_streamingCenterChunkX, _streamingCenterChunkY, _streamingCenterChunkZ));
            var activeCamPos = GetViewport()?.GetCamera3D()?.GlobalPosition ?? centerPos;
            _horizonSkirtRenderer?.UpdateCenter(activeCamPos);
        }
    }

    /// <summary>Updates the floating in-world waypoint beacons.</summary>
    private void UpdateWaypointBeacons(double delta)
    {
        // Floating In-World 3D Waypoint Beacons Update
        if (_cameraController != null && _beaconManager != null)
        {
            _beaconManager.UpdateBeacons(_cameraController.HeroPosition, (float)delta);
        }
    }

    /// <summary>Syncs the Detonate presenter and plays the first fluid splash event.</summary>
    private void ProcessDetonateSync()
    {
        // Sync Hybrid Detonate x Teardown Presenter + CoW Damaged Terrain Bricks (read-only Model-View bridge)
        _detonatePresenter?.SyncFromEngine(_detonateEngine);
        _detonatePresenter?.SyncDamagedTerrainBricks(_microBrickPool);
        Span<FluidSplashEvent> splashEvents = stackalloc FluidSplashEvent[8];
        int splashCount = _detonateEngine.DrainFluidSplashEvents(splashEvents);
        if (splashCount > 0)
        {
            TriggerFluidSplash(splashEvents[0].Position, splashEvents[0].IsMagma);
        }
    }

    /// <summary>Unloads retired chunk meshes and applies the remeshed chunks from the worker thread.</summary>
    private void ProcessChunkMeshHandoff()
    {
        while (_retiredChunkMeshes.TryDequeue(out var unloadCoord))
        {
            _voxelPresentation.UnloadChunkMesh(unloadCoord);
            OnFoveaChunkUnloaded(unloadCoord);
            int colX = (unloadCoord.X * VoxelChunk.SizeX) + 8;
            int colZ = (unloadCoord.Z * VoxelChunk.SizeZ) + 8;
            if (_stratigraphy != null && unloadCoord.Y == (_stratigraphy.GetSurfaceElevation(colX, colZ) >> 4))
            {
                _microVoxelForestPresenter?.QueueChunkUnload(unloadCoord.X, unloadCoord.Z);
            }
        }

        // Lossless Chunk Mesh Handoff: Drain all remeshed chunk meshes from the 60Hz worker thread.
        // Guarantees zero dropped chunks, zero missing terrain holes, and immediate appearance of placed blocks!
        _meshHandoffBatch.Clear();
        while (_completedChunkMeshes.TryDequeue(out var meshData))
        {
            _meshHandoffBatch.Add(meshData);
            TrackFoveaChunkMesh(meshData);
        }
        if (_meshHandoffBatch.Count > 0)
        {
            if (_meshHandoffBatch.Count <= 8)
            {
                // Immediate GPU update for interactive player block placement & mining
                for (int i = 0; i < _meshHandoffBatch.Count; i++)
                {
                    _voxelPresentation.ApplyChunkMesh(_meshHandoffBatch[i]);
                }
            }
            else
            {
                for (int i = 0; i < _meshHandoffBatch.Count; i++)
                {
                    _voxelPresentation.EnqueueMeshUpload(_meshHandoffBatch[i]);
                }
                _voxelPresentation.ProcessQueuedMeshUploads();
            }
            _meshHandoffBatch.Clear();
        }
    }
}
