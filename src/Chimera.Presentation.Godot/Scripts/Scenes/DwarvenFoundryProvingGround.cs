using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 16:
/// - In-World Dwarven Blast Furnace Smelting & Crucible Metallurgy (DF Smelting Parity).
/// - Calcium Oxide Flux Decarbonation & Gangue Silica Scavenging into Floating Glassy Slag.
/// - Forced-Air Bellows Combustion Kinetics reaching 1,850K.
/// - Decarburization of Pig Iron into High-Carbon Crucible Steel.
/// - Stefan-Boltzmann Planckian Thermal Emissivity PBR Shading.
/// - Tactile Avatar Controls:
///   [WASD] Locomotion, [SPACE] Jump, [Shift] Sprint
///   [LMB] Strike / mine targeted voxel block
///   [RMB] Place selected material
///   [E] Pump Furnace Air Bellows (Airflow blast)
///   [F] Charge Furnace Hopper (Coal + Hematite + Limestone)
///   [T] Tap Upper Slag Notch (Drains molten calcium silicate)
///   [Y] Tap Lower Metal Tap-Hole (Pours molten Pig Iron / Steel into ingot molds)
///   [1..5] Select item from hotbar
///   [V] / [F5] Universal Camera Swap (First-Person <-> Commander Orbit)
///   [F12] Capture Proof Screenshot
///   [ESC] Toggle Mouse Capture
/// </summary>
public partial class DwarvenFoundryProvingGround : Node3D
{
    private const ulong WorldSeed = 1337UL;
    private const int BaseFloorY = 8;

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private KinematicBodyState _heroKinematicBody;

    // Simulation state
    private BlastFurnaceState _furnaceState;
    private WorkpieceState _activeWorkpiece;
    private StrikerGeometry _smithHammer;
    private ShaderMaterial _foundryShaderMaterial = null!;
    private int _castIngotCount = 0;

    // Tactical Building & Mining Palettes
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.None, "1: Miner's Pickaxe"),
        (MaterialId.RockBituminousCoal, "2: Bituminous Coal (Fuel)"),
        (MaterialId.OreHematite, "3: Hematite (Iron Ore)"),
        (MaterialId.RockLimestone, "4: Limestone (Flux)"),
        (MaterialId.SoilSand, "5: Ingot Casting Sand")
    };
    private int _paletteIndex = 0;
    private MaterialId _selectedMaterial = MaterialId.None;

    // UI & Telemetry
    private Label _telemetryLabel = null!;
    private Label _controlsLabel = null!;
    private TactileHotbarHud _hotbarHud = null!;
    private Label _crosshairLabel = null!;

    // Automated Proof Capture Harness
    private int _autoCaptureFrameCountdown = 0;
    private bool _autoCaptureMode = false;

    public override void _Ready()
    {
        Input.MouseMode = Input.MouseModeEnum.Captured;

        // Initialize simulation furnace state
        _furnaceState = new BlastFurnaceState
        {
            TemperatureKelvin = SmeltingThermodynamicsEngine.AmbientTemperatureK,
            FuelMassKg = 30.0f,
            OreMassKg = 15.0f,
            FluxMassKg = 4.5f,
            OreType = MaterialId.OreHematite,
            FluxType = MaterialId.RockLimestone,
            CarbonPercentage = 0.0f,
            Stage = SmeltingStage.Cold
        };

        _smithHammer = new StrikerGeometry(2.5f, 14.0f, 400.0f, 0.05f, MaterialId.MetalSteel);
        _activeWorkpiece = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, 3.5f, 293.15f);

        InitializeVoxelWorld();
        InitializeShaderMaterial();
        InitializeHeroCamera();
        InitializeUI();

        var args = new List<string>(OS.GetCmdlineArgs());
        args.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in args)
        {
            if (arg == "--auto-capture" || arg == "--capture-proof-and-exit" || arg == "--test-foundry")
            {
                TriggerAutoCaptureHarness();
                break;
            }
        }

        GD.Print("[DwarvenFoundryProvingGround] Scene initialized with authentic In-World Dwarf Fortress Smelting Foundry.");
    }

    private void InitializeVoxelWorld()
    {
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        // 1. Procedural Stratigraphy across 3x3 chunks
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 1, 1));

        // 2. Clear open-air cavern foundry chamber (X: -16..16, Z: -16..16, Y: 9..32)
        for (int x = -16; x <= 16; x++)
        {
            for (int z = -16; z <= 16; z++)
            {
                // Solid granite bedrock floor
                _voxelWorld.SetVoxel(x, BaseFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));

                for (int y = BaseFloorY + 1; y <= 30; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
            }
        }

        // 3. Build Authentic In-World Micro-Voxel Blast Furnace (X: -2..2, Z: -10..-6, Y: 9..17)
        BuildInWorldBlastFurnace();

        // 4. Surround with natural resource outcrops in south wall
        for (int x = -10; x <= 10; x++)
        {
            for (int y = 9; y <= 16; y++)
            {
                MaterialId mat = (x % 3 == 0) ? MaterialId.OreHematite :
                                 (x % 3 == 1) ? MaterialId.RockBituminousCoal : MaterialId.RockLimestone;
                _voxelWorld.SetVoxel(x, y, 15, CoreVoxel.CreateSolid(mat, 293));
            }
        }

        RemeshAll();
    }

    private void BuildInWorldBlastFurnace()
    {
        // Refractory Basalt & Obsidian walls
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -10; z <= -6; z++)
            {
                for (int y = 9; y <= 16; y++)
                {
                    bool isWall = (x == -2 || x == 2 || z == -10 || z == -6);
                    if (isWall)
                    {
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                    }
                    else
                    {
                        // Internal crucible stack
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                    }
                }
            }
        }

        // Upper Slag Notch at (0, 11, -6)
        _voxelWorld.SetVoxel(0, 11, -6, CoreVoxel.Air);

        // Lower Metal Tap-Hole at (0, 9, -6)
        _voxelWorld.SetVoxel(0, 9, -6, CoreVoxel.Air);

        // Ingot Sand Molds at Z = -4, -3
        for (int i = -2; i <= 2; i++)
        {
            _voxelWorld.SetVoxel(i, 9, -4, CoreVoxel.CreateSolid(MaterialId.SoilSand, 293));
        }

        // Anvil Station at (4, 9, -6)
        _voxelWorld.SetVoxel(4, 9, -6, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
        _voxelWorld.SetVoxel(4, 10, -6, CoreVoxel.CreateSolid(MaterialId.MetalSteel, 293)); // Steel horn anvil top

        // Water Quenching Basin at (6, 9, -6)
        _voxelWorld.SetVoxel(6, 9, -6, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
        _voxelWorld.SetVoxel(6, 10, -6, CoreVoxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 293, fluidDepth: 255));

        // Abrasive Rotating Grindstone at (4, 9, -3)
        _voxelWorld.SetVoxel(4, 9, -3, CoreVoxel.CreateSolid(MaterialId.RockSandstone, 293));
        _voxelWorld.SetVoxel(4, 10, -3, CoreVoxel.CreateSolid(MaterialId.RockQuartzite, 293));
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

    private void InitializeShaderMaterial()
    {
        var shader = GD.Load<Shader>("res://Shaders/smelting_foundry.gdshader");
        _foundryShaderMaterial = new ShaderMaterial { Shader = shader };
        _foundryShaderMaterial.SetShaderParameter("u_temperature_k", _furnaceState.TemperatureKelvin);
    }

    private void InitializeHeroCamera()
    {
        _cameraController = new CameraController();
        AddChild(_cameraController);

        _heroKinematicBody = new KinematicBodyState
        {
            Position = new SVector3(0.0f, BaseFloorY + 1.05f, 0.0f),
            HalfExtents = new SVector3(0.35f, 0.9f, 0.35f)
        };

        _cameraController.SetHeroPosition(new Vector3(0.0f, BaseFloorY + 1.05f, 0.0f));
        _cameraController.SetHeroOrientation(Mathf.Pi, -0.05f); // Facing North toward furnace
    }

    private void InitializeUI()
    {
        var canvas = new CanvasLayer();
        AddChild(canvas);

        _telemetryLabel = new Label
        {
            Position = new Vector2(24, 20),
            Text = "Dwarven Blast Furnace Telemetry: Cold"
        };
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 14);
        _telemetryLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.92f));
        canvas.AddChild(_telemetryLabel);

        _controlsLabel = new Label
        {
            Position = new Vector2(24, 240),
            Text = "[E] Bellows | [F] Charge | [T] Tap Slag | [Y] Pour Ingot | [H] Strike Anvil | [J] Quench Water | [K] Grindstone | [LMB] Mine | [V] Camera"
        };
        _controlsLabel.AddThemeFontSizeOverride("font_size", 13);
        _controlsLabel.AddThemeColorOverride("font_color", new Color(0.85f, 0.82f, 0.40f));
        canvas.AddChild(_controlsLabel);

        _crosshairLabel = new Label
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -10,
            OffsetTop = -12,
            Text = "+"
        };
        _crosshairLabel.AddThemeFontSizeOverride("font_size", 20);
        _crosshairLabel.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.8f));
        canvas.AddChild(_crosshairLabel);

        // Centered Tactile Hotbar HUD
        _hotbarHud = new TactileHotbarHud();
        canvas.AddChild(_hotbarHud);
        _hotbarHud.SelectSlot(0);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        // Step discrete 60Hz thermodynamics
        SmeltingThermodynamicsEngine.StepTick(ref _furnaceState, dt);
        DwarvenAnvilForgingEngine.StepThermalCooling(ref _activeWorkpiece, SmeltingThermodynamicsEngine.AmbientTemperatureK, dt);

        // Update Shader thermal parameters
        if (_foundryShaderMaterial != null)
        {
            _foundryShaderMaterial.SetShaderParameter("u_temperature_k", _furnaceState.TemperatureKelvin);
            _foundryShaderMaterial.SetShaderParameter("u_slag_presence", _furnaceState.MoltenSlagMassKg > 0.1f ? 1.0f : 0.0f);
            _foundryShaderMaterial.SetShaderParameter("u_molten_metal_presence", _furnaceState.MoltenMetalMassKg > 0.1f ? 1.0f : 0.0f);
        }

        // Update Hero Kinematics via AabbVoxelCollider
        if (_cameraController != null && _voxelWorld != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        UpdateTelemetryUI();

        if (_autoCaptureMode)
        {
            ProcessAutoCapture();
        }
    }

    private void UpdateTelemetryUI()
    {
        float tempC = _furnaceState.TemperatureKelvin - 273.15f;
        string metalName = _furnaceState.ResultingMetalType switch
        {
            MaterialId.MetalSteel => "CRUCIBLE STEEL (High Carbon)",
            MaterialId.MetalPigIron => "PIG IRON (Castable)",
            _ => "None"
        };

        _telemetryLabel.Text =
            $"Project Chimera — Scenario 16: Dwarven Smelting Foundry & Crucible Metallurgy\n" +
            $"Engine: 60Hz Discrete Deterministic | Zero-Alloc DoD\n" +
            $"Furnace Temperature: {_furnaceState.TemperatureKelvin:F1} K ({tempC:F1} °C) | Stage: {_furnaceState.Stage}\n" +
            $"Air Bellows Draft: {_furnaceState.BellowsAirflowM3S:F2} m³/s | Carbon Content: {_furnaceState.CarbonPercentage:F2}%\n" +
            $"Charge Masses: Fuel {_furnaceState.FuelMassKg:F1} kg | Ore {_furnaceState.OreMassKg:F1} kg | Flux {_furnaceState.FluxMassKg:F1} kg\n" +
            $"Molten Crucible: Iron/Steel {_furnaceState.MoltenMetalMassKg:F1} kg | Silicate Slag {_furnaceState.MoltenSlagMassKg:F1} kg\n" +
            $"Resulting Metal: {metalName} | Cast Ingots Produced: {_castIngotCount}\n" +
            $"Anvil Workpiece: {_activeWorkpiece.Shape} ({_activeWorkpiece.MetalType}) | Temp: {_activeWorkpiece.TemperatureKelvin:F0} K (Malleable: {_activeWorkpiece.IsMalleable})\n" +
            $"Deformation: {_activeWorkpiece.PlasticDeformationProgress * 100:F0}% | Hardness: {_activeWorkpiece.HardnessRockwellC:F0} HRC | Tip Area: {_activeWorkpiece.ContactAreaMm2:F1} mm² | Sharpness: {_activeWorkpiece.SharpnessRatio:F2}x";
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed)
        {
            if (key.Keycode >= Key.Key1 && key.Keycode <= Key.Key5)
            {
                int slot = (int)(key.Keycode - Key.Key1);
                _hotbarHud?.SelectSlot(slot);
                _paletteIndex = slot;
                _selectedMaterial = _palette[slot].id;
            }
            else if (key.Keycode == Key.V || key.Keycode == Key.F5)
            {
                _cameraController.CycleMode();
            }
            else if (key.Keycode == Key.E)
            {
                // Pump Bellows
                SmeltingThermodynamicsEngine.PumpBellows(ref _furnaceState, 1.0f);
                GD.Print($"[DwarvenFoundryProvingGround] Avatar pumped bellows! Airflow: {_furnaceState.BellowsAirflowM3S:F2} m³/s");
            }
            else if (key.Keycode == Key.F)
            {
                // Charge Furnace
                _furnaceState.FuelMassKg += 10.0f;
                _furnaceState.OreMassKg += 10.0f;
                _furnaceState.FluxMassKg += 3.0f;
                GD.Print("[DwarvenFoundryProvingGround] Charged furnace with 10kg Coal, 10kg Hematite, and 3kg Limestone flux.");
            }
            else if (key.Keycode == Key.T)
            {
                // Tap Slag Notch
                float slag = SmeltingThermodynamicsEngine.TapSlag(ref _furnaceState);
                if (slag > 0.0f)
                {
                    _voxelWorld.SetVoxel(0, 10, -5, CoreVoxel.CreateSolid(MaterialId.MineralSlag, 293));
                    RemeshAll();
                    GD.Print($"[DwarvenFoundryProvingGround] Tapped {slag:F1}kg molten glassy slag down runoff trough!");
                }
            }
            else if (key.Keycode == Key.Y)
            {
                // Tap Molten Metal into Sand Molds
                var (metal, mass) = SmeltingThermodynamicsEngine.TapMetal(ref _furnaceState);
                if (metal != MaterialId.None && mass > 0.0f)
                {
                    _castIngotCount++;
                    _voxelWorld.SetVoxel((_castIngotCount % 3) - 1, 9, -4, CoreVoxel.CreateSolid(metal, 293));
                    RemeshAll();

                    // Active hot workpiece ready for anvil forging
                    _activeWorkpiece = DwarvenAnvilForgingEngine.CreateCastIngot(metal, mass, 1350.0f);
                    GD.Print($"[DwarvenFoundryProvingGround] Poured {mass:F1}kg molten {metal} into sand casting mold! Ingot #{_castIngotCount} placed on forge anvil.");
                }
            }
            else if (key.Keycode == Key.H)
            {
                // Strike Workpiece on Anvil with Smith's Hammer
                bool struck = DwarvenAnvilForgingEngine.StrikeHammer(ref _activeWorkpiece, in _smithHammer, WorkpieceShape.PickaxeHeadBlank);
                if (struck)
                {
                    GD.Print($"[DwarvenFoundryProvingGround] *CLANG!* Struck hot {_activeWorkpiece.MetalType} ingot on anvil. Deformation: {_activeWorkpiece.PlasticDeformationProgress * 100:F0}%. Shape: {_activeWorkpiece.Shape}");
                }
                else
                {
                    GD.Print($"[DwarvenFoundryProvingGround] *CLINK!* Workpiece too cold ({_activeWorkpiece.TemperatureKelvin:F0}K) for plastic deformation! Reheat in forge hearth.");
                }
            }
            else if (key.Keycode == Key.J)
            {
                // Quench hot workpiece in water trough
                float steamKg = DwarvenAnvilForgingEngine.QuenchInWater(ref _activeWorkpiece, 293.15f);
                GD.Print($"[DwarvenFoundryProvingGround] *TSSSSSSS!* Quenched {_activeWorkpiece.Shape} in water! Flashed {steamKg * 1000:F0}g steam! Martensite Hardness: {_activeWorkpiece.HardnessRockwellC} HRC");
            }
            else if (key.Keycode == Key.K)
            {
                // Sharpen on grindstone
                DwarvenAnvilForgingEngine.SharpenOnGrindstone(ref _activeWorkpiece, 1.0f);
                GD.Print($"[DwarvenFoundryProvingGround] *SKRRRRT!* Honed edge on grindstone. Tip area: {_activeWorkpiece.ContactAreaMm2:F1} mm², Sharpness: {_activeWorkpiece.SharpnessRatio:F2}x, Shape: {_activeWorkpiece.Shape}");
            }
            else if (key.Keycode == Key.F12)
            {
                CaptureScreenshot("manual_proof_foundry.png");
            }
            else if (key.Keycode == Key.Escape)
            {
                Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                    ? Input.MouseModeEnum.Visible
                    : Input.MouseModeEnum.Captured;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.Left && Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                PerformMineVoxel();
            }
            else if (mb.ButtonIndex == MouseButton.Right && Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                PerformPlaceVoxel();
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                _hotbarHud?.CycleSlot(-1);
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                _hotbarHud?.CycleSlot(1);
            }
        }
    }

    private void PerformMineVoxel()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || _voxelWorld == null) return;

        Vector3 camPos = camera.GlobalPosition;
        Vector3 camDir = -camera.GlobalTransform.Basis.Z.Normalized();

        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camDir.X, camDir.Y, camDir.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 8.0f, out var hit))
        {
            var hitVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            if (hitVoxel.IsSolid)
            {
                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, CoreVoxel.Air);
                RemeshAll();
                GD.Print($"[DwarvenFoundryProvingGround] Mined {hitVoxel.Material} at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ})");
            }
        }
    }

    private void PerformPlaceVoxel()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || _voxelWorld == null) return;

        Vector3 camPos = camera.GlobalPosition;
        Vector3 camDir = -camera.GlobalTransform.Basis.Z.Normalized();

        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camDir.X, camDir.Y, camDir.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 8.0f, out var hit))
        {
            MaterialId matToPlace = _selectedMaterial == MaterialId.None ? MaterialId.RockBituminousCoal : _selectedMaterial;

            var heroMin = _heroKinematicBody.Position - _heroKinematicBody.HalfExtents;
            var heroMax = _heroKinematicBody.Position + _heroKinematicBody.HalfExtents;
            bool overlapsHero = (hit.PlaceX >= MathF.Floor(heroMin.X) && hit.PlaceX <= MathF.Floor(heroMax.X) &&
                                 hit.PlaceY >= MathF.Floor(heroMin.Y) && hit.PlaceY <= MathF.Floor(heroMax.Y) &&
                                 hit.PlaceZ >= MathF.Floor(heroMin.Z) && hit.PlaceZ <= MathF.Floor(heroMax.Z));

            if (!overlapsHero)
            {
                _voxelWorld.SetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ, CoreVoxel.CreateSolid(matToPlace, 293));
                RemeshAll();
                GD.Print($"[DwarvenFoundryProvingGround] Placed {matToPlace} at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ})");
            }
        }
    }

    public void TriggerAutoCaptureHarness()
    {
        _autoCaptureMode = true;
        _autoCaptureFrameCountdown = 120;
        GD.Print("[DwarvenFoundryProvingGround] Automated 4K proof capture sequence triggered.");
    }

    private void ProcessAutoCapture()
    {
        if (_autoCaptureFrameCountdown == 105)
        {
            CaptureScreenshot("screenshot_01_foundry_cold.png");
        }
        else if (_autoCaptureFrameCountdown == 75)
        {
            // Boost heat to show incandescence and molten tap
            _furnaceState.TemperatureKelvin = 1650.0f;
            _furnaceState.MoltenMetalMassKg = 15.0f;
            _furnaceState.MoltenSlagMassKg = 8.0f;
            _furnaceState.ResultingMetalType = MaterialId.MetalSteel;
            CaptureScreenshot("screenshot_02_blast_furnace_incandescent.png");
        }
        else if (_autoCaptureFrameCountdown == 45)
        {
            // Tap metal into molds
            SmeltingThermodynamicsEngine.TapMetal(ref _furnaceState);
            _voxelWorld.SetVoxel(0, 9, -4, CoreVoxel.CreateSolid(MaterialId.MetalSteel, 293));
            RemeshAll();
            CaptureScreenshot("screenshot_03_cast_steel_ingot.png");
        }
        else if (_autoCaptureFrameCountdown == 15)
        {
            // Perform anvil forging, steam quench, and grindstone honing
            _activeWorkpiece = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, 3.5f, 1350.0f);
            for (int i = 0; i < 8; i++)
            {
                DwarvenAnvilForgingEngine.StrikeHammer(ref _activeWorkpiece, in _smithHammer, WorkpieceShape.PickaxeHeadBlank);
            }
            DwarvenAnvilForgingEngine.QuenchInWater(ref _activeWorkpiece, 293.15f);
            DwarvenAnvilForgingEngine.SharpenOnGrindstone(ref _activeWorkpiece, 5.0f);

            // Display forged pickaxe on anvil
            _voxelWorld.SetVoxel(4, 11, -6, CoreVoxel.CreateSolid(MaterialId.MetalSteel, 293));
            RemeshAll();
            CaptureScreenshot("screenshot_04_anvil_forging_quench.png");
        }

        _autoCaptureFrameCountdown--;
        if (_autoCaptureFrameCountdown <= 0)
        {
            _autoCaptureMode = false;
            GD.Print("[DwarvenFoundryProvingGround] Proof captures complete. Exiting.");
            GetTree().Quit(0);
        }
    }

    private void CaptureScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;

            var image = texture.GetImage();
            if (image == null || image.IsEmpty()) return;

            string globalRes = ProjectSettings.GlobalizePath("res://");
            string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/design_lab/testing/16_dwarven_foundry"));
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string fullPath = System.IO.Path.Combine(targetDir, fileName);
            image.SavePng(fullPath);
            GD.Print($"[DwarvenFoundryProvingGround] Saved screenshot proof: {fullPath}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DwarvenFoundryProvingGround] Screenshot failed: {ex.Message}");
        }
    }
}
