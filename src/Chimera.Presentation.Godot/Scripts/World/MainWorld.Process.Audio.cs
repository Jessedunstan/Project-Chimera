using Godot;
using Chimera.Core.Audio;
using Chimera.Core.Common;
using Chimera.Core.Ecology.Cycle;
using Chimera.Presentation.Godot.Audio;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for music and the procedural rumble audio.
/// </summary>
public partial class MainWorld
{
    private CoprimeAmbientLoopScheduler _coprimeAmbientScheduler = CoprimeAmbientLoopScheduler.CreateDefault();

    /// <summary>Sets the background music context and updates coprime ambient audio phases.</summary>
    private void UpdateMusicContext()
    {
        ulong simTick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;
        _coprimeAmbientScheduler.SyncToTick(simTick);

        // Update contextual background music state
        if (_musicManager != null)
        {
            _musicManager.SetCoprimeAmbiencePhases(
                _coprimeAmbientScheduler.CavernAmbience.AudioPhase01,
                _coprimeAmbientScheduler.Waterfall.AudioPhase01,
                _coprimeAmbientScheduler.Campfire.AudioPhase01);
            var env = _snapshotBuffer?.Current?.Environment ?? default;
            var musicCtx = MusicContext.SurfaceDay;
            if (env.LethalCrushingRainActive || (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour))
            {
                musicCtx = MusicContext.StormTension;
            }
            else if (_cameraController != null && _cameraController.HeroPosition.Y < 32.0f)
            {
                musicCtx = MusicContext.Subterranean;
            }
            else if ((_hazardCycle != null && _hazardCycle.SheltersLocked) || env.TremorIntensity >= 0.45f)
            {
                musicCtx = MusicContext.ShelterRefuge;
            }
            _musicManager.UpdateContext(musicCtx);
        }
    }

    /// <summary>Writes the procedural rumble audio frames driven by the DiluvianRainHazardEngine snapshot state.</summary>
    private void UpdateRumbleAudio()
    {
        // Procedural Audio Rumble Generation for seismic tremors and downpour
        if (_rumblePlayback != null && _snapshotBuffer != null)
        {
            var env = _snapshotBuffer.Current.Environment;
            float tremor = Math.Clamp(env.TremorIntensity, 0.0f, 1.0f);
            float rain = Math.Clamp(env.RainIntensity, 0.0f, 1.0f);
            float intensity = Math.Clamp(MathF.Max(tremor, env.LethalCrushingRainActive ? 1.0f : rain * 0.65f), 0.0f, 1.0f);
            float coprimeRumbleMod = 0.88f + 0.12f * _coprimeAmbientScheduler.CavernAmbience.AudioModulation01;

            int framesAvailable = _rumblePlayback.GetFramesAvailable();
            if (intensity > 0.01f)
            {
                const float twoPi = MathF.PI * 2.0f;
                const float fundamentalStep = 42.0f * twoPi / 22050.0f;
                const float subStep = 26.0f * twoPi / 22050.0f;
                for (int f = 0; f < framesAvailable; f++)
                {
                    _rumblePhase += fundamentalStep;
                    if (_rumblePhase > twoPi) _rumblePhase -= twoPi;
                    _rumbleSubPhase += subStep;
                    if (_rumbleSubPhase > twoPi) _rumbleSubPhase -= twoPi;

                    float sine = (MathF.Sin(_rumblePhase) * 0.65f) + (MathF.Sin(_rumbleSubPhase) * 0.35f);
                    float white = (float)(_audioRng.NextDouble() * 2.0 - 1.0);
                    _rumbleFilteredNoise = (_rumbleFilteredNoise * 0.86f) + (white * 0.14f);

                    float seismicSample = ((sine * 0.62f) + (_rumbleFilteredNoise * 0.38f)) * tremor;
                    float rainRoarSample = ((_rumbleFilteredNoise * 0.72f) + (white * 0.28f)) * rain * 0.65f;
                    float sample = Math.Clamp((seismicSample + rainRoarSample) * 0.35f * coprimeRumbleMod, -0.95f, 0.95f);

                    _rumblePlayback.PushFrame(new Vector2(sample, sample * 0.98f));
                }
            }
            else
            {
                _rumbleFilteredNoise = 0.0f;
                // Feed smooth zero frames to prevent WASAPI buffer starvation & device re-activations
                for (int f = 0; f < framesAvailable; f++)
                {
                    _rumblePlayback.PushFrame(Vector2.Zero);
                }
            }
        }
    }
}
