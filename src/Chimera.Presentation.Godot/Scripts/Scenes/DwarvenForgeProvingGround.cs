using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated 3D Interactive Proving Ground for Chimera Design Lab Scenario 14:
/// In-World Physical Workstations & Dwarven Tool Forging (Anvil, Forge, Quench Trough & Grindstone).
///
/// Features:
/// 1. Physical Stone Forge Hearth with glowing coals/magma (heating metal into FCC austenite at 1,350K).
/// 2. Heavy Cast Iron/Bronze Anvil with hammer strike plastic deformation (ingot -> pickaxe blank).
/// 3. Water Quenching Trough with rapid martensitic hardening (62 HRC) and steam vapor plumes.
/// 4. Rotating Sandstone Grindstone honing tip micro-voxels (45mm² -> 12mm²) with friction sparks.
/// 5. Law VIII Standard Controls, First-Person Hero avatar, and live F3 Telemetry HUD.
/// </summary>
public partial class DwarvenForgeProvingGround : Node3D
{
    private const ulong WorldSeed = 1337UL;
    private const int WorkshopFloorY = 10;

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private KinematicBodyState _heroKinematicBody;

    private WorkpieceState _activeWorkpiece;
    private StrikerGeometry _smithingHammer;

    // Workstation Locations in World Space
    private readonly SVector3 _forgePos = new(3.0f, WorkshopFloorY + 1.0f, -4.0f);
    private readonly SVector3 _anvilPos = new(0.0f, WorkshopFloorY + 1.0f, -2.0f);
    private readonly SVector3 _troughPos = new(-3.0f, WorkshopFloorY + 1.0f, -4.0f);
    private readonly SVector3 _grindstonePos = new(-4.0f, WorkshopFloorY + 1.0f, 0.0f);

    // Visual Mesh Instances
    private MeshInstance3D _workpieceVisual = null!;
    private StandardMaterial3D _workpieceMaterial = null!;
    private GpuParticles3D _steamParticles = null!;
    private GpuParticles3D _sparkParticles = null!;

    // HUD & Diagnostics
    private Label _telemetryLabel = null!;
    private Label _statusBanner = null!;
    private ulong _tickCount = 0;
    private bool _isSimulationPaused = false;

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 160;

    public override void _Ready()
    {
        // 1. Setup Lighting & Environment
        SetupEnvironment();

        // 2. Initialize Voxel World & Presentation
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        // 3. Build Workshop Cavern & Workstation Geometry
        BuildWorkshopCavern();

        // 4. Setup Hero Avatar & First-Person Kinematics
        SetupHeroAvatar();

        // 5. Setup Particles (Steam & Sparks)
        SetupParticles();

        // 6. Initialize Physical Workpiece & Smithing Hammer
        _activeWorkpiece = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 3.2f, initialTempK: 293.15f);
        _smithingHammer = StrikerGeometry.CreateWarhammer();

        // 7. Setup Visual Workpiece Mesh
        SetupWorkpieceVisual();

        // 8. Build Interactive HUD
        SetupHud();

        // 9. Check CLI Args for Automated Proof
        CheckAutoCaptureArgs();

        GD.Print("[DwarvenForgeProvingGround] Scenario 14 initialized: Physical Workstations & Metallurgy.");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture" || arg == "--test-forge")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 160;
                GD.Print("[DwarvenForgeProvingGround] Automated CLI proof capture active!");
                break;
            }
        }
    }

    private void SetupEnvironment()
    {
        var dirLight = new DirectionalLight3D
        {
            Position = new Vector3(8, 25, 12),
            RotationDegrees = new Vector3(-55, 30, 0),
            ShadowEnabled = true,
            LightColor = new Color(1.0f, 0.94f, 0.85f),
            LightEnergy = 1.2f
        };
        AddChild(dirLight);

        var worldEnv = new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.08f, 0.09f, 0.12f),
                AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.25f, 0.28f, 0.35f),
                AmbientLightEnergy = 0.95f
            }
        };
        AddChild(worldEnv);
    }

    private void BuildWorkshopCavern()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 1, 1));

        // Hollow out 16x16x8 workshop chamber
        for (int x = -8; x <= 8; x++)
        {
            for (int z = -8; z <= 8; z++)
            {
                for (int y = WorkshopFloorY + 1; y <= WorkshopFloorY + 8; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
                // Floor: polished granite and basalt flags
                _voxelWorld.SetVoxel(x, WorkshopFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        // 1. Build Stone Forge Hearth at (3, WorkshopFloorY+1, -4)
        for (int fx = 2; fx <= 4; fx++)
        {
            for (int fz = -5; fz <= -3; fz++)
            {
                _voxelWorld.SetVoxel(fx, WorkshopFloorY + 1, fz, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
            }
        }
        // Glowing hot magma/coal heart inside forge
        _voxelWorld.SetVoxel(3, WorkshopFloorY + 1, -4, CoreVoxel.CreateFluid(MaterialId.LiquidMagma, 1450, 0, 7));

        // 2. Build Heavy Anvil Base at (0, WorkshopFloorY+1, -2)
        _voxelWorld.SetVoxel(0, WorkshopFloorY + 1, -2, CoreVoxel.CreateSolid(MaterialId.MetalBronze, 293));

        // 3. Build Water Quenching Trough at (-3, WorkshopFloorY+1, -4)
        for (int tx = -4; tx <= -2; tx++)
        {
            for (int tz = -5; tz <= -3; tz++)
            {
                _voxelWorld.SetVoxel(tx, WorkshopFloorY + 1, tz, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
            }
        }
        _voxelWorld.SetVoxel(-3, WorkshopFloorY + 1, -4, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));

        // 4. Build Grindstone Mount at (-4, WorkshopFloorY+1, 0)
        _voxelWorld.SetVoxel(-4, WorkshopFloorY + 1, 0, CoreVoxel.CreateSolid(MaterialId.WoodOak, 293));
        _voxelWorld.SetVoxel(-4, WorkshopFloorY + 2, 0, CoreVoxel.CreateSolid(MaterialId.RockSandstone, 293));

        RemeshAll();
    }

    private void RemeshAll()
    {
        var meshList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, meshList);
        foreach (var mesh in meshList)
        {
            _voxelPresentation.ApplyChunkMesh(mesh);
        }
    }

    private void SetupHeroAvatar()
    {
        _cameraController = new CameraController
        {
            Name = "CameraController",
            VoxelWorld = _voxelWorld,
            Mode = CameraMode.HeroFirstPerson
        };
        AddChild(_cameraController);

        var spawnPos = new Vector3(0.0f, WorkshopFloorY + 1.01f, 3.5f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(0.0f, -0.15f); // Looking North into forge & anvil

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void SetupParticles()
    {
        // Steam Particles (Quenching plume)
        _steamParticles = new GpuParticles3D
        {
            Position = new Vector3(_troughPos.X, _troughPos.Y + 0.6f, _troughPos.Z),
            Emitting = false,
            OneShot = true,
            Amount = 60,
            Lifetime = 1.4f
        };
        var steamMat = new ParticleProcessMaterial
        {
            Direction = new Vector3(0, 1, 0),
            Spread = 25.0f,
            InitialVelocityMin = 2.5f,
            InitialVelocityMax = 4.5f,
            Gravity = new Vector3(0, 0.5f, 0)
        };
        _steamParticles.ProcessMaterial = steamMat;
        var steamDraw = new StandardMaterial3D { AlbedoColor = new Color(0.9f, 0.95f, 1.0f, 0.6f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
        _steamParticles.DrawPass1 = new BoxMesh { Size = new Vector3(0.18f, 0.18f, 0.18f), Material = steamDraw };
        AddChild(_steamParticles);

        // Spark Particles (Grindstone & Hammer friction)
        _sparkParticles = new GpuParticles3D
        {
            Position = new Vector3(_anvilPos.X, _anvilPos.Y + 0.5f, _anvilPos.Z),
            Emitting = false,
            OneShot = true,
            Amount = 40,
            Lifetime = 0.6f
        };
        var sparkMat = new ParticleProcessMaterial
        {
            Direction = new Vector3(0, 1, 1),
            Spread = 60.0f,
            InitialVelocityMin = 3.0f,
            InitialVelocityMax = 6.0f,
            Gravity = new Vector3(0, -9.8f, 0)
        };
        _sparkParticles.ProcessMaterial = sparkMat;
        var sparkDraw = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.8f, 0.2f), EmissionEnabled = true, Emission = new Color(1.0f, 0.7f, 0.1f), EmissionEnergyMultiplier = 3.0f };
        _sparkParticles.DrawPass1 = new BoxMesh { Size = new Vector3(0.06f, 0.06f, 0.06f), Material = sparkDraw };
        AddChild(_sparkParticles);
    }

    private void SetupWorkpieceVisual()
    {
        _workpieceMaterial = new StandardMaterial3D { Roughness = 0.4f };
        _workpieceVisual = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.35f, 0.15f, 0.70f) },
            MaterialOverride = _workpieceMaterial,
            Position = new Vector3(_anvilPos.X, _anvilPos.Y + 0.35f, _anvilPos.Z)
        };
        AddChild(_workpieceVisual);
        UpdateWorkpieceVisual();
    }

    private void UpdateWorkpieceVisual()
    {
        // Dynamic color transition based on metal temperature
        float tempK = _activeWorkpiece.TemperatureKelvin;
        Color metalColor;
        if (tempK >= 1350.0f)
            metalColor = new Color(1.0f, 0.85f, 0.30f); // Bright yellow-orange austenitic heat
        else if (tempK >= 1150.0f)
            metalColor = new Color(0.95f, 0.45f, 0.15f); // Red-orange forging heat
        else if (tempK >= 800.0f)
            metalColor = new Color(0.65f, 0.18f, 0.12f); // Dull red
        else
            metalColor = _activeWorkpiece.IsQuenched != 0 ? new Color(0.20f, 0.22f, 0.26f) : new Color(0.45f, 0.48f, 0.52f);

        _workpieceMaterial.AlbedoColor = metalColor;
        if (tempK >= 1000.0f)
        {
            _workpieceMaterial.EmissionEnabled = true;
            _workpieceMaterial.Emission = metalColor;
            _workpieceMaterial.EmissionEnergyMultiplier = (tempK - 900.0f) / 450.0f;
        }
        else
        {
            _workpieceMaterial.EmissionEnabled = false;
        }

        // Shape scaling
        if (_activeWorkpiece.Shape == WorkpieceShape.PickaxeHeadBlank || _activeWorkpiece.Shape == WorkpieceShape.FinishedDwarvenPickaxe)
        {
            _workpieceVisual.Scale = new Vector3(0.5f, 0.8f, 1.4f);
        }
        else
        {
            _workpieceVisual.Scale = Vector3.One;
        }
    }

    private void SetupHud()
    {
        var canvas = new CanvasLayer();
        AddChild(canvas);

        var panel = new PanelContainer
        {
            Position = new Vector2(16, 16),
            Size = new Vector2(620, 240)
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.12f, 0.90f),
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8
        };
        panel.AddThemeStyleboxOverride("panel", style);
        canvas.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        panel.AddChild(margin);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 6);
        margin.AddChild(vbox);

        var header = new Label
        {
            Text = "⚒️ SCENARIO 14: IN-WORLD DWARVEN FORGE & METALLURGY",
            Modulate = new Color(1.0f, 0.82f, 0.25f)
        };
        header.AddThemeFontSizeOverride("font_size", 14);
        vbox.AddChild(header);

        _statusBanner = new Label
        {
            Text = "AMBIENT | Cold Steel Ingot Ready on Anvil (Press [1] Heat, [2] Hammer, [3] Quench, [4] Sharpen)",
            Modulate = new Color(0.4f, 0.9f, 1.0f)
        };
        _statusBanner.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_statusBanner);

        _telemetryLabel = new Label
        {
            Text = "Evaluating metallurgical crystal lattice & plastic deformation...",
            Modulate = new Color(0.90f, 0.90f, 0.90f)
        };
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_telemetryLabel);

        // Interactive Button Row
        var btnRow = new HBoxContainer();
        btnRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(btnRow);

        var btnHeat = new Button { Text = "🔥 Heat [1]" };
        btnHeat.Pressed += HeatWorkpieceInForge;
        btnRow.AddChild(btnHeat);

        var btnHammer = new Button { Text = "🔨 Hammer [2]" };
        btnHammer.Pressed += StrikeWorkpieceOnAnvil;
        btnRow.AddChild(btnHammer);

        var btnQuench = new Button { Text = "💧 Quench [3]" };
        btnQuench.Pressed += QuenchWorkpieceInTrough;
        btnRow.AddChild(btnQuench);

        var btnHone = new Button { Text = "🪨 Sharpen [4]" };
        btnHone.Pressed += HoneWorkpieceOnGrindstone;
        btnRow.AddChild(btnHone);

        var btnPause = new Button { Text = "⏸️ Pause [P]" };
        btnPause.Pressed += () => _isSimulationPaused = !_isSimulationPaused;
        btnRow.AddChild(btnPause);

        var btnReset = new Button { Text = "🔄 Reset [R]" };
        btnReset.Pressed += ResetWorkpiece;
        btnRow.AddChild(btnReset);

        var btnProof = new Button { Text = "📸 Proof [F12]" };
        btnProof.Pressed += () => CaptureScreenshot("screenshot_forge_proof.png");
        btnRow.AddChild(btnProof);
    }

    public override void _PhysicsProcess(double delta)
    {
        _tickCount++;

        if (!_isSimulationPaused)
        {
            // Convective cooling in air
            DwarvenAnvilForgingEngine.StepThermalCooling(ref _activeWorkpiece, DwarvenAnvilForgingEngine.RoomTemperatureK, (float)delta);
            UpdateWorkpieceVisual();
        }

        // Hero locomotion & swept collision
        if (_cameraController != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        UpdateTelemetry();

        if (_autoCaptureMode)
        {
            StepAutomatedHarvesting();
        }
    }

    private void UpdateTelemetry()
    {
        string phaseStr = _activeWorkpiece.Shape switch
        {
            WorkpieceShape.RawIngot => "Raw Cast Ingot",
            WorkpieceShape.PickaxeHeadBlank => "Forged Pickaxe Head Blank",
            WorkpieceShape.FinishedDwarvenPickaxe => "FINISHED DWARVEN PICKAXE (Honed & Quenched)",
            _ => "Metal Workpiece"
        };

        float tempC = _activeWorkpiece.TemperatureKelvin - 273.15f;
        string heatState = _activeWorkpiece.IsAusteniticHot != 0
            ? "🟠 Austenitic Plastic (Malleable)"
            : (_activeWorkpiece.TemperatureKelvin > 450f ? "🔴 Warm Metal (Rigid)" : "⚪ Cold Solid");

        string quenchStr = _activeWorkpiece.IsQuenched != 0 ? $"Hardened Martensite ({_activeWorkpiece.HardnessRockwellC:F0} HRC)" : "Normalized Annealed (25 HRC)";
        string sharpStr = _activeWorkpiece.IsSharpened != 0 ? $"Razor Honed (Area: {_activeWorkpiece.ContactAreaMm2:F1}mm², Ratio: {_activeWorkpiece.SharpnessRatio:F2})" : $"Blunt Stock (Area: {_activeWorkpiece.ContactAreaMm2:F1}mm²)";

        _statusBanner.Text = $"Status: {phaseStr} | Temp: {tempC:F0}°C ({_activeWorkpiece.TemperatureKelvin:F0}K) | {heatState}";
        _telemetryLabel.Text = $"• Crystal Lattice: {quenchStr}\n" +
                               $"• Tip Contact Area: {sharpStr}\n" +
                               $"• Mass: {_activeWorkpiece.MassKg:F3} kg (Law X Conserved) | Shaping Progress: {_activeWorkpiece.PlasticDeformationProgress * 100:F0}%\n" +
                               $"Controls: [1] Heat, [2] Hammer Strike, [3] Water Quench, [4] Grindstone Sharpen, [P] Pause, [R] Reset";
    }

    public void HeatWorkpieceInForge()
    {
        DwarvenAnvilForgingEngine.HeatInForge(ref _activeWorkpiece, forgeTempK: 1420.0f, dt: 1.5f);
        _workpieceVisual.Position = new Vector3(_forgePos.X, _forgePos.Y + 0.35f, _forgePos.Z);
        UpdateWorkpieceVisual();
        GD.Print($"[DwarvenForgeProvingGround] Heated workpiece in forge to {_activeWorkpiece.TemperatureKelvin:F0}K.");
    }

    public void StrikeWorkpieceOnAnvil()
    {
        _workpieceVisual.Position = new Vector3(_anvilPos.X, _anvilPos.Y + 0.35f, _anvilPos.Z);
        _sparkParticles.Position = new Vector3(_anvilPos.X, _anvilPos.Y + 0.45f, _anvilPos.Z);
        _sparkParticles.Restart();

        bool struck = DwarvenAnvilForgingEngine.StrikeHammer(ref _activeWorkpiece, in _smithingHammer, WorkpieceShape.PickaxeHeadBlank);
        UpdateWorkpieceVisual();

        if (struck)
            GD.Print($"[DwarvenForgeProvingGround] Hammer strike successful! Progress: {_activeWorkpiece.PlasticDeformationProgress * 100:F0}%.");
        else
            GD.Print("[DwarvenForgeProvingGround] Hammer rebounded! Metal is too cold to deform (< 1150K).");
    }

    public void QuenchWorkpieceInTrough()
    {
        _workpieceVisual.Position = new Vector3(_troughPos.X, _troughPos.Y + 0.35f, _troughPos.Z);
        _steamParticles.Restart();

        float steamKg = DwarvenAnvilForgingEngine.QuenchInWater(ref _activeWorkpiece, waterTempK: 293.15f);
        UpdateWorkpieceVisual();
        GD.Print($"[DwarvenForgeProvingGround] Quenched in water! Vaporized {steamKg * 1000f:F1}g steam. Hardness: {_activeWorkpiece.HardnessRockwellC} HRC.");
    }

    public void HoneWorkpieceOnGrindstone()
    {
        _workpieceVisual.Position = new Vector3(_grindstonePos.X, _grindstonePos.Y + 0.35f, _grindstonePos.Z);
        _sparkParticles.Position = new Vector3(_grindstonePos.X, _grindstonePos.Y + 0.45f, _grindstonePos.Z);
        _sparkParticles.Restart();

        for (int i = 0; i < 60; i++)
        {
            DwarvenAnvilForgingEngine.SharpenOnGrindstone(ref _activeWorkpiece, dt: 1.0f / 60.0f);
        }
        UpdateWorkpieceVisual();
        GD.Print($"[DwarvenForgeProvingGround] Honed on grindstone! Contact Area: {_activeWorkpiece.ContactAreaMm2:F1}mm², Sharpness: {_activeWorkpiece.SharpnessRatio:F2}.");
    }

    public void ResetWorkpiece()
    {
        _activeWorkpiece = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 3.2f, initialTempK: 293.15f);
        _workpieceVisual.Position = new Vector3(_anvilPos.X, _anvilPos.Y + 0.35f, _anvilPos.Z);
        UpdateWorkpieceVisual();
        GD.Print("[DwarvenForgeProvingGround] Reset to fresh raw steel ingot.");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            switch (keyEvent.Keycode)
            {
                case Key.Key1: HeatWorkpieceInForge(); break;
                case Key.Key2: StrikeWorkpieceOnAnvil(); break;
                case Key.Key3: QuenchWorkpieceInTrough(); break;
                case Key.Key4: HoneWorkpieceOnGrindstone(); break;
                case Key.P: _isSimulationPaused = !_isSimulationPaused; break;
                case Key.R: ResetWorkpiece(); break;
                case Key.F12: CaptureScreenshot("screenshot_forge_proof.png"); break;
                case Key.Escape:
                    Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                        ? Input.MouseModeEnum.Visible
                        : Input.MouseModeEnum.Captured;
                    break;
            }
        }
    }

    private void StepAutomatedHarvesting()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 140)
        {
            CaptureScreenshot("screenshot_01_forge_cold_ingot.png");
            HeatWorkpieceInForge();
        }
        else if (_autoCaptureFrameCountdown == 100)
        {
            CaptureScreenshot("screenshot_02_forge_hot_austenite.png");
            StrikeWorkpieceOnAnvil();
            StrikeWorkpieceOnAnvil();
            StrikeWorkpieceOnAnvil();
        }
        else if (_autoCaptureFrameCountdown == 60)
        {
            CaptureScreenshot("screenshot_03_forge_shaped_blank.png");
            QuenchWorkpieceInTrough();
        }
        else if (_autoCaptureFrameCountdown == 20)
        {
            HoneWorkpieceOnGrindstone();
            CaptureScreenshot("screenshot_04_forge_quenched_and_honed.png");
            CaptureScreenshot("screenshot_forge_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            GD.Print("[DwarvenForgeProvingGround] Automated multi-stage proof harvest complete. Exiting cleanly.");
            GetTree().Quit(0);
        }
    }

    private void CaptureScreenshot(string filename)
    {
        string dir = ProjectSettings.GlobalizePath("res://../../docs/dashboard/design_lab/testing/14_dwarven_forge");
        System.IO.Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, filename);

        var img = GetViewport().GetTexture().GetImage();
        var err = img.SavePng(path);
        if (err == Error.Ok)
            GD.Print($"[DwarvenForgeProvingGround] Proof captured: {path}");
        else
            GD.PrintErr($"[DwarvenForgeProvingGround] Failed to save proof: {err}");
    }
}
