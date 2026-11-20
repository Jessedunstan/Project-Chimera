using System;
using Godot;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.Game;

/// <summary>
/// Static session and game lifecycle coordinator.
/// Holds the active <see cref="WorldConfig"/> set by the Main Menu and orchestrates transitions.
/// </summary>
public static class GameManager
{
    /// <summary>Active world configuration (seed, render distance, world parameters).</summary>
    public static WorldConfig ActiveConfig { get; set; } = WorldConfig.Default;

    /// <summary>Whether the player started in Creative Mode (instant mining, unlimited inventory, free exploration).</summary>
    public static bool IsCreativeMode { get; set; } = false;

    /// <summary>Initial camera mode when entering the world (default HeroFirstPerson for direct Minecraft-style walking).</summary>
    public static CameraMode InitialCameraMode { get; set; } = CameraMode.HeroFirstPerson;

    /// <summary>Active proving ground or lab scenario ID.</summary>
    public static string ActiveScenario { get; set; } = "";

    /// <summary>
    /// Launches an authentic, infinite-seed procedural Design Lab proving ground.
    /// Eliminates all synthetic bounding box rooms.
    /// </summary>
    public static void LaunchScenario(SceneTree tree, string scenarioId, ulong seed = 1337UL, bool creativeMode = false, CameraMode cameraMode = CameraMode.HeroFirstPerson)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ActiveScenario = scenarioId;
        ActiveConfig = new WorldConfig(seed, renderDistanceChunks: 6);
        IsCreativeMode = creativeMode;
        InitialCameraMode = cameraMode;
        tree.ChangeSceneToFile("res://Scenes/InfiniteSeedLabWorld.tscn");
    }

    /// <summary>
    /// Launches the 3D voxel sandbox with the specified configuration and game mode.
    /// </summary>
    public static void LaunchWorld(SceneTree tree, WorldConfig config, bool creativeMode = false, CameraMode cameraMode = CameraMode.HeroFirstPerson)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ActiveConfig = config;
        IsCreativeMode = creativeMode;
        InitialCameraMode = cameraMode;
        tree.ChangeSceneToFile("res://Scenes/World.tscn");
    }

    /// <summary>
    /// Returns to the main menu, ensuring mouse cursor is visible and scene tree is unpaused.
    /// </summary>
    public static void ReturnToMainMenu(SceneTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        tree.Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        DisplayServer.WindowSetSize(new Vector2I(460, 560));
        tree.ChangeSceneToFile("res://Scenes/MainMenu.tscn");
    }
}
