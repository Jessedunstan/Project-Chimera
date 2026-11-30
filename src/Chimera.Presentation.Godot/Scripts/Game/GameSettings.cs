using System;
using Godot;

namespace Chimera.Presentation.Godot.Game;

/// <summary>
/// Authoritative Game Settings & Persistent Audio/Graphics Configuration for Project Chimera.
/// Persists player preferences (user://chimera_settings.json) across game sessions,
/// test game scenario runs, and mainline gameplay.
/// </summary>
public static class GameSettings
{
    private const string SettingsFilePath = "user://chimera_settings.json";

    public static float MasterVolumeLinear { get; set; } = 0.85f;
    public static bool MasterMuted { get; set; } = false;

    public static float MusicVolumeLinear { get; set; } = 0.80f;
    public static bool MusicMuted { get; set; } = false;
    public static bool ContinuousDrone { get; set; } = true;

    public static float SfxVolumeLinear { get; set; } = 0.85f;
    public static bool SfxMuted { get; set; } = false;

    public static float RumbleVolumeLinear { get; set; } = 0.65f;

    public static int RenderDistanceChunks { get; set; } = 8;
    public static bool IsSmoothMesher { get; set; } = false;
    public static bool FogOfWarEnabled { get; set; } = true;
    public static bool IsFullscreen { get; set; } = false;

    private static bool _isLoaded = false;

    public static void Load()
    {
        if (_isLoaded) return;
        _isLoaded = true;

        if (!global::Godot.FileAccess.FileExists(SettingsFilePath))
        {
            Save();
            return;
        }

        try
        {
            using var file = global::Godot.FileAccess.Open(SettingsFilePath, global::Godot.FileAccess.ModeFlags.Read);
            if (file == null) return;

            string json = file.GetAsText();
            var dict = Json.ParseString(json).AsGodotDictionary();
            if (dict == null) return;

            if (dict.TryGetValue("MasterVolume", out var mv)) MasterVolumeLinear = Math.Clamp((float)mv.AsDouble(), 0.0f, 1.0f);
            if (dict.TryGetValue("MasterMuted", out var mm)) MasterMuted = mm.AsBool();
            if (dict.TryGetValue("MusicVolume", out var muv)) MusicVolumeLinear = Math.Clamp((float)muv.AsDouble(), 0.0f, 1.0f);
            if (dict.TryGetValue("MusicMuted", out var mum)) MusicMuted = mum.AsBool();
            if (dict.TryGetValue("ContinuousDrone", out var cd)) ContinuousDrone = cd.AsBool();
            if (dict.TryGetValue("SfxVolume", out var sv)) SfxVolumeLinear = Math.Clamp((float)sv.AsDouble(), 0.0f, 1.0f);
            if (dict.TryGetValue("SfxMuted", out var sm)) SfxMuted = sm.AsBool();
            if (dict.TryGetValue("RumbleVolume", out var rv)) RumbleVolumeLinear = Math.Clamp((float)rv.AsDouble(), 0.0f, 1.0f);
            if (dict.TryGetValue("RenderDistanceChunks", out var rd)) RenderDistanceChunks = Math.Clamp(rd.AsInt32(), 4, 16);
            if (dict.TryGetValue("IsSmoothMesher", out var smm)) IsSmoothMesher = smm.AsBool();
            if (dict.TryGetValue("FogOfWarEnabled", out var fow)) FogOfWarEnabled = fow.AsBool();
            if (dict.TryGetValue("IsFullscreen", out var fs)) IsFullscreen = fs.AsBool();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Chimera.Settings] Error loading settings: {ex.Message}");
        }
    }

    public static void Save()
    {
        try
        {
            using var file = global::Godot.FileAccess.Open(SettingsFilePath, global::Godot.FileAccess.ModeFlags.Write);
            if (file == null) return;

            var dict = new global::Godot.Collections.Dictionary
            {
                ["MasterVolume"] = MasterVolumeLinear,
                ["MasterMuted"] = MasterMuted,
                ["MusicVolume"] = MusicVolumeLinear,
                ["MusicMuted"] = MusicMuted,
                ["ContinuousDrone"] = ContinuousDrone,
                ["SfxVolume"] = SfxVolumeLinear,
                ["SfxMuted"] = SfxMuted,
                ["RumbleVolume"] = RumbleVolumeLinear,
                ["RenderDistanceChunks"] = RenderDistanceChunks,
                ["IsSmoothMesher"] = IsSmoothMesher,
                ["FogOfWarEnabled"] = FogOfWarEnabled,
                ["IsFullscreen"] = IsFullscreen
            };

            file.StoreString(Json.Stringify(dict, indent: "  "));
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Chimera.Settings] Error saving settings: {ex.Message}");
        }
    }

    public static void ApplyMasterAudio()
    {
        try
        {
            int busIdx = AudioServer.GetBusIndex("Master");
            if (busIdx >= 0)
            {
                AudioServer.SetBusMute(busIdx, MasterMuted);
                float db = MasterVolumeLinear <= 0.001f ? -80.0f : Mathf.LinearToDb(MasterVolumeLinear);
                AudioServer.SetBusVolumeDb(busIdx, db);
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Chimera.Settings] Error applying master audio: {ex.Message}");
        }
    }
}
