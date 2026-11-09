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

    public static bool TryLoadSession(ulong worldSeed, out PlayerSessionState state)
    {
        string path = GetSavePath(worldSeed);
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
