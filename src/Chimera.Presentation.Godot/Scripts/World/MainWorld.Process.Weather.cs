using Godot;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Micro.Anatomy;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for weather particles and the rain hazard cycle.
/// </summary>
public partial class MainWorld
{
    /// <summary>Updates the weather particles from the snapshot.</summary>
    private void UpdateWeatherParticles()
    {
        if (_isRadialHollowEarthMode)
        {
            if (_weatherParticles != null) _weatherParticles.Emitting = false;
            return;
        }
        // Update weather GPU particles and visual atmosphere from simulation snapshot
        if (_weatherParticles != null && _weatherParticleMaterial != null && _snapshotBuffer != null)
        {
            if (_cameraController != null)
            {
                var anchor = _cameraController.Mode == CameraMode.CommanderOrbit
                    ? (_cameraController.Camera?.GlobalPosition ?? _cameraController.CommanderTarget)
                    : _cameraController.HeroPosition;
                _weatherParticles.GlobalPosition = new Vector3(anchor.X, anchor.Y + 22.0f, anchor.Z);
            }
            var env = _snapshotBuffer.Current.Environment;
            var pType = (DfPrecipitationType)env.PrecipitationType;

            if (pType == DfPrecipitationType.None || env.RainIntensity <= 0.01f)
            {
                _weatherParticles.Emitting = false;
            }
            else
            {
                _weatherParticles.Emitting = true;
                _weatherParticles.Amount = (int)Mathf.Clamp(env.RainIntensity * 2000.0f, 200.0f, 3500.0f);

                if (env.LethalCrushingRainActive)
                {
                    // Violent crushing downpour squall
                    _weatherParticleMaterial.Color = new Color(0.48f, 0.62f, 0.85f, 0.85f);
                    _weatherParticleMaterial.InitialVelocityMin = 32.0f;
                    _weatherParticleMaterial.InitialVelocityMax = 48.0f;
                    _weatherParticleMaterial.Gravity = new Vector3(-6.0f, -32.0f, -4.0f);
                    _weatherParticleMaterial.Spread = 12.0f;
                }
                else
                {
                    switch (pType)
                    {
                        case DfPrecipitationType.Snow:
                            _weatherParticleMaterial.Color = new Color(0.95f, 0.95f, 1.0f, 0.85f);
                            _weatherParticleMaterial.InitialVelocityMin = 2.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 5.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -2.5f, 0.0f);
                            _weatherParticleMaterial.Spread = 25.0f;
                            break;
                        case DfPrecipitationType.BloodRain:
                            _weatherParticleMaterial.Color = new Color(0.85f, 0.08f, 0.08f, 0.75f);
                            _weatherParticleMaterial.InitialVelocityMin = 18.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 26.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -9.8f, 0.0f);
                            _weatherParticleMaterial.Spread = 5.0f;
                            break;
                        case DfPrecipitationType.ThrillingSludge:
                            _weatherParticleMaterial.Color = new Color(0.35f, 0.55f, 0.15f, 0.90f);
                            _weatherParticleMaterial.InitialVelocityMin = 8.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 14.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -8.0f, 0.0f);
                            _weatherParticleMaterial.Spread = 12.0f;
                            break;
                        case DfPrecipitationType.Rain:
                        default:
                            _weatherParticleMaterial.Color = new Color(0.6f, 0.75f, 1.0f, 0.65f);
                            _weatherParticleMaterial.InitialVelocityMin = 18.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 26.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -9.8f, 0.0f);
                            _weatherParticleMaterial.Spread = 5.0f;
                            break;
                    }
                }
            }
        }
    }

    /// <summary>Changes the sun light for the hazard phase.</summary>
    private void UpdateHazardLighting()
    {
        if (_isRadialHollowEarthMode)
        {
            if (_sunLight != null) _sunLight.Visible = false;
            return;
        }
        // Dynamic Diluvian Emergency & Hazard Atmospheric Lighting modulated by deterministic day/night
        if (_sunLight != null && _hazardCycle != null)
        {
            ulong microTick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;
            EvaluateDeterministicDayNight(
                microTick,
                out _,
                out _,
                out _,
                out _,
                out _,
                out Color daySunCol,
                out float baseDayEnergy);
            float visibleDayEnergy = baseDayEnergy * _currentSurfaceSkyVisibility01;

            if (_hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                float stormEnergy = MathF.Min(0.10f, visibleDayEnergy * 0.35f);
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, stormEnergy, 0.08f);
                _sunLight.LightColor = _sunLight.LightColor.Lerp(new Color(0.38f, 0.44f, 0.54f), 0.08f);
            }
            else if (_hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
            {
                float accumEnergy = MathF.Min(0.35f, visibleDayEnergy * 0.55f);
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, accumEnergy, 0.08f);
                _sunLight.LightColor = _sunLight.LightColor.Lerp(new Color(0.62f, 0.68f, 0.76f), 0.08f);
            }
            else if (_hazardCycle.CurrentPhase == RainHazardPhase.PrecycleTremor)
            {
                float targetEnergy = visibleDayEnergy * (1.0f - _hazardCycle.LightDarkeningFactor * 0.45f);
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, targetEnergy, 0.08f);
                _sunLight.LightColor = _sunLight.LightColor.Lerp(daySunCol, 0.08f);
            }
            else
            {
                float normalEnergy = Mathf.Lerp(0.14f, 1.48f, _worldDaylight01) * _currentSurfaceSkyVisibility01;
                float blendedEnergy = Mathf.Lerp(visibleDayEnergy, normalEnergy, 0.5f);
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, blendedEnergy, 0.08f);
                _sunLight.LightColor = _sunLight.LightColor.Lerp(daySunCol, 0.08f);
            }
        }
    }

    /// <summary>Applies the lethal downpour crush to the hero when no roof is above and drives subtle seismic camera micro-shake.</summary>
    private void ProcessDiluvianCrush(double delta)
    {
        if (_isRadialHollowEarthMode) return;
        // Diluvian Lethal Crush Force & Physical Shelter Enforcement
        if (_cameraController == null) return;

        var env = _snapshotBuffer?.Current?.Environment ?? default;
        _cameraController.SeismicTremorIntensity = Math.Clamp(env.TremorIntensity, 0.0f, 1.0f);

        if (_hazardCycle != null)
        {
            var hPos = _cameraController.HeroPosition;
            int hx = (int)MathF.Floor(hPos.X);
            int hy = (int)MathF.Floor(hPos.Y);
            int hz = (int)MathF.Floor(hPos.Z);

            bool underRoof = _voxelWorld.IsUnderSolidRoof(hx, hy, hz, maxScanDistance: 32);
            float crushForce = _heroDiluvianCrushForceNewtons;
            if (!underRoof && (crushForce > 0.0f || env.LethalCrushingRainActive || _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour))
            {
                if (env.LethalCrushingRainActive || _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
                {
                    // Camera trauma & violent screen shake from >15,000 N kinetic impact
                    _cameraController.AddTrauma(0.35f * (float)delta);

                    // Downward kinetic drag pushing the avatar toward the ground
                    var vel = _heroKinematicBody.Velocity;
                    _heroKinematicBody.Velocity = new SVector3(vel.X, MathF.Min(vel.Y, -14.0f), vel.Z);

                    // Bodily blunt crush damage onto head and torso
                    _colonistHealth.InflictDamage(PawnBodyPartIndex.Head, 6.0f * (float)delta);
                    _colonistHealth.InflictDamage(PawnBodyPartIndex.Torso, 10.0f * (float)delta);
                }
            }
            else if (!underRoof && _hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
            {
                _cameraController.AddTrauma(0.08f * (float)delta);
            }
        }
    }

    /// <summary>Updates the hazard alert banner.</summary>
    private void UpdateHazardAlertBanner(double delta)
    {
        // Tactical Emergency Alert Banner update
        if (_alertBanner != null && _hazardCycle != null && _snapshotBuffer != null)
        {
            var env = _snapshotBuffer.Current.Environment;
            switch (_hazardCycle.CurrentPhase)
            {
                case RainHazardPhase.PrecycleTremor:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"⚠ TACTICAL WARNING: PRECYCLE SEISMIC TREMORS DETECTED [FORCE: {_hazardCycle.TremorIntensity * 100:F0}%] — SEEK SHELTER IMMEDIATELY";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.2f));
                    break;
                case RainHazardPhase.WaterAccumulation:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"🌧 CRITICAL ALERT: WATER ACCUMULATION & FLOOD DETECTED — SHELTER DOORS LOCKING IN {env.HazardTimeRemainingSeconds:F0}s";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.5f, 0.1f));
                    break;
                case RainHazardPhase.LethalDownpour:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"☠ DILUVIAN EMERGENCY: LETHAL DOWNPOUR ACTIVE (>15,000 N CRUSH) — BUNKER LOCKED — EVACUATION SEALED";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.2f, 0.2f));
                    break;
                case RainHazardPhase.ShelterHibernation:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"🛡 HIBERNATION ACTIVE: CREATURES SAFE IN BUNKER ALPHA — ATMOSPHERIC EQUALIZATION";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(0.2f, 0.85f, 0.95f));
                    break;
                default:
                    if (_alertBannerTimer > 0f)
                    {
                        _alertBannerTimer -= (float)delta;
                        _alertBanner.Visible = true;
                    }
                    else
                    {
                        _alertBanner.Visible = false;
                    }
                    break;
            }
        }
    }
}
