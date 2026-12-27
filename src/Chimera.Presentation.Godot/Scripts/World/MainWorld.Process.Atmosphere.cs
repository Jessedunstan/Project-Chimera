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
    private float _currentSurfaceSkyVisibility01 = 1.0f;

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
            ulong microTick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;
            SyncDeterministicDayNight(microTick, out _, out _, out _, out _);
            var cavAtmo = CavernAtmosphereBlender.Evaluate(hPos.Y, contSurfY, in _currentCavernBiomeBlend, microTick);
            _currentSurfaceSkyVisibility01 = 1.0f - cavAtmo.UndergroundFactor01;
            // The water reflects the sky only where the sky is open (no sky-coloured cave pools).
            _voxelPresentation?.SetWaterSkyVisibility(_currentSurfaceSkyVisibility01);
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
                // Surface: the sun gives the contrast, the sky fills the shadows (P1-I) modulated by deterministic day/night.
                float surfaceAmbient = Mathf.Lerp(0.18f, 0.60f, _worldDaylight01);
                _worldEnvironment.Environment.AmbientLightEnergy = Mathf.Lerp(surfaceAmbient, 0.55f, cavAtmo.UndergroundFactor01);
                // Shade light (P1-I): part sky radiance, part the pale sky irradiance (horizon sky mixed with the ground
                // bounce), modulated by warm dusk/dawn and cool night sky colors.
                if (_worldEnvironment.Environment.Sky?.SkyMaterial is ProceduralSkyMaterial shadeSky)
                {
                    ApplyDayNightSkyPalette(shadeSky, _worldDaylight01, _worldTwilightWarmth01);
                    _worldEnvironment.Environment.AmbientLightColor = shadeSky.SkyHorizonColor.Lerp(shadeSky.GroundHorizonColor, 0.5f);
                    _worldEnvironment.Environment.AmbientLightSkyContribution = SurfaceLookSettings.Default.ShadeSkyLightShare;
                }
                if (_horizonSkirtRenderer != null) _horizonSkirtRenderer.Visible = true;
                if (_cloudRenderer != null) _cloudRenderer.Visible = true;
                if (_sunLight != null)
                {
                    _sunLight.Visible = true;
                    _sunLight.LightEnergy = Mathf.Lerp(0.14f, 1.48f, _worldDaylight01) * _currentSurfaceSkyVisibility01;
                    _sunLight.ShadowOpacity = Mathf.Lerp(0.22f, 1.0f, _worldDaylight01);
                }
                if (_apexEcologyPresenter != null) _apexEcologyPresenter.Visible = true;

                Color daySkyHorizon = (_worldEnvironment.Environment.Sky?.SkyMaterial as ProceduralSkyMaterial)?.SkyHorizonColor
                    ?? new Color(0.58f, 0.73f, 0.92f);
                var env = _snapshotBuffer?.Current.Environment;
                if (_autoCaptureAtmosfarProof || (_cameraController?.Camera?.GlobalPosition.Y ?? 0f) >= 120.0f)
                {
                    // High-altitude ATMOSFAR sky archipelago above cloud sea: crisp sunlit clarity modulated by day/night
                    Color highAltDayFog = new Color(0.74f, 0.85f, 0.96f);
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = daySkyHorizon.Lerp(highAltDayFog, _worldDaylight01 * 0.65f);
                    _worldEnvironment.Environment.FogDensity = 0.0009f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.12f;
                }
                else if (env.HasValue && env.Value.LethalCrushingRainActive)
                {
                    // Violent crushing downpour: dense dark slate storm fog (view distance drops to 18-24m)
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.22f, 0.26f, 0.34f) * Mathf.Lerp(0.45f, 1.0f, _worldDaylight01);
                    _worldEnvironment.Environment.FogDensity = 0.038f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.85f;
                }
                else if (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
                {
                    // Pre-flood accumulation storm: gray overcast fog
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.42f, 0.48f, 0.58f) * Mathf.Lerp(0.45f, 1.0f, _worldDaylight01);
                    _worldEnvironment.Environment.FogDensity = 0.012f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.60f;
                }
                else if (_cameraController?.Mode == CameraMode.CommanderOrbit)
                {
                    float dist = _cameraController.CommanderDistance;
                    float density = Mathf.Clamp(0.0035f + (dist / 160.0f) * 0.0055f, 0.0030f, 0.0090f);
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = daySkyHorizon.Lerp(new Color(0.70f, 0.80f, 0.90f), _worldDaylight01 * 0.45f);
                    _worldEnvironment.Environment.FogDensity = density;
                    _worldEnvironment.Environment.FogSkyAffect = 0.50f;
                }
                else
                {
                    // Hero mode: aerial perspective toward the sky horizon colour (P1-I). A blue-violet fog turned the
                    // warm far rock mauve; the haze of the terrain shaders uses the same sky colour.
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = daySkyHorizon;
                    _worldEnvironment.Environment.FogDensity = 0.00035f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.10f;
                }
            }
        }
    }

    private float _worldDayTimeRadians;
    private float _worldDaylight01 = 1.0f;
    private float _worldTwilightWarmth01;

    /// <summary>Live deterministic surface daylight [0..1] (0 = midnight, 1 = solar noon), synced with microTick.</summary>
    public float Daylight01 => _worldDaylight01;

    /// <summary>Live deterministic horizon dawn/dusk twilight warmth [0..1], synced with microTick.</summary>
    public float TwilightWarmth01 => _worldTwilightWarmth01;

    /// <summary>Live deterministic solar orbit angle in radians [0..2*PI), synced with microTick.</summary>
    public float WorldDayTimeRadians => _worldDayTimeRadians;

    /// <summary>
    /// Evaluates deterministic 60Hz solar elevation/azimuth, daylight factor [0..1],
    /// horizon twilight warmth [0..1], sun color temperature, and base sun energy
    /// directly from <see cref="CavernAtmosphereBlender.EvaluateDayNight"/> (0B GC).
    /// </summary>
    private static void EvaluateDeterministicDayNight(
        ulong microTick,
        out float orbitRad,
        out float sunElevDeg,
        out float sunYawDeg,
        out float daylight01,
        out float twilightWarmth01,
        out Color sunColor,
        out float baseSunEnergy)
    {
        var ephemeris = CavernAtmosphereBlender.EvaluateDayNight(microTick);
        orbitRad = ephemeris.TimeOfDay01 * MathF.Tau;
        // DirectionalLight3D shines along -Z, so positive solar elevation pitches X negative.
        sunElevDeg = -ephemeris.SunElevationRad * (180.0f / MathF.PI);
        sunYawDeg = ephemeris.SunAzimuthRad * (180.0f / MathF.PI);
        daylight01 = ephemeris.Daylight01;
        twilightWarmth01 = ephemeris.TwilightWarmth01;

        Color nightMoonCol = new Color(0.28f, 0.38f, 0.66f);
        Color duskDawnCol = new Color(1.00f, 0.56f, 0.28f);
        Color goldenHourCol = new Color(0.99f, 0.80f, 0.54f);
        Color noonDayCol = new Color(0.98f, 0.95f, 0.89f);

        Color baseCol = nightMoonCol.Lerp(noonDayCol, daylight01);
        Color warmCol = duskDawnCol.Lerp(goldenHourCol, Math.Clamp(daylight01 * 1.25f, 0.0f, 1.0f));
        sunColor = baseCol.Lerp(warmCol, twilightWarmth01);

        baseSunEnergy = Mathf.Lerp(0.14f, 1.48f, daylight01) * (1.0f - twilightWarmth01 * 0.18f);
    }

    private static void ApplyDayNightSkyPalette(ProceduralSkyMaterial sky, float daylight01, float twilightWarmth01)
    {
        Color dayTop = new Color(0.20f, 0.42f, 0.80f);
        Color dayHorizon = new Color(0.58f, 0.73f, 0.92f);
        Color dayGround = new Color(0.68f, 0.78f, 0.88f);
        Color dayGroundBottom = new Color(0.38f, 0.46f, 0.54f);

        Color nightTop = new Color(0.03f, 0.05f, 0.12f);
        Color nightHorizon = new Color(0.08f, 0.12f, 0.24f);
        Color nightGround = new Color(0.05f, 0.07f, 0.14f);
        Color nightGroundBottom = new Color(0.03f, 0.04f, 0.08f);

        Color duskHorizon = new Color(0.94f, 0.54f, 0.34f);
        Color duskTop = new Color(0.24f, 0.26f, 0.48f);

        Color baseTop = nightTop.Lerp(dayTop, daylight01);
        Color baseHorizon = nightHorizon.Lerp(dayHorizon, daylight01);
        Color baseGround = nightGround.Lerp(dayGround, daylight01);
        Color baseBottom = nightGroundBottom.Lerp(dayGroundBottom, daylight01);

        sky.SkyTopColor = baseTop.Lerp(duskTop, twilightWarmth01 * 0.75f);
        sky.SkyHorizonColor = baseHorizon.Lerp(duskHorizon, twilightWarmth01 * 0.85f);
        sky.GroundHorizonColor = baseGround.Lerp(duskHorizon, twilightWarmth01 * 0.45f);
        sky.GroundBottomColor = baseBottom.Lerp(duskHorizon * 0.45f, twilightWarmth01 * 0.25f);
    }

    private void SyncDeterministicDayNight(
        ulong microTick,
        out float sunElevDeg,
        out float sunYawDeg,
        out Color sunCol,
        out float baseDayEnergy)
    {
        EvaluateDeterministicDayNight(
            microTick,
            out float orbitRad,
            out sunElevDeg,
            out sunYawDeg,
            out float daylight01,
            out float twilightWarmth01,
            out sunCol,
            out baseDayEnergy);

        _worldDayTimeRadians = orbitRad;
        _worldDaylight01 = daylight01;
        _worldTwilightWarmth01 = twilightWarmth01;
    }

    /// <summary>Updates the volumetric clouds, the solar day/night orbit, the surface atmosphere and the cloud dimming of the sun.</summary>
    private void UpdateCloudAtmosphere(double delta)
    {
        ulong microTick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;
        SyncDeterministicDayNight(
            microTick,
            out float sunElevDeg,
            out float sunYawDeg,
            out Color sunCol,
            out float baseDayEnergy);

        // Apply deterministic 60Hz solar elevation + azimuth + dusk/dawn color temperature (skipped rotation in headless/radial runs)
        if (_sunLight != null && !_isRadialHollowEarthMode)
        {
            if (DisplayServer.GetName() != "headless")
            {
                _sunLight.RotationDegrees = new Vector3(sunElevDeg, sunYawDeg, 0.0f);
            }
            _sunLight.LightColor = sunCol;
            _sunLight.LightEnergy = baseDayEnergy * _currentSurfaceSkyVisibility01;
            _sunLight.ShadowOpacity = Mathf.Lerp(0.22f, 1.0f, _worldDaylight01);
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
                // Cloud shadows now fall on the terrain where the clouds are (terrain shaders), so the global dimming is mild.
                _sunLight.LightEnergy = Mathf.Lerp(baseDayEnergy, baseDayEnergy * 0.55f, cloudOcclusion) * _currentSurfaceSkyVisibility01;
            }
        }
    }
}
