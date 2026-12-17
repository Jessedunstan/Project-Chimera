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
            var musicCtx = MusicContext.SurfaceDay;
            if (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                musicCtx = MusicContext.StormTension;
            }
            else if (_cameraController != null && _cameraController.HeroPosition.Y < 32.0f)
            {
                musicCtx = MusicContext.Subterranean;
            }
            else if (_hazardCycle != null && _hazardCycle.SheltersLocked)
            {
                musicCtx = MusicContext.ShelterRefuge;
            }
            _musicManager.UpdateContext(musicCtx);
        }
    }

    /// <summary>Writes the procedural rumble audio frames.</summary>
    private void UpdateRumbleAudio()
    {
        // Procedural Audio Rumble Generation for seismic tremors and downpour
        if (_rumblePlayback != null && _hazardCycle != null)
        {
            float intensity = Math.Clamp(_hazardCycle.TremorIntensity, 0.0f, 1.0f);
            if (_hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                intensity = 1.0f;
            }
            float coprimeRumbleMod = 0.88f + 0.12f * _coprimeAmbientScheduler.CavernAmbience.AudioModulation01;

            int framesAvailable = _rumblePlayback.GetFramesAvailable();
            if (intensity > 0.02f)
            {
                for (int f = 0; f < framesAvailable; f++)
                {
                    _rumblePhase += 45.0f * (float)Math.PI * 2.0f / 22050.0f;
                    if (_rumblePhase > (float)Math.PI * 2.0f) _rumblePhase -= (float)Math.PI * 2.0f;

                    float sine = MathF.Sin(_rumblePhase);
                    float noise = (float)(_audioRng.NextDouble() * 2.0 - 1.0);
                    float sample = (sine * 0.6f + noise * 0.4f) * intensity * 0.35f * coprimeRumbleMod;

                    _rumblePlayback.PushFrame(new Vector2(sample, sample));
                }
            }
            else
            {
                // Feed smooth zero frames to prevent WASAPI buffer starvation & device re-activations
                for (int f = 0; f < framesAvailable; f++)
                {
                    _rumblePlayback.PushFrame(Vector2.Zero);
                }
            }
        }
    }
}
