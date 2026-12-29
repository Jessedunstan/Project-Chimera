using System;
using Godot;
using Chimera.Presentation.Godot.Game;
using Chimera.Voice;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: voice narration, music, master volume and sound effects.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for voice narration, music, master volume and sound effects. Returns true when the verb was one of them.</summary>
    private bool TryHandleAudioCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/voice":
            case "/tts":
            case "voice":
            case "tts":
                _ttsAudioEnabled = !_ttsAudioEnabled;
                _commandChat?.AddLogMessage($"[color=#00e676]★ Voice Speech Narration (Offline SAPI/TTS):[/color] {(_ttsAudioEnabled ? "ENABLED" : "MUTED")}");
                break;

            case "/music":
            case "music":
                if (_musicManager != null)
                {
                    if (parts.Length >= 2)
                    {
                        string arg = parts[1].ToLowerInvariant();
                        if (arg is "on" or "unmute")
                        {
                            _musicManager.SetMuted(false);
                        }
                        else if (arg is "off" or "mute")
                        {
                            _musicManager.SetMuted(true);
                        }
                        else if (float.TryParse(arg, out float pct))
                        {
                            float norm = pct > 1.0f ? pct / 100f : pct;
                            _musicManager.SetVolumeLinear(norm);
                            _musicManager.SetMuted(false);
                        }
                    }
                    else
                    {
                        _musicManager.ToggleMute();
                    }
                    string musicTxt = _musicManager.IsMuted ? "[color=#ff5252]MUTED[/color]" : $"[color=#80d8ff]ON ({_musicManager.VolumeLinear * 100:F0}%)[/color]";
                    _commandChat?.AddLogMessage($"♫ Music is now: {musicTxt} (Usage: /music [on|off|0-100])");
                    TriggerAlertBanner($"♫ Music: {(_musicManager.IsMuted ? "MUTED" : "ON")}", 2.5f, new Color(0.4f, 0.8f, 1.0f));
                }
                break;

            case "/phrase":
            case "phrase":
            case "/nextphrase":
            case "nextphrase":
                if (_musicManager != null)
                {
                    _musicManager.TriggerPhraseNow();
                    _commandChat?.AddLogMessage("[color=#80d8ff]♫ Triggered new ambient musical phrase.[/color]");
                    TriggerAlertBanner("♫ Musical Phrase Triggered", 2.0f, new Color(0.4f, 0.8f, 1.0f));
                }
                break;

            case "/hum":
            case "hum":
                if (_musicManager != null)
                {
                    _musicManager.ContinuousDroneEnabled = !_musicManager.ContinuousDroneEnabled;
                    GameSettings.ContinuousDrone = _musicManager.ContinuousDroneEnabled;
                    GameSettings.Save();
                    string humTxt = _musicManager.ContinuousDroneEnabled ? "[color=#80d8ff]ENABLED[/color]" : "[color=#ff5252]DISABLED[/color]";
                    string humState = _musicManager.ContinuousDroneEnabled ? "ON" : "OFF";
                    _commandChat?.AddLogMessage($"♫ Continuous Cavern Hum is now: {humTxt}");
                    TriggerAlertBanner($"♫ Cavern Hum: {humState}", 2.0f, new Color(0.4f, 0.8f, 1.0f));
                }
                break;

            case "/volume":
            case "volume":
                if (parts.Length >= 2 && float.TryParse(parts[1], out float volPct))
                {
                    float norm = volPct > 1.0f ? volPct / 100f : volPct;
                    GameSettings.MasterVolumeLinear = Math.Clamp(norm, 0f, 1f);
                    GameSettings.ApplyMasterAudio();
                    GameSettings.Save();
                    _commandChat?.AddLogMessage($"[color=#80d8ff]🔊 Master Volume set to {GameSettings.MasterVolumeLinear * 100:F0}%[/color]");
                    TriggerAlertBanner($"🔊 Master Volume: {GameSettings.MasterVolumeLinear * 100:F0}%", 2.0f, new Color(0.4f, 0.8f, 1.0f));
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]Usage: /volume <0-100> (Current: {GameSettings.MasterVolumeLinear * 100:F0}%)[/color]");
                }
                break;

            case "/sound":
            case "sound":
            case "/sfx":
            case "sfx":
                GameSettings.SfxMuted = !GameSettings.SfxMuted;
                UpdateSfxVolumes();
                GameSettings.Save();
                string sfxTxt = GameSettings.SfxMuted ? "[color=#ff5252]MUTED[/color]" : $"[color=#80d8ff]ON ({GameSettings.SfxVolumeLinear * 100:F0}%)[/color]";
                _commandChat?.AddLogMessage($"🔔 Sound FX are now: {sfxTxt}");
                TriggerAlertBanner($"🔔 SFX: {(GameSettings.SfxMuted ? "MUTED" : "ON")}", 2.5f, new Color(1.0f, 0.65f, 0.3f));
                break;

            default:
                return false;
        }

        return true;
    }

    /// <summary>Executes natural-language audio commands parsed by <see cref="VoiceCommandParser"/> after pre-parser cleanup.</summary>
    private bool TryHandleVoiceAudioCommand(in ParsedVoiceCommand parsed)
    {
        switch (parsed.Action)
        {
            case VoiceCommandAction.TriggerSoundtrackNext:
                if (_musicManager != null)
                {
                    _musicManager.TriggerPhraseNow();
                    _commandChat?.AddLogMessage("[color=#80d8ff]♫ Voice: Triggered new ambient musical phrase.[/color]");
                    TriggerAlertBanner("♫ Musical Phrase Triggered", 2.0f, new Color(0.4f, 0.8f, 1.0f));
                }
                return true;

            case VoiceCommandAction.ToggleMuteSoundtrack:
                if (_musicManager != null)
                {
                    if (parsed.RawTranscript.Contains("unmute", StringComparison.OrdinalIgnoreCase))
                    {
                        _musicManager.SetMuted(false);
                    }
                    else
                    {
                        _musicManager.ToggleMute();
                    }
                    string musicTxt = _musicManager.IsMuted ? "[color=#ff5252]MUTED[/color]" : $"[color=#80d8ff]ON ({_musicManager.VolumeLinear * 100:F0}%)[/color]";
                    _commandChat?.AddLogMessage($"♫ Music is now: {musicTxt}");
                    TriggerAlertBanner($"♫ Music: {(_musicManager.IsMuted ? "MUTED" : "ON")}", 2.5f, new Color(0.4f, 0.8f, 1.0f));
                }
                return true;

            default:
                return false;
        }
    }
}
