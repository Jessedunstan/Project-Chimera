using System;
using System.Collections.Generic;
using Godot;
using Chimera.Presentation.Godot.Game;

namespace Chimera.Presentation.Godot.Audio;

/// <summary>
/// Operational context for adaptive procedural soundtrack generation.
/// </summary>
public enum MusicContext : byte
{
    SurfaceDay = 0,
    Subterranean = 1,
    ShelterRefuge = 2,
    StormTension = 3
}

/// <summary>
/// Active music playback source.
/// </summary>
public enum MusicSourceMode : byte
{
    ProceduralGenerative = 0,
    CustomAudioTrack = 1
}

/// <summary>
/// Authoritative Background Music & Procedural Soundtrack Manager for Project Chimera.
/// Guarantees continuous musical accompaniment in the Godot presentation viewport.
/// 
/// Invariants & Features:
/// 1. Dual-Engine Architecture:
///    - Primary / Fallback: Algorithmic procedural ambient music synthesizer (C418 / Rain World style modal ambient piano/pads) via AudioStreamGenerator.
///    - Dynamic Track Loader: Scans 'res://Audio/Music/' for custom .ogg/.mp3/.wav files and plays them if present.
/// 2. Zero Audio Buffer Starvation Watchdog:
///    - Continuously feeds frames into the WASAPI audio output buffer (including smooth zero-amplitude frames during rests).
///    - Eliminates WASAPI device re-activation cycles, buffer underruns, and silent stalls.
/// 3. Interactive Keyboard Controls:
///    - [M] Toggle Mute / Unmute
///    - [N] Next Track / Generate Next Musical Phrase
///    - [[] Decrease Volume (-2 dB)
///    - []] Increase Volume (+2 dB)
/// </summary>
public partial class AmbientMusicManager : Node
{
    // Audio configuration
    private const float DefaultMixRate = 44100.0f;
    private const float GeneratorBufferSeconds = 0.5f;
    private const int MaxPolyphonicVoices = 6;

    // Godot Audio Players
    private AudioStreamPlayer? _synthPlayer;
    private AudioStreamGenerator? _synthGenerator;
    private AudioStreamGeneratorPlayback? _synthPlayback;
    private AudioStreamPlayer? _customTrackPlayer;

    private static bool IsDummyAudioOrHeadless()
    {
        return DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase)
            || AudioServer.GetDriverName().Equals("Dummy", StringComparison.OrdinalIgnoreCase);
    }

    // State
    public MusicSourceMode CurrentMode { get; private set; } = MusicSourceMode.ProceduralGenerative;
    public MusicContext CurrentContext { get; private set; } = MusicContext.SurfaceDay;
    public float VolumeDb { get; private set; } = -3.0f;
    public bool IsMuted { get; private set; } = false;
    public bool ContinuousDroneEnabled { get; set; } = true;

    /// <summary>Linear volume scale [0.0..1.0].</summary>
    public float VolumeLinear
    {
        get => IsMuted ? 0.0f : Mathf.DbToLinear(VolumeDb);
        set
        {
            if (value <= 0.005f)
            {
                IsMuted = true;
            }
            else
            {
                IsMuted = false;
                VolumeDb = Math.Clamp(Mathf.LinearToDb(value), -40.0f, 6.0f);
            }
            UpdatePlayerVolumes();
        }
    }

    // Track playlist
    private readonly List<string> _customTrackPaths = new();
    private int _currentTrackIndex = -1;
    private string _currentTrackName = "Procedural Ambient";

    // Procedural Synthesizer State
    private struct SynthVoice
    {
        public bool Active;
        public float Frequency;
        public float Phase;
        public float Amplitude;
        public float Envelope;
        public float AttackRate;
        public float DecayRate;
        public float HarmonicWeight;
        public float Pan; // -0.8f to 0.8f
    }

    private readonly SynthVoice[] _voices = new SynthVoice[MaxPolyphonicVoices];
    private readonly Random _rng = new(1337);
    private float _timeUntilNextPhrase = 1.0f;
    private float _ambientBreathPhase;
    private float _coprimeCavernMod = 1.0f;
    private float _coprimeWaterfallMod = 0.0f;
    private float _coprimeCampfireMod = 0.0f;

    // Musical scales (Hz)
    private static readonly float[] SurfaceScale = new float[]
    {
        261.63f, 293.66f, 329.63f, 392.00f, 440.00f, // C4, D4, E4, G4, A4
        523.25f, 587.33f, 659.25f, 783.99f            // C5, D5, E5, G5
    };

    private static readonly float[] SubterraneanScale = new float[]
    {
        130.81f, 146.83f, 164.81f, 196.00f, 220.00f, // C3, D3, E3, G3, A3
        261.63f, 293.66f, 329.63f, 392.00f            // C4, D4, E4, G4
    };

    private static readonly float[] ShelterScale = new float[]
    {
        196.00f, 246.94f, 293.66f, 392.00f, 493.88f, // G3, B3, D4, G4, B4
        587.33f                                       // D5
    };

    private static readonly float[] StormScale = new float[]
    {
        146.83f, 174.61f, 207.65f, 246.94f, 293.66f, // D3, F3, G#3, B3, D4
        349.23f                                       // F4
    };

    /// <summary>
    /// Tactical HUD status summary string.
    /// </summary>
    public string StatusSummary
    {
        get
        {
            string muteTag = IsMuted ? " [MUTED]" : "";
            string modeStr = CurrentMode == MusicSourceMode.CustomAudioTrack
                ? $"Track: {_currentTrackName}"
                : $"Generative Ambient ({CurrentContext})";
            return $"♫ Music: {modeStr}{muteTag} [{VolumeDb:+0.0;-0.0;0.0} dB] (Controlled via Menu & /music)";
        }
    }

    public override void _Ready()
    {
        GameSettings.Load();
        GameSettings.ApplyMasterAudio();
        IsMuted = GameSettings.MusicMuted;
        ContinuousDroneEnabled = GameSettings.ContinuousDrone;
        VolumeLinear = GameSettings.MusicVolumeLinear;

        InitializePlayers();
        ScanForCustomMusic();

        if (_customTrackPaths.Count > 0)
        {
            PlayNextCustomTrack();
        }
        else
        {
            StartProceduralSynth();
        }

        GD.Print($"[Chimera] AmbientMusicManager initialized. Active mode: {CurrentMode}. Muted: {IsMuted}, Vol: {VolumeDb:F1}dB ({VolumeLinear * 100:F0}%). Continuous audio stream active.");
    }

    private void InitializePlayers()
    {
        if (IsDummyAudioOrHeadless())
        {
            return;
        }

        // 1. Procedural Synthesizer Player
        var generator = new AudioStreamGenerator
        {
            MixRate = DefaultMixRate,
            BufferLength = GeneratorBufferSeconds
        };
        _synthGenerator = generator;

        _synthPlayer = new AudioStreamPlayer
        {
            Name = "ProceduralAmbientSynthPlayer",
            Stream = generator,
            VolumeDb = VolumeDb,
            Bus = "Master"
        };
        AddChild(_synthPlayer);
        _synthPlayer.Play();
        _synthPlayback = _synthPlayer.GetStreamPlayback() as AudioStreamGeneratorPlayback;

        // 2. Custom Track Player
        _customTrackPlayer = new AudioStreamPlayer
        {
            Name = "CustomMusicTrackPlayer",
            VolumeDb = VolumeDb,
            Bus = "Master"
        };
        _customTrackPlayer.Finished += OnCustomTrackFinished;
        AddChild(_customTrackPlayer);
    }

    private void ScanForCustomMusic()
    {
        _customTrackPaths.Clear();
        const string musicDir = "res://Audio/Music/";

        using var dir = DirAccess.Open(musicDir);
        if (dir != null)
        {
            dir.ListDirBegin();
            string fileName = dir.GetNext();
            while (!string.IsNullOrEmpty(fileName))
            {
                if (!dir.CurrentIsDir())
                {
                    string ext = fileName.GetExtension().ToLowerInvariant();
                    if (ext is "ogg" or "mp3" or "wav")
                    {
                        _customTrackPaths.Add(musicDir + fileName);
                    }
                }
                fileName = dir.GetNext();
            }
        }

        if (_customTrackPaths.Count > 0)
        {
            GD.Print($"[Chimera] Discovered {_customTrackPaths.Count} custom music track(s) in {musicDir}.");
        }
    }

    public void UpdateContext(MusicContext context)
    {
        if (CurrentContext != context)
        {
            CurrentContext = context;
            // Trigger a transitional musical response on context change
            if (CurrentMode == MusicSourceMode.ProceduralGenerative)
            {
                TriggerNewMusicalPhrase();
            }
        }
    }

    /// <summary>Updates coprime ambient audio phase modulations (0B GC).</summary>
    public void SetCoprimeAmbiencePhases(float cavernAudioPhase01, float waterfallAudioPhase01, float campfireAudioPhase01)
    {
        const float TwoPi = MathF.PI * 2.0f;
        _coprimeCavernMod = 0.85f + 0.15f * MathF.Sin(cavernAudioPhase01 * TwoPi);
        _coprimeWaterfallMod = 0.5f + 0.5f * MathF.Sin(waterfallAudioPhase01 * TwoPi);
        _coprimeCampfireMod = 0.5f + 0.5f * MathF.Sin(campfireAudioPhase01 * TwoPi);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        // Watchdog: Guarantee players remain active
        WatchdogEnsurePlayback();

        // Step Procedural Synthesizer (always runs to prevent buffer starvation)
        ProcessProceduralSynth(dt);
    }

    private void WatchdogEnsurePlayback()
    {
        // Ensure synth player never dies unexpectedly
        if (_synthPlayer != null && !_synthPlayer.Playing)
        {
            _synthPlayer.Play();
            _synthPlayback = _synthPlayer.GetStreamPlayback() as AudioStreamGeneratorPlayback;
        }

        // If in custom track mode but player stopped and no tracks, fallback to synth
        if (CurrentMode == MusicSourceMode.CustomAudioTrack && _customTrackPlayer != null && !_customTrackPlayer.Playing)
        {
            if (_customTrackPaths.Count == 0)
            {
                StartProceduralSynth();
            }
        }
    }

    private void ProcessProceduralSynth(float dt)
    {
        if (_synthPlayback == null) return;

        // Advance phrase timer
        _timeUntilNextPhrase -= dt;
        if (_timeUntilNextPhrase <= 0.0f)
        {
            TriggerNewMusicalPhrase();
            // Schedule next phrase randomly between 3.5s and 7.5s (Minecraft/C418 contemplative spacing)
            _timeUntilNextPhrase = (float)(3.5 + _rng.NextDouble() * 4.0);
        }

        int framesAvailable = _synthPlayback.GetFramesAvailable();
        if (framesAvailable <= 0) return;

        // If muted or custom track active, push exact zero-amplitude frames to keep WASAPI happy
        bool suppressOutput = IsMuted || (CurrentMode == MusicSourceMode.CustomAudioTrack && _customTrackPlayer != null && _customTrackPlayer.Playing);

        for (int i = 0; i < framesAvailable; i++)
        {
            if (suppressOutput)
            {
                _synthPlayback.PushFrame(Vector2.Zero);
                continue;
            }

            float left = 0.0f;
            float right = 0.0f;

            // Soft continuous cavern/wind breath pad in background (coprime-modulated so audio never repeats identically)
            if (ContinuousDroneEnabled)
            {
                _ambientBreathPhase += 55.0f * (float)Math.PI * 2.0f / DefaultMixRate;
                if (_ambientBreathPhase > (float)Math.PI * 2.0f) _ambientBreathPhase -= (float)Math.PI * 2.0f;
                float breath = ((MathF.Sin(_ambientBreathPhase) * 0.035f) + (MathF.Sin(_ambientBreathPhase * 1.5f) * (0.014f + 0.008f * _coprimeCampfireMod))) * _coprimeCavernMod;
                float shimmer = MathF.Sin(_ambientBreathPhase * 2.0f) * (0.004f * _coprimeWaterfallMod);
                left += breath + shimmer;
                right += breath - shimmer;
            }

            // Accumulate active polyphonic voices
            for (int v = 0; v < MaxPolyphonicVoices; v++)
            {
                ref var voice = ref _voices[v];
                if (!voice.Active) continue;

                // Step voice envelope
                if (voice.AttackRate > 0.0f)
                {
                    voice.Envelope += voice.AttackRate * (1.0f / DefaultMixRate);
                    if (voice.Envelope >= 1.0f)
                    {
                        voice.Envelope = 1.0f;
                        voice.AttackRate = 0.0f; // Switch to decay
                    }
                }
                else
                {
                    voice.Envelope -= voice.DecayRate * (1.0f / DefaultMixRate);
                    if (voice.Envelope <= 0.001f)
                    {
                        voice.Envelope = 0.0f;
                        voice.Active = false;
                        continue;
                    }
                }

                // Advance oscillator phase
                voice.Phase += voice.Frequency * (float)Math.PI * 2.0f / DefaultMixRate;
                if (voice.Phase > (float)Math.PI * 2.0f) voice.Phase -= (float)Math.PI * 2.0f;

                // Tone generation: Fundamental Sine + Warm Octave Harmonic
                float f1 = MathF.Sin(voice.Phase);
                float f2 = MathF.Sin(voice.Phase * 2.0f);
                float tone = (f1 * (1.0f - voice.HarmonicWeight) + f2 * voice.HarmonicWeight) * voice.Amplitude * voice.Envelope;

                // Stereo Panning
                float lGain = Math.Clamp(1.0f - voice.Pan, 0.0f, 1.0f);
                float rGain = Math.Clamp(1.0f + voice.Pan, 0.0f, 1.0f);
                left += tone * lGain;
                right += tone * rGain;
            }

            // Master soft limiting & push frame
            left = Math.Clamp(left * 0.45f, -0.95f, 0.95f);
            right = Math.Clamp(right * 0.45f, -0.95f, 0.95f);
            _synthPlayback.PushFrame(new Vector2(left, right));
        }
    }

    public void TriggerNewMusicalPhrase()
    {
        float[] scale = CurrentContext switch
        {
            MusicContext.Subterranean => SubterraneanScale,
            MusicContext.ShelterRefuge => ShelterScale,
            MusicContext.StormTension => StormScale,
            _ => SurfaceScale
        };

        // Pick 1 to 3 consonant notes
        int noteCount = _rng.Next(1, 4);
        int rootIndex = _rng.Next(0, scale.Length);

        for (int i = 0; i < noteCount; i++)
        {
            int voiceIdx = FindFreeVoice();
            if (voiceIdx < 0) break;

            int noteOffset = i switch
            {
                1 => 2, // 3rd interval
                2 => 4, // 5th interval
                _ => 0
            };

            int scaleIdx = (rootIndex + noteOffset) % scale.Length;
            float freq = scale[scaleIdx];

            // Detune slightly for lush warmth
            float detune = 1.0f + ((float)_rng.NextDouble() - 0.5f) * 0.004f;

            ref var voice = ref _voices[voiceIdx];
            voice.Active = true;
            voice.Frequency = freq * detune;
            voice.Phase = 0.0f;
            voice.Amplitude = (float)(0.25 + _rng.NextDouble() * 0.15);
            voice.Envelope = 0.0f;
            voice.AttackRate = (float)(0.6 + _rng.NextDouble() * 0.4); // 1.0 - 1.5s attack
            voice.DecayRate = (float)(0.12 + _rng.NextDouble() * 0.08); // 8 - 12s gentle ring out
            voice.HarmonicWeight = 0.25f;
            voice.Pan = ((float)_rng.NextDouble() * 2.0f - 1.0f) * 0.6f;
        }
    }

    private int FindFreeVoice()
    {
        for (int i = 0; i < MaxPolyphonicVoices; i++)
        {
            if (!_voices[i].Active) return i;
        }
        // Steal the lowest envelope voice
        int lowestIdx = 0;
        float minEnv = float.MaxValue;
        for (int i = 0; i < MaxPolyphonicVoices; i++)
        {
            if (_voices[i].Envelope < minEnv)
            {
                minEnv = _voices[i].Envelope;
                lowestIdx = i;
            }
        }
        return lowestIdx;
    }

    public void StartProceduralSynth()
    {
        CurrentMode = MusicSourceMode.ProceduralGenerative;
        _currentTrackName = "Procedural Ambient";
        if (_customTrackPlayer != null && _customTrackPlayer.Playing)
        {
            _customTrackPlayer.Stop();
        }
        TriggerNewMusicalPhrase();
        GD.Print("[Chimera] Switched to procedural generative ambient soundtrack.");
    }

    public void PlayNextCustomTrack()
    {
        if (_customTrackPaths.Count == 0)
        {
            StartProceduralSynth();
            return;
        }

        if (_customTrackPlayer == null)
        {
            StartProceduralSynth();
            return;
        }

        _currentTrackIndex = (_currentTrackIndex + 1) % _customTrackPaths.Count;
        string path = _customTrackPaths[_currentTrackIndex];

        try
        {
            var stream = ResourceLoader.Load<AudioStream>(path);
            if (stream != null)
            {
                _customTrackPlayer.Stream = stream;
                _customTrackPlayer.Play();
                CurrentMode = MusicSourceMode.CustomAudioTrack;
                _currentTrackName = path.GetFile();
                GD.Print($"[Chimera] Playing custom music track: {_currentTrackName}");
            }
            else
            {
                GD.PrintErr($"[Chimera] Failed to load audio stream from {path}. Reverting to procedural synth.");
                StartProceduralSynth();
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Chimera] Error playing custom track {path}: {ex.Message}. Falling back to procedural synth.");
            StartProceduralSynth();
        }
    }

    private void OnCustomTrackFinished()
    {
        PlayNextCustomTrack();
    }

    public void ToggleMute()
    {
        IsMuted = !IsMuted;
        UpdatePlayerVolumes();
        GameSettings.MusicMuted = IsMuted;
        GameSettings.Save();
        GD.Print($"[Chimera] Music Mute toggled: {(IsMuted ? "MUTED" : "UNMUTED")}");
    }

    public void SetMuted(bool muted)
    {
        IsMuted = muted;
        UpdatePlayerVolumes();
        GameSettings.MusicMuted = IsMuted;
        GameSettings.Save();
    }

    public void SetVolumeLinear(float linear)
    {
        VolumeLinear = linear;
        GameSettings.MusicVolumeLinear = VolumeLinear;
        GameSettings.MusicMuted = IsMuted;
        GameSettings.Save();
    }

    public void SetVolumeDb(float db)
    {
        VolumeDb = Math.Clamp(db, -40.0f, 6.0f);
        UpdatePlayerVolumes();
        GameSettings.MusicVolumeLinear = VolumeLinear;
        GameSettings.Save();
    }

    public void TriggerPhraseNow()
    {
        TriggerNewMusicalPhrase();
        _timeUntilNextPhrase = (float)(4.0 + _rng.NextDouble() * 4.0);
    }

    public void AdjustVolume(float deltaDb)
    {
        VolumeDb = Math.Clamp(VolumeDb + deltaDb, -30.0f, 6.0f);
        UpdatePlayerVolumes();
        GameSettings.MusicVolumeLinear = VolumeLinear;
        GameSettings.Save();
        GD.Print($"[Chimera] Music volume set to {VolumeDb:F1} dB ({VolumeLinear * 100:F0}%)");
    }

    private void UpdatePlayerVolumes()
    {
        float targetDb = IsMuted ? -80.0f : VolumeDb;
        if (_synthPlayer != null) _synthPlayer.VolumeDb = targetDb;
        if (_customTrackPlayer != null) _customTrackPlayer.VolumeDb = targetDb;
    }

    public override void _ExitTree()
    {
        _synthPlayback = null;
        try
        {
            AudioServer.Lock();
            try
            {
                if (_synthPlayer != null)
                {
                    _synthPlayer.Stop();
                    _synthPlayer.Stream = null;
                }
                if (_customTrackPlayer != null)
                {
                    _customTrackPlayer.Finished -= OnCustomTrackFinished;
                    _customTrackPlayer.Stop();
                    _customTrackPlayer.Stream = null;
                }
            }
            finally
            {
                AudioServer.Unlock();
            }
        }
        catch
        {
        }
        _synthGenerator = null;
    }

    /// <summary>
    /// Hotkeys are disabled per user mandate: Audio is configured strictly via the in-game main menu (Esc) or Command Chat (T).
    /// </summary>
    public bool HandleInput(InputEvent @event)
    {
        return false;
    }
}
