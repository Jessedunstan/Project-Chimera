using System;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Anatomy;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Weather-coupled Spectral Ocean Waves, Deep Abyssal Marine Ecology, Hero wave-riding buoyancy,
/// and /ocean + /creatures inspection commands.
/// Consumes SliderIds 1140..1151 and live AtmosphericWeatherEngine telemetry.
/// </summary>
public partial class MainWorld
{
    private readonly SpectralOceanField _spectralOceanField = new();
    private readonly MarineEcologyEngine _marineEcology = new(64);
    private readonly MarineCreatureRenderState[][] _marineSnapshotBuffers =
    {
        new MarineCreatureRenderState[16],
        new MarineCreatureRenderState[16]
    };
    private int _marineSnapshotBufIdx;
    private MarineCreaturePresenter? _marineCreaturePresenter;
    private readonly OceanVesselEngine _oceanVesselEngine = new();
    private OceanVesselPresenter? _oceanVesselPresenter;
    private readonly HydrothermalVentEngine _hydrothermalVents = new();
    private readonly BoidSchoolEngine _boidSchool = new();
    private readonly BestiaryLoreLensEngine _bestiaryLoreLens = new();
    private SVector3 _oceanAnchorOrigin;
    private ulong _oceanLastSimTick;

    private void InitializeSpectralOcean()
    {
        UpdateSpectralOceanFromWeatherLocked();
        var oceanOrigin = ResolveOceanVantageSpawn() ?? new Vector3(_shelterCenterPos.X + 48f, _config.WaterSeaLevelY, _shelterCenterPos.Z + 48f);
        _oceanAnchorOrigin = new SVector3(oceanOrigin.X, _config.WaterSeaLevelY, oceanOrigin.Z);
        _marineEcology.SpawnDefaultMarineEcosystem(
            _oceanAnchorOrigin,
            _config.WaterSeaLevelY,
            _config.Seed);
        _hydrothermalVents.SpawnDefaultVents(_oceanAnchorOrigin, _config.WaterSeaLevelY, _config.Seed);
        _boidSchool.SpawnSchool(_oceanAnchorOrigin, _config.WaterSeaLevelY, _config.Seed, 128);
        _marineCreaturePresenter = new MarineCreaturePresenter { Name = "MarineCreaturePresenter" };
        AddChild(_marineCreaturePresenter);
        _oceanVesselPresenter = new OceanVesselPresenter { Name = "OceanVesselPresenter" };
        AddChild(_oceanVesselPresenter);
    }

    private MarineCreatureRenderState[] StepMarineEcologyAndCopy(ulong microTick)
    {
        float scale = _commandLineSliderBank.GetSliderValue(SliderId.CreatureAllometricScale);
        float biolum = _commandLineSliderBank.GetSliderValue(SliderId.MarineBioluminescenceDensity);
        _marineEcology.StepMicroTick(microTick, _config.WaterSeaLevelY, scale, biolum);

        _marineSnapshotBufIdx ^= 1;
        var buf = _marineSnapshotBuffers[_marineSnapshotBufIdx];
        _marineEcology.ProjectRenderStates(buf, _config.WaterSeaLevelY, scale, biolum, out _);
        return buf;
    }

    private EnvironmentalRenderState StepSpectralOceanAndEnrichEnv(ulong microTick, in EnvironmentalRenderState baseEnv)
    {
        _oceanLastSimTick = microTick;
        UpdateSpectralOceanFromWeatherLocked();
        var p = _spectralOceanField.CurrentParameters;
        return baseEnv with
        {
            WindVelocityX = p.WindDirection.X * p.WindSpeedMs,
            WindVelocityZ = p.WindDirection.Y * p.WindSpeedMs,
            OceanSwellAmplitude = p.SwellAmplitudeM,
            OceanWaveSteepness = p.Steepness01,
            OceanRogueIntensity = p.RogueSolitonAmplitudeM
        };
    }

    private void UpdateSpectralOceanFromWeatherLocked()
    {
        SVector3 wind = new(2.5f, 0f, 0f);
        float pressure = SpectralOceanField.StandardSeaLevelPressureHPa;
        float rain01 = 0f;

        if (_orographicWeatherEngine != null)
        {
            lock (_orographicWeatherLock)
            {
                ref readonly var cell = ref _orographicWeatherEngine.GetCell(8, 1, 8);
                wind = cell.WindVelocity;
                pressure = cell.PressureHPa;
                rain01 = Math.Clamp(cell.PrecipitationRateMmHr / 25.0f, 0f, 1f);
            }
        }

        float fetchKm = _commandLineSliderBank.GetSliderValue(SliderId.OceanWindFetchKm);
        float steepness = _commandLineSliderBank.GetSliderValue(SliderId.OceanWaveSteepness);
        float swellMult = _commandLineSliderBank.GetSliderValue(SliderId.OceanSwellAmplitude);
        float rogue = _commandLineSliderBank.GetSliderValue(SliderId.OceanRogueSolitonIntensity);
        float shoal = _commandLineSliderBank.GetSliderValue(SliderId.OceanShoreShoalingFactor);

        _spectralOceanField.UpdateFromWeather(
            wind,
            pressure,
            rain01,
            fetchKm,
            steepness,
            swellMult,
            rogue,
            shoal);
    }

    private void UpdateOceanShaders()
    {
        if (_snapshotBuffer == null) return;
        if (_marineCreaturePresenter != null && _marineCreaturePresenter.SnapshotBuffer == null)
        {
            _marineCreaturePresenter.SnapshotBuffer = _snapshotBuffer;
        }
        var snap = _snapshotBuffer.Current;
        var env = snap.Environment;
        float simTime = snap.MicroTickIndex * SimulationConstants.FixedMicroDeltaTime;
        Vector2 windDir = new(env.WindVelocityX, env.WindVelocityZ);
        if (windDir.LengthSquared() > 1e-4f) windDir = windDir.Normalized();
        else windDir = new Vector2(1.0f, 0.0f);

        float stormWetness01 = Math.Clamp(env.OceanWaveSteepness * 0.65f + (env.OceanSwellAmplitude > 1.2f ? 0.35f : 0f), 0f, 1f);

        _voxelPresentation?.SetOceanWaveUniforms(
            simTime,
            _config.WaterSeaLevelY,
            windDir,
            env.OceanSwellAmplitude,
            env.OceanWaveSteepness,
            env.OceanRogueIntensity,
            stormWetness01);

        _horizonSkirtRenderer?.SetOceanWaveUniforms(
            simTime,
            windDir,
            env.OceanSwellAmplitude,
            env.OceanWaveSteepness,
            env.OceanRogueIntensity,
            stormWetness01);

        _oceanVesselPresenter?.UpdateVessel(in _oceanVesselEngine.State);
        _marineCreaturePresenter?.ApplyHydrothermalVents(_hydrothermalVents.Vents);
        _marineCreaturePresenter?.ApplyBoids(_boidSchool.Boids);
    }

    private void StepHeroOceanWaveBuoyancy()
    {
        _hydrothermalVents.StepMicroTick(_oceanLastSimTick);
        _boidSchool.StepMicroTick(_oceanLastSimTick, _oceanAnchorOrigin, _heroKinematicBody.Position, _config.WaterSeaLevelY);

        if (_oceanVesselEngine.State.Kind != OceanVesselKind.None && _oceanVesselEngine.State.IsPiloted)
        {
            float throttle = (Input.IsKeyPressed(Key.W) ? 1f : 0f) - (Input.IsKeyPressed(Key.S) ? 1f : 0f);
            float steer = (Input.IsKeyPressed(Key.A) ? 1f : 0f) - (Input.IsKeyPressed(Key.D) ? 1f : 0f);
            float dive = (Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.C) ? 1f : 0f) - (Input.IsKeyPressed(Key.Space) ? 1f : 0f);
            _oceanVesselEngine.StepMicroTick(_oceanLastSimTick, _spectralOceanField, _config.WaterSeaLevelY, throttle, steer, dive);
            _heroKinematicBody.Position = _oceanVesselEngine.State.Position + new SVector3(0f, 0.9f, 0f);
            _heroKinematicBody.Velocity = _oceanVesselEngine.State.Velocity;
            if (_oceanVesselEngine.ProtectsOccupantFromPressure)
            {
                _heroSubmersion.BreathRemainingSeconds = _heroSubmersion.MaxBreathSeconds;
                _heroSubmersion.IsUnderCrushPressure = false;
            }
            return;
        }

        if (!_heroKinematicBody.InFluid || _heroKinematicBody.InMagma || _voxelWorld == null) return;
        float seaY = _config.WaterSeaLevelY;
        float posY = _heroKinematicBody.Position.Y;
        if (MathF.Abs(posY - seaY) > 12.0f) return;

        int hx = (int)MathF.Floor(_heroKinematicBody.Position.X);
        int hy = (int)MathF.Floor(posY);
        int hz = (int)MathF.Floor(_heroKinematicBody.Position.Z);
        if (_voxelWorld.IsUnderSolidRoof(hx, hy, hz, maxScanDistance: 32)) return;

        float seabedY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(hx, hz) : seaY - 24f;
        float depth = MathF.Max(1.0f, seaY - seabedY);
        var sample = _spectralOceanField.SampleSurface(
            _heroKinematicBody.Position.X,
            _heroKinematicBody.Position.Z,
            _oceanLastSimTick,
            depth,
            isUnderRoof: false);

        float targetSurfaceY = seaY + sample.Displacement.Y;
        float immersion = targetSurfaceY - posY;
        if (immersion > -0.25f && immersion < 2.5f)
        {
            float bobImpulse = Math.Clamp(sample.OrbitalVelocity.Y * 0.25f + immersion * 1.4f, -4.0f, 6.0f);
            _heroKinematicBody.Velocity = new SVector3(
                _heroKinematicBody.Velocity.X + sample.OrbitalVelocity.X * 0.015f,
                _heroKinematicBody.Velocity.Y + bobImpulse * SimulationConstants.FixedMicroDeltaTime,
                _heroKinematicBody.Velocity.Z + sample.OrbitalVelocity.Z * 0.015f);
        }
    }

    private Vector3? ResolveOceanVantageSpawn()
    {
        float seaY = _config.WaterSeaLevelY;
        if (_stratigraphy == null) return new Vector3(_shelterCenterPos.X, seaY + 2f, _shelterCenterPos.Z);

        // Find the nearest shoreline/ocean basin around shelter within 450m
        for (int r = 16; r <= 480; r += 16)
        {
            for (int a = 0; a < 16; a++)
            {
                float ang = a * (MathF.PI * 2f / 16f);
                int wx = (int)(_shelterCenterPos.X + MathF.Cos(ang) * r);
                int wz = (int)(_shelterCenterPos.Z + MathF.Sin(ang) * r);
                int elev = _stratigraphy.GetSurfaceElevation(wx, wz);
                if (elev <= seaY - 4)
                {
                    return new Vector3(wx + 0.5f, seaY + 3.0f, wz + 0.5f);
                }
            }
        }
        return new Vector3(_shelterCenterPos.X + 48f, seaY + 3.0f, _shelterCenterPos.Z + 48f);
    }

    private void InjectOceanWindAndPressure(float windX, float windZ, float pressureHPa, float rainMmHr)
    {
        if (_orographicWeatherEngine == null) return;
        lock (_orographicWeatherLock)
        {
            for (int y = 0; y < _orographicWeatherEngine.DimY; y++)
            {
                for (int z = 0; z < _orographicWeatherEngine.DimZ; z++)
                {
                    for (int x = 0; x < _orographicWeatherEngine.DimX; x++)
                    {
                        ref var cell = ref _orographicWeatherEngine.GetCell(x, y, z);
                        cell.WindVelocity = new SVector3(windX, cell.WindVelocity.Y, windZ);
                        cell.PressureHPa = pressureHPa;
                        cell.PrecipitationRateMmHr = rainMmHr;
                    }
                }
            }
        }
    }

    private bool TryHandleOceanCommand(string verb, string[] parts)
    {
        if (verb is "/creatures" or "creatures")
        {
            return HandleCreaturesInspectionCommand(parts);
        }

        if (verb is "/scan" or "scan")
        {
            return HandleBestiaryLoreLensCommand();
        }

        if (verb is "/codex" or "codex")
        {
            return HandleCodexCommand();
        }

        if (verb is "/soundinghorn" or "soundinghorn")
        {
            return HandleRuneSonarCommand();
        }

        if (verb is not ("/ocean" or "ocean")) return false;

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "calm":
                InjectOceanWindAndPressure(2.0f, 0.5f, 1015.0f, 0.0f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanSwellAmplitude, 0.4f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanWaveSteepness, 0.25f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanRogueSolitonIntensity, 0.0f);
                _commandChat?.AddLogMessage("[color=#4fc3f7]🌊 Ocean set to CALM (2.1 m/s breeze, 1015 hPa).[/color]");
                break;

            case "storm":
                InjectOceanWindAndPressure(24.0f, 8.0f, 968.0f, 22.0f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanWindFetchKm, 35.0f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanSwellAmplitude, 2.2f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanWaveSteepness, 0.78f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanRogueSolitonIntensity, 0.25f);
                _commandChat?.AddLogMessage("[color=#4fc3f7]⛈️ Ocean STORM active (25.3 m/s gale, 968 hPa low pressure, heavy swells + whitecaps).[/color]");
                break;

            case "rogue":
                InjectOceanWindAndPressure(28.0f, 10.0f, 956.0f, 28.0f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanWindFetchKm, 45.0f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanSwellAmplitude, 3.0f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanWaveSteepness, 0.85f);
                _commandLineSliderBank.SetSliderValue(SliderId.OceanRogueSolitonIntensity, 0.90f);
                _commandChat?.AddLogMessage("[color=#ff8a65]🌊⚠️ ROGUE SOLITON SWELL active (29.7 m/s cyclone, traveling KdV sech² crest!).[/color]");
                break;

            case "wind":
                if (parts.Length > 2 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float spd))
                {
                    spd = Math.Clamp(spd, 0.0f, 60.0f);
                    float pressure = Math.Clamp(1013.25f - spd * 1.4f, 940.0f, 1020.0f);
                    InjectOceanWindAndPressure(spd * 0.94f, spd * 0.34f, pressure, spd > 15f ? 15f : 0f);
                    _commandChat?.AddLogMessage($"[color=#4fc3f7]💨 Wind set to {spd:F1} m/s ({pressure:F0} hPa) — wave height coupled via SpectralOceanField.[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage: /ocean wind <m/s>[/color]");
                }
                break;

            case "go":
            case "visit":
                var oceanPos = ResolveOceanVantageSpawn();
                if (oceanPos.HasValue)
                {
                    TeleportHero(oceanPos.Value);
                    _commandChat?.AddLogMessage($"[color=#4fc3f7]🌊 Teleported to open water vantage ({oceanPos.Value.X:F0}, {oceanPos.Value.Y:F0}, {oceanPos.Value.Z:F0}).[/color]");
                }
                break;

            case "dive":
            case "abyss":
                var diveBase = ResolveOceanVantageSpawn() ?? _shelterCenterPos;
                float diveY = _config.WaterSeaLevelY - 45.0f;
                TeleportHero(new Vector3(diveBase.X, diveY, diveBase.Z));
                _commandChat?.AddLogMessage($"[color=#26c6da]🤿 Deep Abyss Dive:[/color] Descending to 45m depth ({FluidSubmersionState.ComputeHydrostaticPressureMPa(45f):F2} MPa) with live Reef Rays, Abyssal Anglers, Leviathans & Trench Crabs!");
                break;

            case "creatures":
            case "fauna":
                var marine = _snapshotBuffer?.Current.MarineCreatures;
                int mCount = marine?.Count ?? 0;
                _commandChat?.AddLogMessage($"[color=#26c6da]🦈 Marine Ecology:[/color] {mCount} active depth-stratified rigged creatures (ReefMantaRay, AbyssalAngler, AbyssalLeviathan, ArmoredTrenchCrab).");
                break;

            case "boat":
                var boatPos = ResolveOceanVantageSpawn() ?? _shelterCenterPos;
                _oceanVesselEngine.SpawnVessel(OceanVesselKind.WoodenBoat, new SVector3(boatPos.X, _config.WaterSeaLevelY, boatPos.Z));
                TeleportHero(new Vector3(boatPos.X, _config.WaterSeaLevelY + 1.0f, boatPos.Z));
                SetRidingThirdPersonCamera(true);
                _commandChat?.AddLogMessage("[color=#ffb74d]⛵ Wooden Boat launched (3rd-person camera)![/color] Steer with WASD; type `/ocean exit` to disembark.");
                break;

            case "sub":
            case "bathyscaphe":
                var subPos = ResolveOceanVantageSpawn() ?? _shelterCenterPos;
                _oceanVesselEngine.SpawnVessel(OceanVesselKind.DwarvenBathyscaphe, new SVector3(subPos.X, _config.WaterSeaLevelY - 2.0f, subPos.Z));
                TeleportHero(new Vector3(subPos.X, _config.WaterSeaLevelY - 1.0f, subPos.Z));
                SetRidingThirdPersonCamera(true);
                _commandChat?.AddLogMessage("[color=#4fc3f7]🤿 Dwarven Bathyscaphe launched (3rd-person camera)![/color] WASD to pilot, Ctrl/Space to dive/surface (rated 6.50 MPa / ~630m). Type `/ocean exit` to disembark.");
                break;

            case "ballast":
                if (parts.Length > 2 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float targetD))
                {
                    _oceanVesselEngine.State.BallastDepthMeters = Math.Clamp(targetD, 0.0f, 650.0f);
                    _commandChat?.AddLogMessage($"[color=#4fc3f7]⚙️ Bathyscaphe ballast set to {targetD:F1}m.[/color]");
                }
                break;

            case "exit":
                _oceanVesselEngine.SetPiloted(false);
                SetRidingThirdPersonCamera(false);
                _commandChat?.AddLogMessage("[color=#ffd54f]Disembarked ocean vessel (1st-person camera).[/color]");
                break;

            case "vents":
                if (_hydrothermalVents.VentCount > 0)
                {
                    var v0 = _hydrothermalVents.Vents[0];
                    TeleportHero(new Vector3(v0.BasePosition.X + 4f, v0.BasePosition.Y + 3f, v0.BasePosition.Z + 4f));
                    _commandChat?.AddLogMessage($"[color=#ff8a65]🌋 Hydrothermal Vents:[/color] {_hydrothermalVents.VentCount} active black smokers ({v0.CoreTemperatureKelvin:F0}K, {v0.AccumulatedSulfideOreKg:F2}kg sulfide precipitated). Type `/ocean harvest` to collect ore.");
                }
                break;

            case "harvest":
                if (_hydrothermalVents.TryHarvestNearestVent(_heroKinematicBody.Position, 16.0f, out var matId, out float kg))
                {
                    _commandChat?.AddLogMessage($"[color=#ffd54f]⛏️ Vent Harvest:[/color] Extracted {kg:F2} kg of {matId} from the black smoker chimney!");
                }
                else
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]⛏️ Vent Harvest:[/color] Move within 16m of an active vent (`/ocean vents`) with precipitated ore.");
                }
                break;

            case "boids":
                _commandChat?.AddLogMessage($"[color=#4fc3f7]🐟 Marine Boid School:[/color] {_boidSchool.BoidCount} active Reef Fish & Abyssal Krill rendered via 1-draw-call MultiMesh.");
                break;

            case "light":
            case "lights":
                if (_oceanVesselPresenter != null)
                {
                    _oceanVesselPresenter.FloodlightEnabled = !_oceanVesselPresenter.FloodlightEnabled;
                    _commandChat?.AddLogMessage($"[color=#80e5ff]💡 Bathyscaphe Rune-Quartz Floodlight:[/color] {(_oceanVesselPresenter.FloodlightEnabled ? "ON" : "OFF")}");
                }
                break;

            case "status":
            default:
                UpdateSpectralOceanFromWeatherLocked();
                var p = _spectralOceanField.CurrentParameters;
                _commandChat?.AddLogMessage(
                    $"[color=#4fc3f7]🌊 Ocean State:[/color] Wind={p.WindSpeedMs:F1}m/s | Hs={p.SignificantWaveHeightM:F2}m | SwellAmp={p.SwellAmplitudeM:F2}m | Steepness={p.Steepness01:F2} | Rogue={p.RogueSolitonAmplitudeM:F2}m | Fetch={_commandLineSliderBank.GetSliderValue(SliderId.OceanWindFetchKm):F1}km");
                break;
        }
        return true;
    }

    private bool HandleCreaturesInspectionCommand(string[] parts)
    {
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "criteria";
        if (sub == "criteria")
        {
            var all = BasicCreatureRigCatalog.AllBlueprints;
            int validCount = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (CreatureRigCriteriaValidator.Validate(in all[i]).IsValid) validCount++;
            }
            _commandChat?.AddLogMessage($"[color=#80cbc4]🧬 Creature Rig Criteria:[/color] {validCount}/{all.Length} foundational archetypes pass all 12 mandatory rules (Bones, Tendons, RigSockets, Decapitation, DF Tissue, Sliders 1148-1151). Type `/creatures inspect <slug>` to view details.");
            return true;
        }

        if (sub == "inspect" && parts.Length > 2)
        {
            string query = parts[2].ToLowerInvariant();
            var all = BasicCreatureRigCatalog.AllBlueprints;
            for (int i = 0; i < all.Length; i++)
            {
                ref readonly var bp = ref all[i];
                if (bp.AssetId.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    bp.SpeciesId.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    float scale = _commandLineSliderBank.GetSliderValue(SliderId.CreatureAllometricScale);
                    float elast = _commandLineSliderBank.GetSliderValue(SliderId.CreatureTendonElasticity);
                    float shear = _commandLineSliderBank.GetSliderValue(SliderId.CreatureDecapitationShearMultiplier);
                    var scaled = CreatureRigCriteriaValidator.EvaluateScaledRig(in bp, scale, elast, shear);
                    _commandChat?.AddLogMessage(
                        $"[color=#80cbc4]🦴 {bp.AssetId}[/color] ({bp.SpeciesId}): Bones={bp.Bones.Length}, Tendons={bp.Tendons.Length}, Sockets={bp.Sockets.Length}, Decap/SeverPts={bp.SeverPoints.Length} | Mass={scaled.ScaledMassKg:F1}kg, Kleiber={scaled.KleiberMetabolicPowerW:F1}W, NeckShear={scaled.EffectivePrimaryDecapitationShearKPa:F0}kPa");
                    return true;
                }
            }
            _commandChat?.AddLogMessage($"[color=#ffeb3b]No creature rig matching '{query}'.[/color]");
            return true;
        }

        return false;
    }

    private bool HandleBestiaryLoreLensCommand()
    {
        var list = _snapshotBuffer?.Current.MarineCreatures;
        if (list == null || list.Count == 0)
        {
            _commandChat?.AddLogMessage("[color=#ffeb3b]🔮 Bestiary Lore-Lens: No marine creatures within lore-lens range.[/color]");
            return true;
        }

        Span<MarineCreatureRenderState> span = list.Count <= 32
            ? stackalloc MarineCreatureRenderState[list.Count]
            : new MarineCreatureRenderState[list.Count];
        for (int i = 0; i < list.Count; i++) span[i] = list[i];

        if (_bestiaryLoreLens.TryScanNearest(_heroKinematicBody.Position, span, 120.0f, out var entry, out bool newlyDiscovered))
        {
            string tag = newlyDiscovered ? "NEW DISCOVERY" : "UPDATED";
            _commandChat?.AddLogMessage(
                $"[color=#26c6da]🔮 Bestiary Lore-Lens [{tag}]:[/color] {entry.DisplayName} (`{entry.CanonicalAssetId}`) | Depth={entry.RecordedDepthMeters:F1}m | Mass={entry.BaseMassKg:F0}kg | Bones={entry.BoneCount}, Tendons={entry.TendonCount}, SeverPts={entry.SeverPointCount} | Codex={_bestiaryLoreLens.DiscoveredCount}/{BasicCreatureRigCatalog.AllBlueprints.Length}");
        }
        else
        {
            _commandChat?.AddLogMessage("[color=#ffeb3b]🔮 Bestiary Lore-Lens: Move within 120m of a marine creature (try `/ocean dive`).[/color]");
        }
        return true;
    }

    private bool HandleCodexCommand()
    {
        if (_bestiaryLoreLens.DiscoveredCount == 0)
        {
            _commandChat?.AddLogMessage("[color=#80cbc4]📘 Marine Discovery Codex:[/color] Empty. Use `/scan` near marine life to catalog species.");
            return true;
        }

        foreach (var kv in _bestiaryLoreLens.Discovered)
        {
            var e = kv.Value;
            _commandChat?.AddLogMessage($"[color=#80cbc4]📘 {e.DisplayName}[/color] (`{e.CanonicalAssetId}`) — Depth {e.RecordedDepthMeters:F1}m, {e.BoneCount} bones, {e.TendonCount} tendons");
        }
        return true;
    }

    private bool HandleRuneSonarCommand()
    {
        var origin = _heroKinematicBody.Position;
        float depth = MathF.Max(0f, _config.WaterSeaLevelY - origin.Y);
        float pressure = FluidSubmersionState.ComputeHydrostaticPressureMPa(depth);
        float nearestVentDist = float.MaxValue;
        for (int i = 0; i < _hydrothermalVents.VentCount; i++)
        {
            float d = SVector3.Distance(origin, _hydrothermalVents.Vents[i].BasePosition);
            if (d < nearestVentDist) nearestVentDist = d;
        }
        string ventTxt = nearestVentDist < float.MaxValue ? $"{nearestVentDist:F1}m" : "none";
        float hullPct = _oceanVesselEngine.State.Kind == OceanVesselKind.DwarvenBathyscaphe
            ? (_oceanVesselEngine.State.IsHullBreached ? 0f : Math.Clamp((1f - _oceanVesselEngine.State.CurrentPressureMPa / Math.Max(0.01f, _oceanVesselEngine.State.HullCrushToleranceMPa)) * 100f, 0f, 100f))
            : 100f;
        _commandChat?.AddLogMessage(
            $"[color=#26c6da]📡 Dwarven Sounding-Horn Ping:[/color] Depth={depth:F1}m ({pressure:F2}/6.50 MPa) | Hull={hullPct:F0}% | Nearest Black Smoker={ventTxt} | Boids={_boidSchool.BoidCount}");
        return true;
    }

    internal void SetRidingThirdPersonCamera(bool isRiding)
    {
        if (_cameraController == null) return;
        if (isRiding && _cameraController.Mode == CameraMode.HeroFirstPerson)
        {
            _cameraController.CycleMode();
        }
        else if (!isRiding && _cameraController.Mode == CameraMode.CommanderOrbit)
        {
            _cameraController.CycleMode();
        }
    }
}
