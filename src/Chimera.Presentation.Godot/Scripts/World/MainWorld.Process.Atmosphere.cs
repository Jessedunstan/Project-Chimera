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
        // Phase 14.1: Continuous Subterranean Atmosphere & Hero Lantern Fill (CavernAtmosphereBlender, 0B GC)
        if (_worldEnvironment?.Environment == null) return;

        var hPos = _cameraController != null ? _cameraController.HeroPosition : Vector3.Zero;
        ulong microTick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;
        SyncDeterministicDayNight(microTick, out _, out _, out _, out _);

        if (IsRadialHollowEarthActive)
        {
            ApplyRadialHollowEarthOverworldIsolation();
            UpdateRadialHollowDynamicAtmosphere(hPos, microTick);
            return;
        }

        float contSurfY = _stratigraphy != null
            ? _stratigraphy.GetContinuousSurfaceElevation(hPos.X, hPos.Z)
            : 60.0f;
        var cavAtmo = CavernAtmosphereBlender.Evaluate(hPos.Y, contSurfY, in _currentCavernBiomeBlend, microTick);
        _currentSurfaceSkyVisibility01 = 1.0f - cavAtmo.UndergroundFactor01;
        // The water reflects the sky only where the sky is open (no sky-coloured cave pools).
        _voxelPresentation?.SetWaterSkyVisibility(_currentSurfaceSkyVisibility01);
        _voxelPresentation?.SetCoprimeAmbientPhases(
            _coprimeAmbientScheduler.Torch.VisualPhase01,
            _coprimeAmbientScheduler.Campfire.VisualPhase01,
            _coprimeAmbientScheduler.Waterfall.VisualPhase01,
            _coprimeAmbientScheduler.CavernAmbience.VisualPhase01);

        UpdateHeroLanternLight(hPos, Vector3.Up, in cavAtmo, minEnergy: 0.0f);

        float humidity01 = SampleClimateHumidity01(hPos);
        var envNode = _worldEnvironment.Environment;
        envNode.SsilEnabled = true;
        envNode.SsrEnabled = true;

        if (cavAtmo.IsSubterraneanDominant)
            {
                envNode.BackgroundMode = global::Godot.Environment.BGMode.Color;
                envNode.BackgroundColor = new Color(cavAtmo.AmbientRgb.X * 0.30f, cavAtmo.AmbientRgb.Y * 0.30f, cavAtmo.AmbientRgb.Z * 0.30f, 1.0f);
                envNode.AmbientLightColor = new Color(cavAtmo.AmbientRgb.X, cavAtmo.AmbientRgb.Y, cavAtmo.AmbientRgb.Z, 1.0f);
                envNode.AmbientLightEnergy = cavAtmo.AmbientEnergy;
                envNode.AmbientLightSkyContribution = 1.0f; // underground value unchanged (Godot default)
                envNode.FogEnabled = true;
                envNode.FogLightColor = new Color(cavAtmo.FogRgb.X, cavAtmo.FogRgb.Y, cavAtmo.FogRgb.Z);
                envNode.FogDensity = cavAtmo.FogDensity;
                envNode.FogSkyAffect = 0.0f;
                envNode.VolumetricFogEnabled = true;
                envNode.VolumetricFogDensity = Mathf.Clamp(cavAtmo.FogDensity * 0.45f, 0.0035f, 0.015f);
                envNode.VolumetricFogAlbedo = envNode.FogLightColor;
                envNode.VolumetricFogAnisotropy = 0.25f;
                envNode.VolumetricFogSkyAffect = 0.0f;
                if (_horizonSkirtRenderer != null) _horizonSkirtRenderer.Visible = false;
                if (_cloudRenderer != null) _cloudRenderer.Visible = false;
                if (_sunLight != null) _sunLight.Visible = false;
                if (_apexEcologyPresenter != null) _apexEcologyPresenter.Visible = false;
            }
            else
            {
                envNode.BackgroundMode = global::Godot.Environment.BGMode.Sky;
                // Surface: the sun gives the contrast, the sky fills the shadows (P1-I) modulated by deterministic day/night.
                float surfaceAmbient = Mathf.Lerp(0.18f, 0.60f, _worldDaylight01);
                envNode.AmbientLightEnergy = Mathf.Lerp(surfaceAmbient, 0.55f, cavAtmo.UndergroundFactor01);
                // Shade light (P1-I): analytical Rayleigh + Mie sky scattering driven by solar zenith angle & climate humidity.
                if (envNode.Sky?.SkyMaterial is ProceduralSkyMaterial shadeSky)
                {
                    ApplyDayNightSkyPalette(shadeSky, _worldDaylight01, _worldTwilightWarmth01, _worldSunElevationRad, humidity01);
                    envNode.AmbientLightColor = shadeSky.SkyHorizonColor.Lerp(shadeSky.GroundHorizonColor, 0.5f);
                    envNode.AmbientLightSkyContribution = SurfaceLookSettings.Default.ShadeSkyLightShare;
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

                Color daySkyHorizon = (envNode.Sky?.SkyMaterial as ProceduralSkyMaterial)?.SkyHorizonColor
                    ?? new Color(0.58f, 0.73f, 0.92f);
                var env = _snapshotBuffer?.Current.Environment;
                float goldenFactor = Mathf.Clamp(_worldTwilightWarmth01 * 1.15f + (1.0f - _worldDaylight01) * 0.22f, 0.0f, 1.0f);
                float baseVolDensity = Mathf.Lerp(0.0018f, 0.0056f, humidity01) * Mathf.Lerp(0.78f, 1.32f, goldenFactor);
                float baseVolAniso = Mathf.Lerp(0.42f, 0.76f, _worldDaylight01 * (0.40f + 0.60f * goldenFactor));
                float baseVolSkyAffect = Mathf.Lerp(0.08f, 0.26f, humidity01) * (1.0f - 0.30f * _worldDaylight01);

                if (_autoCaptureAtmosfarProof || (_cameraController?.Camera?.GlobalPosition.Y ?? 0f) >= 120.0f)
                {
                    // High-altitude ATMOSFAR sky archipelago above cloud sea: crisp sunlit clarity modulated by day/night
                    Color highAltDayFog = new Color(0.74f, 0.85f, 0.96f);
                    envNode.FogEnabled = true;
                    envNode.FogLightColor = daySkyHorizon.Lerp(highAltDayFog, _worldDaylight01 * 0.65f);
                    envNode.FogDensity = 0.0009f;
                    envNode.FogSkyAffect = 0.12f;
                    envNode.VolumetricFogEnabled = !_autoCaptureAtmosfarProof;
                    envNode.VolumetricFogDensity = 0.0012f;
                    envNode.VolumetricFogAlbedo = envNode.FogLightColor;
                    envNode.VolumetricFogAnisotropy = baseVolAniso;
                    envNode.VolumetricFogSkyAffect = 0.08f;
                }
                else if (env.HasValue && env.Value.LethalCrushingRainActive)
                {
                    // Violent crushing downpour: dense dark slate storm fog (view distance drops to 18-24m)
                    envNode.FogEnabled = true;
                    envNode.FogLightColor = new Color(0.22f, 0.26f, 0.34f) * Mathf.Lerp(0.45f, 1.0f, _worldDaylight01);
                    envNode.FogDensity = 0.038f;
                    envNode.FogSkyAffect = 0.85f;
                    envNode.VolumetricFogEnabled = true;
                    envNode.VolumetricFogDensity = 0.018f;
                    envNode.VolumetricFogAlbedo = envNode.FogLightColor;
                    envNode.VolumetricFogAnisotropy = 0.35f;
                    envNode.VolumetricFogSkyAffect = 0.35f;
                }
                else if (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
                {
                    // Pre-flood accumulation storm: gray overcast fog
                    envNode.FogEnabled = true;
                    envNode.FogLightColor = new Color(0.42f, 0.48f, 0.58f) * Mathf.Lerp(0.45f, 1.0f, _worldDaylight01);
                    envNode.FogDensity = 0.012f;
                    envNode.FogSkyAffect = 0.60f;
                    envNode.VolumetricFogEnabled = true;
                    envNode.VolumetricFogDensity = 0.0095f;
                    envNode.VolumetricFogAlbedo = envNode.FogLightColor;
                    envNode.VolumetricFogAnisotropy = 0.44f;
                    envNode.VolumetricFogSkyAffect = 0.28f;
                }
                else if (_cameraController?.Mode == CameraMode.CommanderOrbit)
                {
                    float dist = _cameraController.CommanderDistance;
                    float density = Mathf.Clamp(0.0035f + (dist / 160.0f) * 0.0055f, 0.0030f, 0.0090f);
                    envNode.FogEnabled = true;
                    envNode.FogLightColor = daySkyHorizon.Lerp(new Color(0.70f, 0.80f, 0.90f), _worldDaylight01 * 0.45f);
                    envNode.FogDensity = density;
                    envNode.FogSkyAffect = 0.50f;
                    envNode.VolumetricFogEnabled = true;
                    envNode.VolumetricFogDensity = Mathf.Clamp(baseVolDensity * 0.85f, 0.0015f, 0.0050f);
                    envNode.VolumetricFogAlbedo = daySkyHorizon.Lerp(new Color(0.88f, 0.93f, 0.98f), 0.35f);
                    envNode.VolumetricFogAnisotropy = baseVolAniso;
                    envNode.VolumetricFogSkyAffect = baseVolSkyAffect;
                }
                else
                {
                    // Hero mode: aerial perspective toward the Rayleigh+Mie sky horizon colour (P1-I) + subtle sunlit god-ray haze.
                    envNode.FogEnabled = true;
                    envNode.FogLightColor = daySkyHorizon;
                    envNode.FogDensity = Mathf.Lerp(0.00028f, 0.00065f, humidity01);
                    envNode.FogSkyAffect = Mathf.Lerp(0.08f, 0.16f, humidity01);
                    envNode.VolumetricFogEnabled = true;
                    envNode.VolumetricFogDensity = baseVolDensity;
                    envNode.VolumetricFogAlbedo = daySkyHorizon.Lerp(new Color(0.95f, 0.96f, 0.99f), 0.28f);
                    envNode.VolumetricFogAnisotropy = baseVolAniso;
                    envNode.VolumetricFogSkyAffect = baseVolSkyAffect;
                }
            }
    }

    private void UpdateHeroLanternLight(Vector3 hPos, Vector3 localUp, in CavernAtmosphereDescriptor cavAtmo, float minEnergy)
    {
        if (_heroCavernLanternLight == null) return;
        float torchFlicker = 0.96f + 0.04f * _coprimeAmbientScheduler.Torch.VisualModulation01;
        float energy = MathF.Max(minEnergy, cavAtmo.LanternEnergy) * torchFlicker;
        _heroCavernLanternLight.Position = hPos + (localUp * 1.45f);
        _heroCavernLanternLight.LightColor = new Color(cavAtmo.LanternRgb.X, cavAtmo.LanternRgb.Y, cavAtmo.LanternRgb.Z);
        _heroCavernLanternLight.LightEnergy = energy;
        // A far-light rune torch in the backpack makes the carried light reach further (RuneEnchanting.LightRangeFactor).
        _heroLanternBaseRangeM = cavAtmo.LanternRangeMeters;
        _heroCavernLanternLight.OmniRange = cavAtmo.LanternRangeMeters * (_heroBackpackView == null ? 1f : RuneEnchanting.LightRangeFactor(_heroBackpackView, _runeSettings.FarLightFactor));
        _heroCavernLanternLight.Visible = energy > 0.02f;
    }

    private void UpdateRadialHollowDynamicAtmosphere(Vector3 hPos, ulong microTick)
    {
        if (_worldEnvironment?.Environment == null) return;

        var sc = _radialHollowConfig.SphereCenter;
        var playerS = new System.Numerics.Vector3(hPos.X, hPos.Y, hPos.Z);
        var offset = playerS - sc;
        float dist = offset.Length();
        var outwardDir = dist > 1e-4f ? offset / dist : -System.Numerics.Vector3.UnitY;
        float localInnerR = _radialHollowConfig.InnerRadius > 1.0f
            ? Chimera.Core.HollowEarthRadial.HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, outwardDir)
            : 42.0f;

        // Open interior cavern is exposed to the Dragon Sun; burrowing past localInnerR enters subterranean rock depth.
        const float pseudoSurfaceY = 60.0f;
        float rockDepthM = MathF.Max(0.0f, dist - localInnerR);
        var cavAtmo = CavernAtmosphereBlender.Evaluate(pseudoSurfaceY - rockDepthM, pseudoSurfaceY, in _currentCavernBiomeBlend, microTick);

        float pulse = _radialHollowSnapshot.PlayerSun.SolarPulse01;
        float sunDot = MathF.Max(0.0f, _radialHollowSnapshot.PlayerSun.SunDot);
        float sunExposure = Math.Clamp(0.35f + 0.65f * sunDot, 0.15f, 1.0f) * (1.0f - cavAtmo.UndergroundFactor01 * 0.80f);
        _currentSurfaceSkyVisibility01 = 1.0f - cavAtmo.UndergroundFactor01;

        Vector3 radialUp = new Vector3(-outwardDir.X, -outwardDir.Y, -outwardDir.Z);
        float shadowFillMin = rockDepthM > 1.5f ? 0.45f : MathF.Max(0.0f, (0.35f - sunDot) * 0.85f);
        UpdateHeroLanternLight(hPos, radialUp, in cavAtmo, minEnergy: shadowFillMin);

        var env = _worldEnvironment.Environment;
        env.BackgroundMode = global::Godot.Environment.BGMode.Color;
        Color openBg = new Color(0.05f + pulse * 0.015f, 0.11f + pulse * 0.020f, 0.18f + pulse * 0.025f, 1.0f);
        Color deepBg = new Color(cavAtmo.AmbientRgb.X * 0.30f, cavAtmo.AmbientRgb.Y * 0.30f, cavAtmo.AmbientRgb.Z * 0.30f, 1.0f);
        env.BackgroundColor = openBg.Lerp(deepBg, cavAtmo.UndergroundFactor01);

        env.AmbientLightSource = global::Godot.Environment.AmbientSource.Color;
        Color openAmb = new Color(0.24f + pulse * 0.06f, 0.44f + pulse * 0.06f, 0.50f + pulse * 0.05f, 1.0f);
        Color deepAmb = new Color(cavAtmo.AmbientRgb.X, cavAtmo.AmbientRgb.Y, cavAtmo.AmbientRgb.Z, 1.0f);
        env.AmbientLightColor = openAmb.Lerp(deepAmb, cavAtmo.UndergroundFactor01);
        env.AmbientLightEnergy = Mathf.Lerp(0.34f + pulse * 0.08f, cavAtmo.AmbientEnergy, cavAtmo.UndergroundFactor01) * (0.85f + 0.15f * sunExposure);
        env.AmbientLightSkyContribution = 0.0f;

        env.FogEnabled = true;
        Color openFog = new Color(0.14f + pulse * 0.03f, 0.28f + pulse * 0.04f, 0.34f + pulse * 0.04f, 1.0f);
        Color deepFog = new Color(cavAtmo.FogRgb.X, cavAtmo.FogRgb.Y, cavAtmo.FogRgb.Z, 1.0f);
        env.FogLightColor = openFog.Lerp(deepFog, cavAtmo.UndergroundFactor01);
        float baseFogDensity = _radialHollowConfig.InnerRadius > 160.0f ? 0.0052f : 0.0080f;
        env.FogDensity = Mathf.Lerp(baseFogDensity, MathF.Max(baseFogDensity, cavAtmo.FogDensity), cavAtmo.UndergroundFactor01);
        env.FogSkyAffect = 0.50f;
        env.VolumetricFogEnabled = true;
        env.VolumetricFogDensity = Mathf.Lerp(0.0028f, 0.010f, cavAtmo.UndergroundFactor01);
        env.VolumetricFogAlbedo = env.FogLightColor;
        env.VolumetricFogAnisotropy = 0.35f;
        env.VolumetricFogSkyAffect = 0.15f;
        env.GlowEnabled = true;
        env.GlowIntensity = 0.35f;
        env.GlowBloom = 0.14f;
        env.GlowHdrThreshold = 1.15f;
    }

    private float _worldDayTimeRadians;
    private float _worldDaylight01 = 1.0f;
    private float _worldTwilightWarmth01;
    private float _worldSunElevationRad = 0.85f;

    /// <summary>Live deterministic surface daylight [0..1] (0 = midnight, 1 = solar noon), synced with microTick.</summary>
    public float Daylight01 => _worldDaylight01;

    /// <summary>Live deterministic horizon dawn/dusk twilight warmth [0..1], synced with microTick.</summary>
    public float TwilightWarmth01 => _worldTwilightWarmth01;

    /// <summary>Live deterministic solar orbit angle in radians [0..2*PI), synced with microTick.</summary>
    public float WorldDayTimeRadians => _worldDayTimeRadians;

    private float SampleClimateHumidity01(Vector3 worldPos)
    {
        float rawHumidity = 0.48f;
        if (_orographicWeatherEngine != null)
        {
            lock (_orographicWeatherLock)
            {
                rawHumidity = _orographicWeatherEngine.GetCell(8, 2, 8).RelativeHumidity;
            }
        }
        float steppeAridity = AlpineSurfaceClimate.SteppeAridity01(_config.Seed, worldPos.X, worldPos.Z);
        return Mathf.Clamp(rawHumidity * (1.0f - 0.35f * steppeAridity), 0.08f, 1.0f);
    }

    /// <summary>
    /// Analytical Rayleigh + Mie solar transmittance for RGB wavelengths (680nm, 550nm, 440nm)
    /// from solar elevation angle and aerosol humidity (0B GC).
    /// </summary>
    private static Color EvaluateRayleighMieSolarTransmittance(float sunElevationRad, float humidity01)
    {
        float mu = Math.Clamp(MathF.Sin(sunElevationRad), 0.0f, 1.0f);
        float airMass = 1.0f / MathF.Sqrt((mu * mu) + 0.028f);
        float betaMie = 0.022f * (0.55f + 0.95f * Math.Clamp(humidity01, 0.0f, 1.0f));
        float tr = MathF.Exp(-((0.052f + betaMie) * airMass));
        float tg = MathF.Exp(-((0.125f + betaMie) * airMass));
        float tb = MathF.Exp(-((0.310f + betaMie) * airMass));
        return new Color(tr, tg, tb, 1.0f);
    }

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
        => EvaluateDeterministicDayNight(
            microTick,
            out orbitRad,
            out sunElevDeg,
            out sunYawDeg,
            out _,
            out daylight01,
            out twilightWarmth01,
            out sunColor,
            out baseSunEnergy);

    private static void EvaluateDeterministicDayNight(
        ulong microTick,
        out float orbitRad,
        out float sunElevDeg,
        out float sunYawDeg,
        out float sunElevRad,
        out float daylight01,
        out float twilightWarmth01,
        out Color sunColor,
        out float baseSunEnergy)
    {
        var ephemeris = CavernAtmosphereBlender.EvaluateDayNight(microTick);
        orbitRad = ephemeris.TimeOfDay01 * MathF.Tau;
        sunElevRad = ephemeris.SunElevationRad;
        // DirectionalLight3D shines along -Z, so positive solar elevation pitches X negative.
        sunElevDeg = -ephemeris.SunElevationRad * (180.0f / MathF.PI);
        sunYawDeg = ephemeris.SunAzimuthRad * (180.0f / MathF.PI);
        daylight01 = ephemeris.Daylight01;
        twilightWarmth01 = ephemeris.TwilightWarmth01;

        Color rayleighTrans = EvaluateRayleighMieSolarTransmittance(sunElevRad, humidity01: 0.48f);
        Color nightMoonCol = new Color(0.28f, 0.38f, 0.66f);
        Color dayScatteredCol = new Color(
            Mathf.Clamp(rayleighTrans.R * 1.08f, 0.35f, 1.02f),
            Mathf.Clamp(rayleighTrans.G * 1.12f, 0.28f, 0.97f),
            Mathf.Clamp(rayleighTrans.B * 1.24f, 0.16f, 0.92f));
        Color duskDawnCol = new Color(1.00f, 0.56f, 0.28f);

        Color baseCol = nightMoonCol.Lerp(dayScatteredCol, daylight01);
        sunColor = baseCol.Lerp(duskDawnCol, twilightWarmth01 * 0.70f);

        baseSunEnergy = Mathf.Lerp(0.14f, 1.48f, daylight01) * (1.0f - twilightWarmth01 * 0.18f);
    }

    private static void ApplyDayNightSkyPalette(
        ProceduralSkyMaterial sky,
        float daylight01,
        float twilightWarmth01,
        float sunElevationRad,
        float humidity01)
    {
        Color rayleighTrans = EvaluateRayleighMieSolarTransmittance(sunElevationRad, humidity01);
        float mieHaze = Math.Clamp(humidity01, 0.0f, 1.0f);

        Color dayTop = new Color(
            0.16f + 0.08f * mieHaze,
            0.39f + 0.07f * mieHaze,
            0.82f - 0.04f * mieHaze);
        Color mieHorizonGlow = new Color(
            Mathf.Clamp(0.54f + 0.26f * rayleighTrans.R + 0.06f * mieHaze, 0.25f, 0.96f),
            Mathf.Clamp(0.66f + 0.14f * rayleighTrans.G + 0.04f * mieHaze, 0.25f, 0.92f),
            Mathf.Clamp(0.84f + 0.08f * rayleighTrans.B, 0.28f, 0.95f));
        Color dayGround = mieHorizonGlow.Lerp(new Color(0.68f, 0.78f, 0.88f), 0.45f);
        Color dayGroundBottom = new Color(0.36f, 0.45f, 0.54f);

        Color nightTop = new Color(0.025f, 0.045f, 0.115f);
        Color nightHorizon = new Color(0.07f, 0.11f, 0.22f);
        Color nightGround = new Color(0.045f, 0.065f, 0.135f);
        Color nightGroundBottom = new Color(0.025f, 0.035f, 0.075f);

        Color duskHorizon = new Color(0.95f, 0.53f, 0.31f).Lerp(rayleighTrans, 0.25f);
        Color duskTop = new Color(0.22f, 0.24f, 0.46f);

        Color baseTop = nightTop.Lerp(dayTop, daylight01);
        Color baseHorizon = nightHorizon.Lerp(mieHorizonGlow, daylight01);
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
            out float sunElevRad,
            out float daylight01,
            out float twilightWarmth01,
            out sunCol,
            out baseDayEnergy);

        _worldDayTimeRadians = orbitRad;
        _worldDaylight01 = daylight01;
        _worldTwilightWarmth01 = twilightWarmth01;
        _worldSunElevationRad = sunElevRad;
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

        // Explicit radial-sky/sunlight exception: Hollow Earth is lit radially by the central Dragon Sun,
        // so Overworld Cartesian directional sun/clouds/horizon skirt are skipped when in Hollow Earth.
        if (IsRadialHollowEarthActive)
        {
            return;
        }

        // Apply deterministic 60Hz solar elevation + azimuth + dusk/dawn color temperature (skipped rotation in headless runs)
        if (_sunLight != null)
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
            Vector3 sunDir = (_sunLight != null && DisplayServer.GetName() != "headless")
                ? _sunLight.GlobalTransform.Basis.Z
                : Basis.FromEuler(new Vector3(Mathf.DegToRad(sunElevDeg), Mathf.DegToRad(sunYawDeg), 0.0f)).Z;
            Color ambientCol = _worldEnvironment?.Environment?.AmbientLightColor ?? new Color(0.35f, 0.42f, 0.55f);
            float effectiveSunEnergy = baseDayEnergy * _currentSurfaceSkyVisibility01;
            _cloudRenderer.UpdateAtmosphere(in weatherCell, camPos, sunDir, sunCol, ambientCol, (float)delta, effectiveSunEnergy);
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
