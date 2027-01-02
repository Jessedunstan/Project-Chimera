using Godot;
using Chimera.Presentation.Godot.Audio;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Presentation.Godot.Magic;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Scene node setup: environment, lighting, HUD, audio, particles and the placement preview nodes.
/// </summary>
public partial class MainWorld
{
    private void SetupEnvironment()
    {
        var env = new global::Godot.Environment();
        var sky = new Sky();
        var skyMaterial = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.20f, 0.42f, 0.80f),
            SkyHorizonColor = new Color(0.58f, 0.73f, 0.92f),
            GroundBottomColor = new Color(0.38f, 0.46f, 0.54f),
            GroundHorizonColor = new Color(0.68f, 0.78f, 0.88f)
        };
        sky.SkyMaterial = skyMaterial;
        env.BackgroundMode = global::Godot.Environment.BGMode.Sky;
        env.Sky = sky;
        env.AmbientLightSource = global::Godot.Environment.AmbientSource.Sky;
        env.AmbientLightColor = new Color(0.85f, 0.90f, 0.98f);
        env.AmbientLightEnergy = 0.38f;
        env.TonemapMode = global::Godot.Environment.ToneMapper.Aces;
        // ACES lowers the saturation of bright surfaces: restore the contrast and colour of sunlit terrain (P1-I).
        env.AdjustmentEnabled = true;
        env.AdjustmentContrast = 1.12f;
        env.AdjustmentSaturation = 1.12f;
        env.SsaoEnabled = true;
        env.SsilEnabled = true;
        env.SsilRadius = 4.5f;
        env.SsilIntensity = 0.85f;
        env.SsilSharpness = 0.90f;
        env.SsilNormalRejection = 1.0f;
        env.SsrEnabled = true;
        env.SsrMaxSteps = 48;
        env.SsrFadeIn = 0.15f;
        env.SsrFadeOut = 2.0f;
        env.SsrDepthTolerance = 0.25f;

        // Atmospheric Distance Fog & Subtle Volumetric God-Ray Haze
        env.FogEnabled = true;
        env.FogLightColor = new Color(0.68f, 0.78f, 0.88f);
        env.FogDensity = 0.0010f;
        env.FogSkyAffect = 0.25f;
        env.VolumetricFogEnabled = true;
        env.VolumetricFogDensity = 0.0038f;
        env.VolumetricFogAlbedo = new Color(0.90f, 0.94f, 0.99f);
        env.VolumetricFogEmission = new Color(0.01f, 0.015f, 0.02f);
        env.VolumetricFogEmissionEnergy = 0.0f;
        env.VolumetricFogAnisotropy = 0.58f;
        env.VolumetricFogLength = 128.0f;
        env.VolumetricFogDetailSpread = 2.2f;
        env.VolumetricFogSkyAffect = 0.20f;
        env.VolumetricFogTemporalReprojectionEnabled = true;

        _worldEnvironment = new WorldEnvironment
        {
            Environment = env
        };
        AddChild(_worldEnvironment);
    }

    private const float OverworldOceanOrbSunShiftThresholdDeg = 2.0f;
    private const float OverworldOceanOrbSunShiftThresholdRad = OverworldOceanOrbSunShiftThresholdDeg * (MathF.PI / 180.0f);
    private const float OverworldOceanOrbSunCosThreshold = 0.99939083f; // cos(2 deg)
    private const float OverworldOceanOrbWeatherShiftThreshold = 0.08f;
    private const double OverworldOceanOrbMinBakeIntervalSec = 2.0;

    private ReflectionProbe? _overworldOceanReflectionOrb;
    private global::Godot.Timer? _overworldOceanReflectionTimer;
    private Vector3 _lastOceanOrbSunDir = new(float.NaN, 0.0f, 0.0f);
    private float _lastOceanOrbSunElevRad = float.NaN;
    private float _lastOceanOrbDayTimeRad = float.NaN;
    private float _lastOceanOrbCloudDensity = float.NaN;
    private float _lastOceanOrbPrecip01 = float.NaN;
    private double _lastOceanOrbBakeTimeSec = double.NegativeInfinity;
    private bool _overworldOceanOrbPositioned;

    private void SetupLighting()
    {
        _sunLight = new DirectionalLight3D
        {
            Name = "SunLight",
            RotationDegrees = new Vector3(-45.0f, 40.0f, 0.0f),
            LightColor = new Color(1.0f, 0.96f, 0.90f),
            LightEnergy = 0.95f,
            ShadowEnabled = true,
            ShadowBias = 0.08f,
            ShadowNormalBias = 2.0f,
            DirectionalShadowMaxDistance = 160.0f,
            DirectionalShadowBlendSplits = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits
        };
        AddChild(_sunLight);

        _heroCavernLanternLight = new OmniLight3D
        {
            Name = "HeroCavernLanternLight",
            LightColor = new Color(1.0f, 0.84f, 0.62f),
            LightEnergy = 0.0f,
            OmniRange = 16.0f,
            OmniAttenuation = 1.25f,
            ShadowEnabled = false,
            Visible = false
        };
        AddChild(_heroCavernLanternLight);

        SetupOverworldOceanReflectionOrb();
    }

    private void SetupOverworldOceanReflectionOrb()
    {
        float seaY = _config.WaterSeaLevelY != 0 ? _config.WaterSeaLevelY : 56.0f;
        _overworldOceanReflectionOrb = new ReflectionProbe
        {
            Name = "OverworldOceanReflectionOrb",
            Size = new Vector3(960.0f, 192.0f, 960.0f),
            BlendDistance = 48.0f,
            BoxProjection = false,
            AmbientMode = ReflectionProbe.AmbientModeEnum.Environment,
            EnableShadows = false,
            CullMask = 1u, // Layer 1 only: sky, terrain, far-LOD
            UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
            Intensity = 1.0f,
            Position = new Vector3(0.0f, seaY + 2.0f, 0.0f)
        };
        AddChild(_overworldOceanReflectionOrb);

        _overworldOceanReflectionTimer = new global::Godot.Timer
        {
            Name = "OverworldOceanReflectionOrbTimer",
            WaitTime = 0.5,
            OneShot = false,
            Autostart = true
        };
        _overworldOceanReflectionTimer.Timeout += UpdateOverworldOceanReflectionOrb;
        _overworldOceanReflectionOrb.AddChild(_overworldOceanReflectionTimer);
    }

    private void UpdateOverworldOceanReflectionOrb()
    {
        if (_overworldOceanReflectionOrb == null || !IsInstanceValid(_overworldOceanReflectionOrb))
        {
            return;
        }

        if (IsRadialHollowEarthActive || _currentSurfaceSkyVisibility01 < 0.10f)
        {
            if (_overworldOceanReflectionOrb.Visible)
            {
                _overworldOceanReflectionOrb.Visible = false;
            }
            return;
        }

        if (!_overworldOceanReflectionOrb.Visible)
        {
            _overworldOceanReflectionOrb.Visible = true;
        }

        bool positionChanged = false;
        if (_oceanAnchorOrigin.LengthSquared() > 1e-4f)
        {
            float seaY = _config.WaterSeaLevelY != 0 ? _config.WaterSeaLevelY : 56.0f;
            Vector3 targetPos = new(_oceanAnchorOrigin.X, seaY + 2.0f, _oceanAnchorOrigin.Z);
            if (!_overworldOceanOrbPositioned || _overworldOceanReflectionOrb.Position.DistanceSquaredTo(targetPos) > 16.0f * 16.0f)
            {
                _overworldOceanReflectionOrb.Position = targetPos;
                _overworldOceanOrbPositioned = true;
                positionChanged = true;
            }
        }

        Vector3 sunDir = (_sunLight != null && IsInstanceValid(_sunLight) && DisplayServer.GetName() != "headless")
            ? _sunLight.GlobalTransform.Basis.Z.Normalized()
            : new Vector3(
                MathF.Cos(_worldSunElevationRad) * MathF.Cos(_worldDayTimeRadians),
                MathF.Sin(_worldSunElevationRad),
                MathF.Cos(_worldSunElevationRad) * MathF.Sin(_worldDayTimeRadians)).Normalized();

        bool sunShifted = float.IsNaN(_lastOceanOrbSunDir.X)
            || _lastOceanOrbSunDir.Dot(sunDir) < OverworldOceanOrbSunCosThreshold
            || MathF.Abs(_worldSunElevationRad - _lastOceanOrbSunElevRad) > OverworldOceanOrbSunShiftThresholdRad
            || MathF.Abs(_worldDayTimeRadians - _lastOceanOrbDayTimeRad) > OverworldOceanOrbSunShiftThresholdRad;

        float cloudDensity = _cloudRenderer != null ? _cloudRenderer.Coverage : 0.0f;
        float precip01 = 0.0f;
        if (_orographicWeatherEngine != null)
        {
            lock (_orographicWeatherLock)
            {
                ref readonly var cell = ref _orographicWeatherEngine.GetCell(8, 2, 8);
                cloudDensity = MathF.Max(cloudDensity, cell.CloudDensity);
                precip01 = Math.Clamp(cell.PrecipitationRateMmHr / 25.0f, 0.0f, 1.0f);
            }
        }

        bool weatherShifted = float.IsNaN(_lastOceanOrbCloudDensity)
            || MathF.Abs(cloudDensity - _lastOceanOrbCloudDensity) >= OverworldOceanOrbWeatherShiftThreshold
            || MathF.Abs(precip01 - _lastOceanOrbPrecip01) >= OverworldOceanOrbWeatherShiftThreshold;

        if (!positionChanged && !sunShifted && !weatherShifted)
        {
            return;
        }

        double nowSec = Time.GetTicksMsec() * 0.001;
        if (!positionChanged && !float.IsNaN(_lastOceanOrbSunDir.X) && (nowSec - _lastOceanOrbBakeTimeSec) < OverworldOceanOrbMinBakeIntervalSec)
        {
            return;
        }

        _lastOceanOrbSunDir = sunDir;
        _lastOceanOrbSunElevRad = _worldSunElevationRad;
        _lastOceanOrbDayTimeRad = _worldDayTimeRadians;
        _lastOceanOrbCloudDensity = cloudDensity;
        _lastOceanOrbPrecip01 = precip01;
        _lastOceanOrbBakeTimeSec = nowSec;

        // Toggle Always -> Once so Godot's RenderingServer schedules exactly one fresh cubemap bake.
        _overworldOceanReflectionOrb.UpdateMode = ReflectionProbe.UpdateModeEnum.Always;
        _overworldOceanReflectionOrb.UpdateMode = ReflectionProbe.UpdateModeEnum.Once;
    }

    private void SetupCavernSporeParticles()
    {
        var mat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(24, 8, 24),
            Direction = new Vector3(0, 1, 0),
            Spread = 35.0f,
            InitialVelocityMin = 0.1f,
            InitialVelocityMax = 0.35f,
            Gravity = new Vector3(0, -0.04f, 0),
            ScaleMin = 0.08f,
            ScaleMax = 0.18f,
            Color = new Color(0.32f, 0.92f, 0.72f, 0.65f)
        };

        var quad = new QuadMesh { Size = new Vector2(0.12f, 0.12f) };
        var meshMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.38f, 1.0f, 0.78f, 0.85f),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles
        };
        quad.Material = meshMat;

        _cavernSporeParticles = new GpuParticles3D
        {
            Name = "CavernSporeParticles",
            Position = new Vector3(-8.0f, 14.0f, -8.0f),
            Amount = 140,
            Lifetime = 6.0f,
            ProcessMaterial = mat,
            DrawPass1 = quad
        };
        AddChild(_cavernSporeParticles);
    }

    private void SetupHud()
    {
        var canvas = new CanvasLayer();

        // 0. Proving Grounds Quick-Access Button [F4] (Top-Left, 8px grid)
        _scenarioNavButton = new Button
        {
            Position = new Vector2(16, 16),
            Text = " 🧭 Scenarios [F4] "
        };
        _scenarioNavButton.AddThemeFontSizeOverride("font_size", 12);
        _scenarioNavButton.AddThemeColorOverride("font_color", new Color(0.88f, 0.62f, 0.24f)); // Bold accent for interactive control
        _scenarioNavButton.Pressed += () => _scenarioNavigator?.Toggle();
        canvas.AddChild(_scenarioNavButton);

        // 0b. Persistent Compass & Proximity Navigation Ribbon (Top-Center, 8px grid)
        var compassBg = new StyleBoxFlat
        {
            BgColor = new Color(0.067f, 0.075f, 0.090f, 0.82f), // #111317
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
            BorderWidthBottom = 1,
            BorderColor = new Color(0.176f, 0.208f, 0.259f, 0.85f) // #2D3542
        };
        _landmarkCompassLabel = new Label
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -384,
            OffsetRight = 384,
            OffsetTop = 16,
            OffsetBottom = 48,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = true
        };
        _landmarkCompassLabel.AddThemeFontSizeOverride("font_size", 12);
        _landmarkCompassLabel.AddThemeColorOverride("font_color", new Color(0.929f, 0.937f, 0.949f, 1.0f)); // #EDEFF2
        _landmarkCompassLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.04f, 0.07f, 0.9f));
        _landmarkCompassLabel.AddThemeConstantOverride("outline_size", 2);
        _landmarkCompassLabel.AddThemeStyleboxOverride("normal", compassBg);
        canvas.AddChild(_landmarkCompassLabel);

        // 1. Diagnostic F3 Overlay (hidden by default like Minecraft, 8px grid)
        var debugBg = new StyleBoxFlat
        {
            BgColor = new Color(0.067f, 0.075f, 0.090f, 0.86f), // #111317
            BorderColor = new Color(0.176f, 0.208f, 0.259f, 0.90f), // #2D3542
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        };
        _hudLabel = new Label
        {
            Position = new Vector2(16, 56),
            CustomMinimumSize = new Vector2(960, 0),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = "Project Chimera Voxel Engine",
            Visible = false
        };
        _hudLabel.AddThemeColorOverride("font_color", new Color(0.929f, 0.937f, 0.949f)); // #EDEFF2
        _hudLabel.AddThemeFontSizeOverride("font_size", 12);
        _hudLabel.AddThemeStyleboxOverride("normal", debugBg);
        canvas.AddChild(_hudLabel);

        // 1b. Walkability 2D Slice Overlay (toggled with F3)
        SetupWalkabilityOverlay(canvas);

        // 2. Tactical Emergency Alert Banner (Top-Center, 8px grid)
        _alertBanner = new Label
        {
            Position = new Vector2(240, 56),
            Size = new Vector2(800, 32),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false
        };
        _alertBanner.AddThemeFontSizeOverride("font_size", 15);
        canvas.AddChild(_alertBanner);

        // 3. Central Crosshair for Hero Mode
        _crosshairLabel = new Label
        {
            Text = "+",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AnchorLeft = 0.5f,
            AnchorTop = 0.5f,
            AnchorRight = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -16,
            OffsetTop = -16,
            OffsetRight = 16,
            OffsetBottom = 16,
            Visible = false
        };
        _crosshairLabel.AddThemeFontSizeOverride("font_size", 22);
        _crosshairLabel.AddThemeColorOverride("font_color", new Color(0.929f, 0.937f, 0.949f, 0.85f));
        canvas.AddChild(_crosshairLabel);

        // 4. Clean Immersive Bottom Hotbar HUD (8px grid)
        _minimalHotbarLabel = new Label
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = -496,
            OffsetRight = 496,
            OffsetTop = -56,
            OffsetBottom = -8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _minimalHotbarLabel.AddThemeFontSizeOverride("font_size", 13);
        _minimalHotbarLabel.AddThemeColorOverride("font_color", new Color(0.929f, 0.937f, 0.949f));
        _minimalHotbarLabel.Visible = false; // Superseded by Tactile 9-slot Hotbar HUD
        canvas.AddChild(_minimalHotbarLabel);

        // 4b. Tactile 9-Slot Minecraft-Style Hotbar HUD with Rapid Tier 2 Access
        _tactileHotbarHud = new TactileHotbarHud();
        _tactileHotbarHud.OnSlotSelected += (slotNum, item) =>
        {
            _activeHotbarSlot = slotNum;
            if (_heroArm != null)
            {
                _heroArm.EquipCatalogItem(item.Key);
            }
        };
        canvas.AddChild(_tactileHotbarHud);

        // 4c. Continuous Physics-Coupled Arcane Spell Hotbar & Spellcrafting Matrix (Law VIII [Q] Toggle)
        _arcaneHotbarController = new ArcaneHotbarController();
        if (_cameraController?.Camera != null)
        {
            _arcaneHotbarController.AttachToCamera(_cameraController.Camera);
        }
        _arcaneHotbarController.OnArcaneModeToggled += (isArcane) =>
        {
            if (_tactileHotbarHud != null)
            {
                _tactileHotbarHud.Visible = !isArcane;
            }
            if (_heroArm != null && _cameraController != null)
            {
                _heroArm.Visible = !isArcane && (_cameraController.Mode == CameraMode.HeroFirstPerson);
            }
        };
        canvas.AddChild(_arcaneHotbarController);

        _spellcraftingModal = new SpellcraftingMatrixModal();
        _spellcraftingModal.ConnectArcaneController(_arcaneHotbarController);
        canvas.AddChild(_spellcraftingModal);

        // Universal Slider-Driven Arcane Particle Emitter
        _arcaneParticleEmitter = new UniversalArcaneParticleEmitter();
        AddChild(_arcaneParticleEmitter);

        // 5. Tactical Radar Mini-Map HUD Overlay (Top-Right)
        _miniMapHud = new MiniMapHudNode2D();
        _miniMapHud.Initialize(_config.Seed);
        canvas.AddChild(_miniMapHud);

        // 6. In-World Storage Container Menu (Bi-directional item transfer)
        _containerStorageMenu = new ContainerStorageMenu();
        _containerStorageMenu.OnContainerClosed += () =>
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = false;
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
        };
        _containerStorageMenu.OnItemTransferred += () =>
        {
            _placementAudioPlayer?.Play();
        };
        canvas.AddChild(_containerStorageMenu);

        // 7. Visual Scenario Navigator Modal [F4]
        _scenarioNavigator = new ScenarioNavigatorModal();
        _scenarioNavigator.OnScenarioTeleportRequested += (pos, title) =>
        {
            if (title.Equals("Hollow Earth (Shell)", StringComparison.OrdinalIgnoreCase))
            {
                _radialSpawnPlanetoidIndex = -1;
                if (!IsRadialHollowEarthActive)
                {
                    _isRadialHollowEarthMode = true;
                    InitRadialHollowEarth();
                }
                else
                {
                    lock (_radialInputLock) { _radialPendingPlanetoidIndex = -1; }
                    InitRadialHollowEarth();
                }
                TriggerAlertBanner("★ Warped to Hollow Earth (Shell)", 4.0f, new Color(0.28f, 0.90f, 1.0f));
                _commandChat?.AddLogMessage("[color=#4fc3f7]🌍 Warped to Hollow Earth (Shell) — 360° radial gravity active.[/color]");
                return;
            }

            if (title.StartsWith("Planetoid ", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(title["Planetoid ".Length..].Trim(), out int pIdx))
            {
                if (!IsRadialHollowEarthActive)
                {
                    _radialSpawnPlanetoidIndex = pIdx;
                    _isRadialHollowEarthMode = true;
                    InitRadialHollowEarth();
                }
                else
                {
                    TryHandleRadialHollowEarthCommand("/planetoid", new[] { "/planetoid", pIdx.ToString() });
                }
                TriggerAlertBanner($"★ Warped to Planetoid {pIdx}", 4.0f, new Color(0.41f, 0.94f, 0.68f));
                return;
            }

            bool isSkyScenario = title.Contains("Sky Archipelago", StringComparison.OrdinalIgnoreCase);
            Vector3 destination = isSkyScenario ? FindNearestSkyIslandPoint() : pos;
            TeleportHero(destination);
            if (isSkyScenario)
            {
                EnsureSkyIslandActiveForSkyScenario();
            }
            if (title.Contains("Smooth", StringComparison.OrdinalIgnoreCase) || title.Contains("Dual Contouring", StringComparison.OrdinalIgnoreCase))
            {
                SwitchToMesher(true);
            }
            TriggerAlertBanner($"★ Teleported to {title} ({destination.X:F0}, {destination.Y:F0}, {destination.Z:F0})", 4.0f, new Color(0.18f, 0.85f, 1.0f));
            _commandChat?.AddLogMessage($"[color=#00e676]★ Teleported to {title} at ({destination.X:F0}, {destination.Y:F0}, {destination.Z:F0}).[/color]");
        };
        _scenarioNavigator.OnModalToggled += (isOpen) =>
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = isOpen || _isPaused;
            }
        };
        canvas.AddChild(_scenarioNavigator);

        // 8. Floating In-World 3D Waypoint Beacons & Glowing Landmark Pillars (Default OFF; [B] toggles ON/OFF)
        _beaconManager = new InWorldWaypointBeaconManager
        {
            Name = "InWorldWaypointBeaconManager",
            BeaconsVisible = false
        };
        AddChild(_beaconManager);

        AddChild(canvas);
        _hudCanvas = canvas;

        // 9. Initial Proving Ground Engine Banner & Hotkey Guide (Law VIII & XII)
        TriggerAlertBanner($"⚔️ Project Chimera Test Bed: All 16 Subsystems Active! [F4] Scenario Navigator | [Q] Arcane Hotbar | [M] Spell Matrix | /mesher smooth", 6.0f, new Color(0.20f, 0.85f, 1.0f));
        _commandChat?.AddLogMessage($"[color=#00e5ff]★ Project Chimera Test Bed Active (Seed: {_config.SeedString})[/color] [b][F4][/b] Scenario Navigator | [b][Q][/b] Arcane Hotbar | [b][M][/b] Spell Matrix | [b][V][/b] Camera Mode | [b][B][/b] Waypoint Beacons | Type [b]/help[/b] or [b]/test[/b] for scenario warps.");
    }

    public void UpdateSfxVolumes()
    {
        float sfxDb = GameSettings.SfxMuted ? -80.0f : (GameSettings.SfxVolumeLinear <= 0.001f ? -80.0f : Mathf.LinearToDb(GameSettings.SfxVolumeLinear));
        if (_placementAudioPlayer != null) _placementAudioPlayer.VolumeDb = sfxDb;

        float rumbleDb = GameSettings.SfxMuted ? -80.0f : (GameSettings.RumbleVolumeLinear <= 0.001f ? -80.0f : Mathf.LinearToDb(GameSettings.RumbleVolumeLinear));
        if (_rumblePlayer != null) _rumblePlayer.VolumeDb = rumbleDb;
    }

    private void SetupAudio()
    {
        try
        {
            // 1. Authoritative Ambient Music & Procedural Soundtrack Manager
            _musicManager = new AmbientMusicManager
            {
                Name = "AmbientMusicManager"
            };
            AddChild(_musicManager);

            // 2. Procedural Seismic Tremor & Flood Rumble Generator (skip starting AudioStreamGenerator on headless/Dummy driver)
            if (!DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase)
                && !AudioServer.GetDriverName().Equals("Dummy", StringComparison.OrdinalIgnoreCase))
            {
                var gen = new AudioStreamGenerator
                {
                    MixRate = 22050.0f,
                    BufferLength = 0.2f
                };
                _rumbleGenerator = gen;
                _rumblePlayer = new AudioStreamPlayer
                {
                    Name = "TremorRumblePlayer",
                    Stream = gen,
                    VolumeDb = -4.0f,
                    Bus = "Master"
                };
                AddChild(_rumblePlayer);
                _rumblePlayer.Play();
                _rumblePlayback = _rumblePlayer.GetStreamPlayback() as AudioStreamGeneratorPlayback;
                GD.Print("[Chimera] Procedural Tremor/Diluvian Audio Generator online.");
            }

            // 3. Apply persistent player settings
            GameSettings.ApplyMasterAudio();
            UpdateSfxVolumes();
        }
        catch (Exception ex)
        {
            GD.Print($"[Chimera] Audio setup notice (running headless or no physical audio hardware): {ex.Message}");
        }
    }

    private void SetupWeatherParticles()
    {
        try
        {
            _weatherParticleMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(32.0f, 1.0f, 32.0f),
                Direction = new Vector3(0.0f, -1.0f, 0.0f),
                Spread = 5.0f,
                InitialVelocityMin = 18.0f,
                InitialVelocityMax = 26.0f,
                Gravity = new Vector3(0.0f, -9.8f, 0.0f),
                Color = new Color(0.6f, 0.75f, 1.0f, 0.65f)
            };

            var quadMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                AlbedoColor = new Color(0.75f, 0.85f, 1.0f, 0.35f)
            };

            var quad = new QuadMesh
            {
                Size = new Vector2(0.02f, 0.35f),
                Material = quadMat
            };

            _weatherParticles = new GpuParticles3D
            {
                Name = "DfWeatherParticles",
                Amount = 800,
                Lifetime = 1.2,
                Preprocess = 0.5,
                SpeedScale = 1.0f,
                ProcessMaterial = _weatherParticleMaterial,
                DrawPass1 = quad,
                Position = new Vector3(0.0f, 95.0f, 0.0f),
                Emitting = true
            };

            AddChild(_weatherParticles);
            GD.Print("[Chimera] DF Atmospheric Weather GPU Particles initialized.");
        }
        catch (Exception ex)
        {
            GD.Print($"[Chimera] Notice initializing weather particles (running headless): {ex.Message}");
        }
    }

    private void SetupPlacementPreview()
    {
        var boxMesh = new BoxMesh
        {
            Size = new Vector3(1.02f, 1.02f, 1.02f)
        };
        _previewMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.2f, 0.95f, 1.0f, 0.40f), // Glowing neon cyan
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        _placementPreviewBox = new MeshInstance3D
        {
            Name = "PlacementPreviewBox",
            Mesh = boxMesh,
            MaterialOverride = _previewMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_placementPreviewBox);
    }

    private void SetupPlacementAudio()
    {
        const int sampleRate = 22050;
        const float duration = 0.035f; // 35ms crisp tactile thud
        int numSamples = (int)(sampleRate * duration);
        byte[] pcmData = new byte[numSamples * 2];

        for (int i = 0; i < numSamples; i++)
        {
            float t = (float)i / sampleRate;
            float decay = MathF.Exp(-t * 90.0f);
            float wave = MathF.Sin(2.0f * MathF.PI * 180.0f * t) * decay;
            short sample = (short)(wave * 28000);
            pcmData[i * 2] = (byte)(sample & 0xFF);
            pcmData[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
        }

        var wav = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            Stereo = false,
            Data = pcmData
        };

        _placementAudioPlayer = new AudioStreamPlayer
        {
            Name = "PlacementAudioPlayer",
            Stream = wav,
            VolumeDb = -4.0f
        };
        AddChild(_placementAudioPlayer);
    }

    private const float HeroSplashParticles = 32f;     // the Hero splash
    private const float SplashParticleCapacity = 512f; // buffer capacity: the largest splash
    private const float SplashMaxScale = 4f;           // emitter scale of the largest splash (ring radius and drop speed)

    private void SetupFluidSplashParticles()
    {
        var quadMesh = new QuadMesh
        {
            Size = new Vector2(0.14f, 0.14f)
        };

        _waterSplashMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring,
            EmissionRingRadius = 0.45f,
            EmissionRingInnerRadius = 0.1f,
            Direction = new Vector3(0, 1, 0),
            Spread = 45.0f,
            InitialVelocityMin = 2.5f,
            InitialVelocityMax = 4.5f,
            Gravity = new Vector3(0, -9.81f, 0),
            ScaleMin = 0.8f,
            ScaleMax = 1.4f,
            Color = new Color(0.6f, 0.85f, 1.0f, 0.85f)
        };

        _magmaSplashMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring,
            EmissionRingRadius = 0.45f,
            EmissionRingInnerRadius = 0.1f,
            Direction = new Vector3(0, 1, 0),
            Spread = 55.0f,
            InitialVelocityMin = 2.0f,
            InitialVelocityMax = 5.0f,
            Gravity = new Vector3(0, -6.0f, 0),
            ScaleMin = 0.6f,
            ScaleMax = 1.2f,
            Color = new Color(1.0f, 0.45f, 0.1f, 0.95f)
        };

        _fluidSplashParticles = new GpuParticles3D
        {
            Name = "FluidSplashParticles",
            Amount = (int)SplashParticleCapacity,
            AmountRatio = HeroSplashParticles / SplashParticleCapacity,
            Lifetime = 0.65f,
            OneShot = true,
            Explosiveness = 0.95f,
            DrawPass1 = quadMesh,
            ProcessMaterial = _waterSplashMaterial,
            Emitting = false
        };
        AddChild(_fluidSplashParticles);
    }

    /// <summary>
    /// Plays the splash at <paramref name="pos"/>. <paramref name="size01"/> 0 is the Hero splash; 1 is the splash of the
    /// full splash energy (slider <c>TreeSplashFullEnergyJoules</c>): more particles, a wider ring and faster drops.
    /// </summary>
    private void TriggerFluidSplash(SVector3 pos, bool inMagma, float size01 = 0f)
    {
        if (_fluidSplashParticles == null) return;
        _fluidSplashParticles.GlobalPosition = new Vector3(pos.X, pos.Y, pos.Z);
        _fluidSplashParticles.AmountRatio = (1f + (size01 * (SplashParticleCapacity / HeroSplashParticles - 1f))) * HeroSplashParticles / SplashParticleCapacity;
        _fluidSplashParticles.Scale = Vector3.One * (1f + (size01 * (SplashMaxScale - 1f)));
        _fluidSplashParticles.ProcessMaterial = inMagma ? _magmaSplashMaterial : _waterSplashMaterial;
        _fluidSplashParticles.Restart();
        _fluidSplashParticles.Emitting = true;
    }
}
