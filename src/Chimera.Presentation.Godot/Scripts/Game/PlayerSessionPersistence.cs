using System;
using Godot;
using Chimera.Core.Macro.Items;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.Game;

/// <summary>
/// Manages player session persistence to disk (user://player_session_{seed}.json).
/// Guarantees that when the player quits and loads back in, they resume at the exact coordinates,
/// camera orientation, and hotbar state where they left off, with the backpack items and their state (the text format is
/// <see cref="PlayerSessionFile"/>; the auto-save backups are copies of this file).
/// </summary>
public static class PlayerSessionPersistence
{
    private static string GetSavePath(ulong worldSeed) => $"user://player_session_{worldSeed:X16}.json";
    private static string GetBackupPath(ulong worldSeed, int slot) => $"user://player_session_{worldSeed:X16}.backup{slot}.json";

    public static bool TryLoadSession(ulong worldSeed, out PlayerSessionState state) => TryLoadFrom(GetSavePath(worldSeed), worldSeed, out state);

    /// <summary>Reads one auto-save backup (a copy of an earlier session save). False when the slot has no backup.</summary>
    public static bool TryLoadBackup(ulong worldSeed, int slot, out PlayerSessionState state) => TryLoadFrom(GetBackupPath(worldSeed, slot), worldSeed, out state);

    /// <summary>Copies the current session save into a backup slot. The oldest backup in that slot is replaced.</summary>
    public static void CopySessionToBackup(ulong worldSeed, int slot)
    {
        string from = ProjectSettings.GlobalizePath(GetSavePath(worldSeed));
        string to = ProjectSettings.GlobalizePath(GetBackupPath(worldSeed, slot));
        if (!System.IO.File.Exists(from)) return;
        System.IO.File.Copy(from, to, overwrite: true);
        GD.Print($"[Chimera.Save] Auto-save backup {slot}: {to}.");
    }

    /// <summary>The last write time of the session save (UTC ticks), or 0 when there is no save. For the self-test.</summary>
    public static long SessionWriteTimeTicks(ulong worldSeed)
    {
        string path = ProjectSettings.GlobalizePath(GetSavePath(worldSeed));
        return System.IO.File.Exists(path) ? System.IO.File.GetLastWriteTimeUtc(path).Ticks : 0L;
    }

    private static bool TryLoadFrom(string path, ulong worldSeed, out PlayerSessionState state)
    {
        if (!global::Godot.FileAccess.FileExists(path))
        {
            state = default;
            return false;
        }

        using var file = global::Godot.FileAccess.Open(path, global::Godot.FileAccess.ModeFlags.Read);
        if (file == null)
        {
            state = default;
            return false;
        }

        try
        {
            if (!PlayerSessionFile.TryRead(file.GetAsText(), worldSeed, out state)) return false;
            GD.Print($"[Chimera.Save] Successfully loaded player session for seed 0x{worldSeed:X16} at ({state.PositionX:F1}, {state.PositionY:F1}, {state.PositionZ:F1}){(state.HeroBackpackJson == null ? " (no backpack in this save: the Hero keeps the start kit)" : "")}.");
            return true;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Chimera.Save] Failed to parse player session file: {ex.Message}");
            state = default;
            return false;
        }
    }

    /// <summary>Writes the session and the backpack (<see cref="PlayerSessionFile"/>, version 2). <paramref name="backpack"/> is a main-thread copy.</summary>
    public static void SaveSession(in PlayerSessionState state, SimItemContainer? backpack)
    {
        string path = GetSavePath(state.WorldSeed);
        using var file = global::Godot.FileAccess.Open(path, global::Godot.FileAccess.ModeFlags.Write);
        if (file == null)
        {
            GD.PushWarning($"[Chimera.Save] Failed to open {path} for saving.");
            return;
        }

        file.StoreString(PlayerSessionFile.Write(in state, backpack));
        GD.Print($"[Chimera.Save] Saved player session to {path} at ({state.PositionX:F1}, {state.PositionY:F1}, {state.PositionZ:F1}) with {backpack?.ItemCount ?? 0} backpack items.");
    }
}
