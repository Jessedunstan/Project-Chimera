using Godot;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: HandleChatCommand sends each chat command to its handler.
/// </summary>
public partial class MainWorld
{
    /// <summary>
    /// Switches the active terrain mesher between DualContourMesher (smooth isosurfaces)
    /// and GreedyVoxelMesher (blocky 1m³), triggering an immediate remesh of all active chunks.
    /// Preserves 60Hz discrete voxel collisions and fluid meshes.
    /// </summary>
    public void SwitchToMesher(bool smooth)
    {
        _initialMesherSmooth = smooth;
        _mesher = smooth
            ? new Chimera.Core.Voxels.DualContouring.DualContourMesher(_stratigraphy)
            : new GreedyVoxelMesher(_stratigraphy);
        RewrapFoveatedMesherAfterSwitch();

        var remeshedChunks = new List<ChunkMeshData>();
        _voxelWorld.MarkAllChunksDirty();
        _voxelWorld.RemeshDirty(_mesher, remeshedChunks, _fogOfWar);

        for (int i = 0; i < remeshedChunks.Count; i++)
        {
            _voxelPresentation.ApplyChunkMesh(remeshedChunks[i]);
        }

        string mesherName = smooth ? "Dual Contouring (Smooth Isosurfaces + QEF Corners)" : "Greedy Voxel Mesher (Blocky 1m³)";
        string colorTag = smooth ? "#00e676" : "#ff9800";
        Color bannerColor = smooth ? new Color(0.3f, 0.9f, 0.6f) : new Color(1.0f, 0.6f, 0.2f);

        _commandChat?.AddLogMessage($"[color={colorTag}]🌐 Geometry Mesher switched to:[/color] {mesherName}. Remeshed {remeshedChunks.Count} chunks.");
        TriggerAlertBanner($"🌐 Mesher: {mesherName} ({remeshedChunks.Count} Chunks)", 3.5f, bannerColor);
        GD.Print($"[MainWorld] Switched active mesher to {(smooth ? "DualContourMesher" : "GreedyVoxelMesher")}. Remeshed {remeshedChunks.Count} chunks.");
    }

    private void HandleChatCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        string cmd = command.Trim();
        string[] parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        string verb = parts[0].ToLowerInvariant();

        if (!cmd.StartsWith('/') && TryHandleVoiceDirective(cmd)) return;
        if (TryHandleEcologyCommand(verb, parts)) return;
        if (TryHandleEvolutionCommand(verb, parts)) return;
        if (TryHandleHistoryCommand(verb, parts)) return;
        if (TryHandleDialogueCommand(verb, parts)) return;
        if (TryHandleTeleportCommand(verb, parts)) return;
        if (TryHandleWorldCommand(verb, parts)) return;
        if (TryHandlePhysicsCommand(verb, parts)) return;
        if (TryHandleRenderingCommand(verb, parts)) return;
        if (TryHandleColonyCommand(verb, parts)) return;
        if (TryHandleCreatureCommand(verb, parts)) return;
        if (TryHandleItemCommand(verb, parts)) return;
        if (TryHandleSiegeCommand(verb, parts)) return;
        if (TryHandleFoveaCommand(verb, parts)) return;
        if (TryHandleMachineCommand(verb, parts)) return;
        if (TryHandleAudioCommand(verb, parts)) return;
        if (TryHandleDebugCommand(verb, parts)) return;
        if (TryHandleFaithCommand(verb, parts)) return;
        if (TryHandleCombatCommand(verb, parts)) return;
        if (TryHandleFateCommand(verb, parts)) return;
        if (TryHandleCompanionCommand(verb, parts)) return;
        if (TryHandleGrappleCommand(verb, parts)) return;
        if (TryHandleCastleCommand(verb, parts)) return;
        if (TryHandleCrabCommand(verb, parts)) return;
        if (TryHandlePossessionCommand(verb, parts)) return;
        if (TryHandleSkyIslandCommand(verb, parts)) return;
        if (TryHandleOceanCommand(verb, parts)) return;
        if (TryAnswerUnknownVoiceLine(cmd)) return;

        _commandChat?.AddLogMessage($"[color=#888888]Command '{verb}' dispatched. Type /help for directory.[/color]");
    }
}
