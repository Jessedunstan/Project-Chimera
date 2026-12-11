using System;
using Godot;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.Game;

/// <summary>
/// Manages player session persistence to disk (user://player_session_{seed}.json).
/// Guarantees that when the player quits and loads back in, they resume at the exact coordinates,
/// camera orientation, and hotbar state where they left off.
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
            string json = file.GetAsText();
            var dict = Json.ParseString(json).AsGodotDictionary();
            if (dict == null)
            {
                state = default;
                return false;
            }

            string seedStr = dict["WorldSeed"].AsString();
            ulong savedSeed = ulong.TryParse(seedStr, out var parsedSeed) ? parsedSeed : (ulong)dict["WorldSeed"].AsInt64();
            if (savedSeed != worldSeed)
            {
                state = default;
                return false;
            }

            float px = (float)dict["PositionX"].AsDouble();
            float py = (float)dict["PositionY"].AsDouble();
            float pz = (float)dict["PositionZ"].AsDouble();
            float yaw = (float)dict["YawRadians"].AsDouble();
            float pitch = (float)dict["PitchRadians"].AsDouble();
            int slot = dict.ContainsKey("ActiveHotbarSlot") ? (int)dict["ActiveHotbarSlot"].AsInt64() : 1;
            long time = dict.ContainsKey("SavedUnixSeconds") ? dict["SavedUnixSeconds"].AsInt64() : 0;

            state = new PlayerSessionState(worldSeed, px, py, pz, yaw, pitch, slot, time);
            GD.Print($"[Chimera.Save] Successfully loaded player session for seed 0x{worldSeed:X16} at ({px:F1}, {py:F1}, {pz:F1}).");
            return true;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Chimera.Save] Failed to parse player session file: {ex.Message}");
            state = default;
            return false;
        }
    }

    public static void SaveSession(in PlayerSessionState state)
    {
        string path = GetSavePath(state.WorldSeed);
        using var file = global::Godot.FileAccess.Open(path, global::Godot.FileAccess.ModeFlags.Write);
        if (file == null)
        {
            GD.PushWarning($"[Chimera.Save] Failed to open {path} for saving.");
            return;
        }

        var dict = new global::Godot.Collections.Dictionary
        {
            { "WorldSeed", state.WorldSeed.ToString() },
            { "PositionX", state.PositionX },
            { "PositionY", state.PositionY },
            { "PositionZ", state.PositionZ },
            { "YawRadians", state.YawRadians },
            { "PitchRadians", state.PitchRadians },
            { "ActiveHotbarSlot", state.ActiveHotbarSlot },
            { "SavedUnixSeconds", DateTimeOffset.UtcNow.ToUnixTimeSeconds() }
        };

        string json = Json.Stringify(dict, "\t");
        file.StoreString(json);
        GD.Print($"[Chimera.Save] Saved player session to {path} at ({state.PositionX:F1}, {state.PositionY:F1}, {state.PositionZ:F1}).");
    }
}
