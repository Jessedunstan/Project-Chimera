using Godot;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Items;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for the cavern and surface atmosphere, fog and clouds.
/// </summary>
public partial class MainWorld
{
    private float _heroLanternBaseRangeM; // main thread: the lantern range of the atmosphere rule before the far-light rune factor

    /// <summary>Blends the cavern atmosphere, the hero lantern and the surface fog.</summary>
    private void UpdateCavernAtmosphere()
    {
        if (_isRadialHollowEarthMode)
        {
            ApplyRadialHollowEarthOverworldIsolation();
            return;
        }
        // Phase 14.1: Continuous Subterranean Atmosphere & Hero Lantern Fill (CavernAtmosphereBlender, 0B GC)
        if (_worldEnvironment?.Environment != null)
        {
            var hPos = _cameraController != null ? _cameraController.HeroPosition : Vector3.Zero;
            float contSurfY = _stratigraphy != null
                ? _stratigraphy.GetContinuousSurfaceElevation(hPos.X, hPos.Z)
                : 60.0f;
            var cavAtmo = CavernAtmosphereBlender.Evaluate(hPos.Y, contSurfY, in _currentCavernBiomeBlend);
            // The water reflects the sky only where the sky is open (no sky-coloured cave pools).
            _voxelPresentation?.SetWaterSkyVisibility(1.0f - cavAtmo.UndergroundFactor01);
            _voxelPresentation?.SetCoprimeAmbientPhases(
                _coprimeAmbientScheduler.Torch.VisualPhase01,
                _coprimeAmbientScheduler.Campfire.VisualPhase01,
                _coprimeAmbientScheduler.Waterfall.VisualPhase01,
                _coprimeAmbientScheduler.CavernAmbience.VisualPhase01);

            if (_heroCavernLanternLight != null)
            {
                float torchFlicker = 0.96f + 0.04f * _coprimeAmbientScheduler.Torch.VisualModulation01;
                _heroCavernLanternLight.Position = hPos + new Vector3(0.0f, 1.45f, 0.0f);
                _heroCavernLanternLight.LightColor = new Color(cavAtmo.LanternRgb.X, cavAtmo.LanternRgb.Y, cavAtmo.LanternRgb.Z);
                _heroCavernLanternLight.LightEnergy = cavAtmo.LanternEnergy * torchFlicker;
                // A far-light rune torch in the backpack makes the carried light reach further (RuneEnchanting.LightRangeFactor).
                _heroLanternBaseRangeM = cavAtmo.LanternRangeMeters;
                _heroCavernLanternLight.OmniRange = cavAtmo.LanternRangeMeters * (_heroBackpackView == null ? 1f : RuneEnchanting.LightRangeFactor(_heroBackpackView, _runeSettings.FarLightFactor));
                _heroCavernLanternLight.Visible = cavAtmo.LanternEnergy > 0.02f;
            }

            if (cavAtmo.IsSubterraneanDominant)
            {
                _worldEnvironment.Environment.BackgroundMode = global::Godot.Environment.BGMode.Color;
                _worldEnvironment.Environment.BackgroundColor = new Color(cavAtmo.AmbientRgb.X * 0.30f, cavAtmo.AmbientRgb.Y * 0.30f, cavAtmo.AmbientRgb.Z * 0.30f, 1.0f);
                _worldEnvironment.Environment.AmbientLightColor = new Color(cavAtmo.AmbientRgb.X, cavAtmo.AmbientRgb.Y, cavAtmo.AmbientRgb.Z, 1.0f);
                _worldEnvironment.Environment.AmbientLightEnergy = cavAtmo.AmbientEnergy;
                _worldEnvironment.Environment.AmbientLightSkyContribution = 1.0f; // underground value unchanged (Godot default)
                _worldEnvironment.Environment.FogEnabled = true;
                _worldEnvironment.Environment.FogLightColor = new Color(cavAtmo.FogRgb.X, cavAtmo.FogRgb.Y, cavAtmo.FogRgb.Z);
                _worldEnvironment.Environment.FogDensity = cavAtmo.FogDensity;
                _worldEnvironment.Environment.FogSkyAffect = 0.0f;
                if (_horizonSkirtRenderer != null) _horizonSkirtRenderer.Visible = false;
                if (_cloudRenderer != null) _cloudRenderer.Visible = false;
                if (_sunLight != null) _sunLight.Visible = false;
                if (_apexEcologyPresenter != null) _apexEcologyPresenter.Visible = false;
            }
            else
            {
                _worldEnvironment.Environment.BackgroundMode = global::Godot.Environment.BGMode.Sky;
                // Surface: the sun gives the contrast, the sky fills the shadows (P1-I). Underground value is unchanged (0.55).
                _worldEnvironment.Environment.AmbientLightEnergy = Mathf.Lerp(0.60f, 0.55f, cavAtmo.UndergroundFactor01);
                // Shade light (P1-I): part sky radiance, part the pale sky irradiance (horizon sky mixed with the ground
                // bounce), so a face in shadow is not lit only by the saturated zenith blue (navy rock faces).
                if (_worldEnvironment.Environment.Sky?.SkyMaterial is ProceduralSkyMaterial shadeSky)
                {
                    _worldEnvironment.Environment.AmbientLightColor = shadeSky.SkyHorizonColor.Lerp(shadeSky.GroundHorizonColor, 0.5f);
                    _worldEnvironment.Environment.AmbientLightSkyContribution = SurfaceLookSettings.Default.ShadeSkyLightShare;
                }
                if (_horizonSkirtRenderer != null) _horizonSkirtRenderer.Visible = true;
                if (_cloudRenderer != null) _cloudRenderer.Visible = true;
                if (_sunLight != null)
                {
                    _sunLight.Visible = true;
                    _sunLight.LightEnergy = 0.95f * cavAtmo.SunVisibility01;
                }
                if (_apexEcologyPresenter != null) _apexEcologyPresenter.Visible = true;

                var env = _snapshotBuffer?.Current.Environment;
                if (_autoCaptureAtmosfarProof || (_cameraController?.Camera?.GlobalPosition.Y ?? 0f) >= 120.0f)
                {
                    // High-altitude ATMOSFAR sky archipelago above cloud sea: crisp sunlit clarity
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.74f, 0.85f, 0.96f);
                    _worldEnvironment.Environment.FogDensity = 0.0009f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.12f;
                }
                else if (env.HasValue && env.Value.LethalCrushingRainActive)
                {
                    // Violent crushing downpour: dense dark slate storm fog (view distance drops to 18-24m)
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.22f, 0.26f, 0.34f);
                    _worldEnvironment.Environment.FogDensity = 0.038f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.85f;
                }
                else if (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
                {
                    // Pre-flood accumulation storm: gray overcast fog
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.42f, 0.48f, 0.58f);
                    _worldEnvironment.Environment.FogDensity = 0.012f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.60f;
                }
                else if (_cameraController?.Mode == CameraMode.CommanderOrbit)
                {
                    float dist = _cameraController.CommanderDistance;
                    float density = Mathf.Clamp(0.0035f + (dist / 160.0f) * 0.0055f, 0.0030f, 0.0090f);
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.70f, 0.80f, 0.90f);
                    _worldEnvironment.Environment.FogDensity = density;
                    _worldEnvironment.Environment.FogSkyAffect = 0.50f;
                }
                else
                {
                    // Hero mode: aerial perspective toward the sky horizon colour (P1-I). A blue-violet fog turned the
                    // warm far rock mauve; the haze of the terrain shaders uses the same sky colour.
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = (_worldEnvironment.Environment.Sky?.SkyMaterial as ProceduralSkyMaterial)?.SkyHorizonColor ?? new Color(0.58f, 0.73f, 0.92f);
                    _worldEnvironment.Environment.FogDensity = 0.00035f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.10f;
                }
            }
        }
    }

    private float _worldDayTimeRadians;
    private float _worldDaylight01 = 1.0f;

    /// <summary>Updates the volumetric clouds, the solar day/night orbit, the surface atmosphere and the cloud dimming of the sun.</summary>
    private void UpdateCloudAtmosphere(double delta)
    {
        // Advance continuous 12-minute deterministic day/night solar orbit (skipped in headless/radial runs)
        if (_sunLight != null && !_isRadialHollowEarthMode && DisplayServer.GetName() != "headless")
        {
            _worldDayTimeRadians = (_worldDayTimeRadians + (float)delta * (MathF.PI * 2.0f / 720.0f)) % (MathF.PI * 2.0f);
            float sunElevDeg = -45.0f + MathF.Sin(_worldDayTimeRadians) * 55.0f; // oscillates smoothly between +10 deg (night) and -100/-45 deg (day)
            float sunYawDeg = 40.0f + (_worldDayTimeRadians * (180.0f / MathF.PI));
            _sunLight.RotationDegrees = new Vector3(sunElevDeg, sunYawDeg, 0.0f);
        }

        // Continuous Volumetric Atmospheric Cloud Raymarcher Update (Sprint 10.2)
        if (_cloudRenderer != null && _cameraController != null && _orographicWeatherEngine != null)
        {
            AtmosphericCellState weatherCell;
            lock (_orographicWeatherLock)
            {
                weatherCell = _orographicWeatherEngine.GetCell(8, 2, 8);
            }
            var camPos = _cameraController.Camera?.GlobalPosition ?? _cameraController.HeroPosition;
            // Direction to the sun: a DirectionalLight3D shines along its -Z axis, so the sun is along +Z.
            Vector3 sunDir = _sunLight != null ? _sunLight.GlobalTransform.Basis.Z : new Vector3(0.45f, 0.75f, 0.48f);
            _worldDaylight01 = Math.Clamp(0.5f + (sunDir.Y * 0.5f), 0.0f, 1.0f);
            Color daySunCol = new Color(0.98f, 0.94f, 0.88f);
            Color duskSunCol = new Color(0.96f, 0.62f, 0.36f);
            Color nightMoonCol = new Color(0.32f, 0.42f, 0.68f);
            Color sunCol = _worldDaylight01 >= 0.45f
                ? duskSunCol.Lerp(daySunCol, Math.Clamp((_worldDaylight01 - 0.45f) / 0.35f, 0.0f, 1.0f))
                : nightMoonCol.Lerp(duskSunCol, Math.Clamp(_worldDaylight01 / 0.45f, 0.0f, 1.0f));
            if (_sunLight != null) _sunLight.LightColor = sunCol;
            Color ambientCol = _worldEnvironment?.Environment?.AmbientLightColor ?? new Color(0.35f, 0.42f, 0.55f);
            _cloudRenderer.UpdateAtmosphere(in weatherCell, camPos, sunDir, sunCol, ambientCol, (float)delta);
            UpdateElvenPresentation(sunDir, camPos);

            // Near and far terrain get the same cloud deck (cloud shadows) and the regional grass dryness (Core climate).
            float steppeAridity = AlpineSurfaceClimate.SteppeAridity01(_config.Seed, camPos.X, camPos.Z);
            _voxelPresentation?.SetSurfaceAtmosphere(steppeAridity, _cloudRenderer.WindOffset, _cloudRenderer.Coverage, _cloudRenderer.CloudAltitude, _cloudRenderer.CloudThickness, sunDir);
            _voxelPresentation?.SetSunColor(sunCol);
            _horizonSkirtRenderer?.SetSurfaceAtmosphere(steppeAridity, _cloudRenderer.WindOffset, _cloudRenderer.Coverage, _cloudRenderer.CloudAltitude, _cloudRenderer.CloudThickness, sunDir);
            _horizonSkirtRenderer?.SetSunColor(sunCol);

            if (_sunLight != null)
            {
                float cloudOcclusion = Mathf.Clamp(weatherCell.CloudDensity * 0.75f, 0.0f, 0.80f);
                float baseDayEnergy = Mathf.Lerp(0.18f, 1.5f, _worldDaylight01);
                // Cloud shadows now fall on the terrain where the clouds are (terrain shaders), so the global dimming is mild.
                _sunLight.LightEnergy = Mathf.Lerp(baseDayEnergy, baseDayEnergy * 0.55f, cloudOcclusion);
            }

            if (_colonistLogistics != null) _colonistLogistics.Daylight01 = _worldDaylight01;
            var castle = _castleEngine;
            if (castle != null) castle.Daylight01 = _worldDaylight01;
        }
    }
}
