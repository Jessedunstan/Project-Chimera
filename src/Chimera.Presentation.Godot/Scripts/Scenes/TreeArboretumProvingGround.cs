using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Flora;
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
/// Dedicated Universal Tree Arboretum & Procedural Growth Proving Ground.
/// Places all 22 tree species across Dwarf Fortress, Minecraft (incl. Nether & Better MC),
/// and RimWorld in an organized grid in a real procedural seed world by raycasting straight down from above.
/// Features dynamic 60Hz tick simulation with variable simulation speed (0.1x to 100x),
/// live growth progression, and interactive 3D inspection plaques.
/// Adheres strictly to Law I, Law IV, Law V, Law VIII, and Law IX.
/// </summary>
public partial class TreeArboretumProvingGround : Node3D
{
    public const ulong WorldSeed = 1337;
    public const int ChunkSize = 16;
    public const int WorldChunkWidth = 6;
    public const int WorldChunkHeight = 4;
    public const int WorldChunkDepth = 6;

    // Simulation & Voxel Engine
    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private KinematicBodyState _heroKinematicBody;

    // UI & HUD
    private TactileHotbarHud _hotbarHud = null!;
    private MinecraftCommandChat _commandChat = null!;
    private ItemViewerGalleryModal _galleryModal = null!;
    private HolographicBlueprintProjector _hologramProjector = null!;
    private Label _telemetryLabel = null!;
    private Label _speedHudLabel = null!;

    // Time & Tick Speed State
    private float _simSpeedMultiplier = 1.0f;
    private bool _isPaused = false;
    private double _simTickAccumulator = 0.0;
    private ulong _simTickCounter = 0;

    // Active Planted Trees
    private readonly List<TreeSaplingRecord> _livingSaplings = new();
    private readonly List<Label3D> _treePlaques = new();

    public override void _Ready()
    {
        // 1. Initialize Pure C# Authoritative Simulation
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();

        // 2. Generate Real Seed Terrain (Law IV & Law V compliance)
        var strataGen = new GeologicalStratigraphyGenerator(WorldSeed);
        int minCx = -WorldChunkWidth / 2;
        int maxCx = WorldChunkWidth / 2;
        int minCz = -WorldChunkDepth / 2;
        int maxCz = WorldChunkDepth / 2;
        _voxelWorld.GenerateRegion(strataGen, new ChunkCoord(minCx, 0, minCz), new ChunkCoord(maxCx, WorldChunkHeight, maxCz));

        // 3. Voxel Presentation Mesh Builder
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        // Initial meshing
        var dirtyList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, dirtyList);
        foreach (var meshData in dirtyList)
        {
            _voxelPresentation.ApplyChunkMesh(meshData);
        }

        // 4. Setup Lighting
        SetupLighting();

        // 5. Grid Placement of All 22 Tree Species from Sky
        PlantAllTreesInGrid();

        // 6. Camera Controller & Avatar Kinematics
        SetupAvatarAndCamera();

        // 7. HUD & Speed Control Interface
        BuildUserInterface();
    }

    private void SetupLighting()
    {
        var sunLight = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-45, 35, 0),
            LightColor = new Color(1.0f, 0.96f, 0.90f),
            LightEnergy = 1.4f,
            ShadowEnabled = true
        };
        AddChild(sunLight);

        var ambientLight = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(60, -140, 0),
            LightColor = new Color(0.45f, 0.60f, 0.85f),
            LightEnergy = 0.6f
        };
        AddChild(ambientLight);
    }

    private void SetupAvatarAndCamera()
    {
        _cameraController = new CameraController { Name = "CameraController" };
        AddChild(_cameraController);

        // Resolve safe spawn position at origin with Law IV solid footing and 2-block open-air headroom
        int spawnX = 0, spawnZ = 0;
        int groundY = FindSurfaceElevation(spawnX, spawnZ);
        int spawnY = groundY + 1;

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnX + 0.5f, spawnY, spawnZ + 0.5f),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        _cameraController.SetHeroPosition(new Vector3(spawnX + 0.5f, spawnY + CameraController.PlayerEyeHeight, spawnZ + 0.5f));
    }

    private int FindSurfaceElevation(int x, int z)
    {
        // Raycast down from high sky Y=120 to find uppermost solid ground with 2-block open-air headroom (Law IV Primacy)
        for (int y = 120; y >= 2; y--)
        {
            var current = _voxelWorld.GetVoxel(x, y, z);
            var above1 = _voxelWorld.GetVoxel(x, y + 1, z);
            var above2 = _voxelWorld.GetVoxel(x, y + 2, z);
            if (current.IsSolid && !above1.IsSolid && !above2.IsSolid)
            {
                return y;
            }
        }
        return 62; // Fallback
    }

    /// <summary>
    /// Plants all 22 tree species in an organized 5x5 grid around origin.
    /// Raycasts from above sky straight down onto terrain to seat roots naturally on top of land.
    /// </summary>
    private void PlantAllTreesInGrid()
    {
        int speciesCount = 22;
        int cols = 5;
        int spacing = 10; // 10 meters between trees

        for (int i = 0; i < speciesCount; i++)
        {
            var species = (UniversalTreeSpeciesId)(i + 1);

            int col = i % cols;
            int row = i / cols;

            int targetX = (col - cols / 2) * spacing;
            int targetZ = (row - (speciesCount / cols) / 2) * spacing - 15; // Shifted in front of spawn

            // Raycast straight down from sky to find surface ground elevation
            int groundY = FindSurfaceElevation(targetX, targetZ);
            int plantY = groundY + 1;

            // Prepare nutrient-rich fertile silt bed beneath tree roots
            _voxelWorld.SetVoxel(targetX, groundY, targetZ, CoreVoxel.CreateSolid(MaterialId.SoilSilt));
            // Add moisture channel nearby for hydration
            _voxelWorld.SetVoxel(targetX + 1, groundY, targetZ, CoreVoxel.CreateSolid(MaterialId.LiquidWater));

            // Generate Mature Tree
            int blockCount = ProceduralTreeGrowthEngine.GenerateTree(
                _voxelWorld,
                targetX, plantY, targetZ,
                species,
                TreeGrowthStage.Mature,
                (int)WorldSeed + i
            );

            // Create tracking sapling record for dynamic tick simulation
            var sapling = new TreeSaplingRecord(targetX, plantY, targetZ, species, 0, fertility: 1.6f, moisture: 1.0f)
            {
                Stage = TreeGrowthStage.Mature
            };
            _livingSaplings.Add(sapling);

            // 3D Plaque Billboard in front of tree
            var plaque = new Label3D
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 14,
                OutlineSize = 3,
                Modulate = new Color(0.9f, 0.95f, 1.0f),
                OutlineModulate = new Color(0.05f, 0.08f, 0.15f, 0.9f),
                Position = new Vector3(targetX, plantY + 0.8f, targetZ + 2.5f),
                Text = $"🌳 [{i + 1}] {species}\n" +
                       $"Origin: ({targetX}, {plantY}, {targetZ})\n" +
                       $"Stage: Mature | Substrate: SoilSilt (1.6x) | H₂O: 100%\n" +
                       $"Topology: {blockCount} Discrete Micro-Voxels"
            };
            AddChild(plaque);
            _treePlaques.Add(plaque);
        }

        // Remesh dirty chunks for placed trees
        var dirtyList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, dirtyList);
        foreach (var meshData in dirtyList)
        {
            _voxelPresentation.ApplyChunkMesh(meshData);
        }
    }

    private void BuildUserInterface()
    {
        var hudCanvas = new CanvasLayer { Layer = 10 };
        AddChild(hudCanvas);

        // Top-Left Telemetry
        _telemetryLabel = new Label
        {
            Position = new Vector2(24, 20),
            Size = new Vector2(700, 100)
        };
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 14);
        _telemetryLabel.AddThemeColorOverride("font_color", Colors.White);
        hudCanvas.AddChild(_telemetryLabel);

        // Top-Right Sim Speed Controls Panel
        var speedCard = new PanelContainer
        {
            Position = new Vector2(1280 - 330, 20),
            CustomMinimumSize = new Vector2(310, 110)
        };
        var speedStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.12f, 0.18f, 0.90f),
            BorderWidthBottom = 2, BorderWidthLeft = 2,
            BorderWidthRight = 2, BorderWidthTop = 2,
            BorderColor = new Color(0.20f, 0.50f, 0.90f, 0.85f),
            CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6,
            ContentMarginLeft = 10, ContentMarginRight = 10,
            ContentMarginTop = 8, ContentMarginBottom = 8
        };
        speedCard.AddThemeStyleboxOverride("panel", speedStyle);
        hudCanvas.AddChild(speedCard);

        var speedVBox = new VBoxContainer();
        speedVBox.AddThemeConstantOverride("separation", 6);
        speedCard.AddChild(speedVBox);

        _speedHudLabel = new Label
        {
            Text = "⏱️ SIMULATION TICK SPEED: 1.0x",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _speedHudLabel.AddThemeFontSizeOverride("font_size", 13);
        _speedHudLabel.AddThemeColorOverride("font_color", new Color(0.0f, 0.95f, 1.0f));
        speedVBox.AddChild(_speedHudLabel);

        var speedBtnRow = new HBoxContainer();
        speedBtnRow.AddThemeConstantOverride("separation", 4);
        speedVBox.AddChild(speedBtnRow);

        CreateSpeedButton(speedBtnRow, "0.1x", 0.1f);
        CreateSpeedButton(speedBtnRow, "1x", 1.0f);
        CreateSpeedButton(speedBtnRow, "5x", 5.0f);
        CreateSpeedButton(speedBtnRow, "20x", 20.0f);
        CreateSpeedButton(speedBtnRow, "100x", 100.0f);

        var pauseRow = new HBoxContainer();
        pauseRow.AddThemeConstantOverride("separation", 6);
        speedVBox.AddChild(pauseRow);

        var pauseBtn = new Button { Text = "⏸️ PAUSE / RESUME [P]", CustomMinimumSize = new Vector2(140, 26) };
        pauseBtn.AddThemeFontSizeOverride("font_size", 11);
        pauseBtn.Pressed += TogglePause;
        pauseRow.AddChild(pauseBtn);

        var openInvBtn = new Button { Text = "🎒 INVENTORY [I]", CustomMinimumSize = new Vector2(130, 26) };
        openInvBtn.AddThemeFontSizeOverride("font_size", 11);
        openInvBtn.Pressed += () => _galleryModal.ToggleModal();
        pauseRow.AddChild(openInvBtn);

        // Holographic Blueprint Projector for Commander Mode
        _hologramProjector = new HolographicBlueprintProjector { Name = "BlueprintProjector" };
        AddChild(_hologramProjector);

        // Bottom Hotbar with Double-Tap Support
        _hotbarHud = new TactileHotbarHud { Name = "ArboretumHotbar" };
        hudCanvas.AddChild(_hotbarHud);

        // Command Chat
        _commandChat = new MinecraftCommandChat { Name = "CommandChat" };
        _commandChat.OnCommandExecuted += HandleChatCommand;
        hudCanvas.AddChild(_commandChat);

        // Inventory Modal
        _galleryModal = new ItemViewerGalleryModal { Name = "GalleryModal" };
        _galleryModal.OnItemEquipped += (itemDef) =>
        {
            int slot = _hotbarHud.ActiveSlotNumber - 1;
            _hotbarHud.SetSlotItem(slot, itemDef.Key, itemDef.DisplayName, itemDef.Description, itemDef.Key);
            _galleryModal.CloseModal();
            _commandChat.AddLogMessage($"[color=#00e5ff][Inventory][/color] Equipped [b]{itemDef.DisplayName}[/b] into Slot {slot + 1}.");
        };
        _galleryModal.OnBlueprintSelected += (bp) =>
        {
            _hologramProjector.SetBlueprint(bp);
            if (_cameraController != null && _cameraController.Mode != CameraMode.CommanderOrbit)
            {
                _cameraController.CycleMode();
            }
            _commandChat?.AddLogMessage($"[color=#00e5ff][Architect][/color] Blueprint selected: [b]{bp.DisplayName}[/b] ({bp.SizeX}x{bp.SizeY}x{bp.SizeZ}). Move cursor to position, press [R] to rotate, [Left-Click] to stamp construction!");
        };
        _galleryModal.OnViewSwapRequested += () =>
        {
            _cameraController?.CycleMode();
        };
        hudCanvas.AddChild(_galleryModal);
    }

    private void CreateSpeedButton(HBoxContainer parent, string text, float speed)
    {
        var btn = new Button { Text = text, CustomMinimumSize = new Vector2(52, 26) };
        btn.AddThemeFontSizeOverride("font_size", 11);
        btn.Pressed += () => SetSimulationSpeed(speed);
        parent.AddChild(btn);
    }

    public void SetSimulationSpeed(float speed)
    {
        _simSpeedMultiplier = speed;
        _isPaused = false;
        UpdateSpeedHud();
        _commandChat?.AddLogMessage($"[color=#00e5ff][Time][/color] Simulation speed set to [b]{_simSpeedMultiplier:F1}x[/b].");
    }

    public void TogglePause()
    {
        _isPaused = !_isPaused;
        UpdateSpeedHud();
        _commandChat?.AddLogMessage(_isPaused
            ? "[color=#ffd54f][Time][/color] Simulation paused [Esc]."
            : $"[color=#81c784][Time][/color] Simulation resumed at {_simSpeedMultiplier:F1}x [Esc].");
    }

    private void UpdateSpeedHud()
    {
        if (_speedHudLabel == null) return;
        if (_isPaused)
        {
            _speedHudLabel.Text = "⏱️ SIMULATION TICK SPEED: PAUSED";
            _speedHudLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.35f, 0.35f));
        }
        else
        {
            _speedHudLabel.Text = $"⏱️ SIMULATION TICK SPEED: {_simSpeedMultiplier:F1}x";
            _speedHudLabel.AddThemeColorOverride("font_color", new Color(0.0f, 0.95f, 1.0f));
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        // 1. Hero Locomotion
        if (_cameraController != null && _voxelWorld != null && !_commandChat.IsOpen && !_galleryModal.IsModalOpen)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        // 2. Advance Dynamic Tree Growth Simulation
        if (!_isPaused && _simSpeedMultiplier > 0f)
        {
            _simTickAccumulator += dt * _simSpeedMultiplier * 60.0; // 60Hz discrete ticks
            int ticksToProcess = (int)_simTickAccumulator;
            _simTickAccumulator -= ticksToProcess;

            if (ticksToProcess > 0)
            {
                _simTickCounter += (ulong)ticksToProcess;
                AdvanceTreeGrowth(ticksToProcess);
            }
        }

        // 3. Update Screen HUD
        UpdateHud();
    }

    private void AdvanceTreeGrowth(int deltaTicks)
    {
        bool anyRemeshNeeded = false;

        for (int i = 0; i < _livingSaplings.Count; i++)
        {
            var sapling = _livingSaplings[i];
            bool stageUpgraded = ProceduralTreeGrowthEngine.TickGrowth(
                _voxelWorld,
                ref sapling,
                _simTickCounter,
                (int)WorldSeed + i
            );
            _livingSaplings[i] = sapling;

            if (stageUpgraded)
            {
                anyRemeshNeeded = true;
                if (i < _treePlaques.Count)
                {
                    _treePlaques[i].Text = $"🌳 [{i + 1}] {sapling.Species}\n" +
                                           $"Origin: ({sapling.X}, {sapling.Y}, {sapling.Z})\n" +
                                           $"Stage: {sapling.Stage} | Substrate: SoilSilt ({sapling.SoilFertility:F1}x) | H₂O: {(sapling.MoistureLevel * 100):F0}%\n" +
                                           $"Growth Progress: {(sapling.GrowthProgress * 100):F0}%";
                }
            }
        }

        if (anyRemeshNeeded)
        {
            var dirtyList = new List<ChunkMeshData>();
            _voxelWorld.RemeshDirty(_mesher, dirtyList);
            foreach (var meshData in dirtyList)
            {
                _voxelPresentation.ApplyChunkMesh(meshData);
            }
        }

        // 3. Update Blueprint Hologram Position
        if (_hologramProjector != null && _hologramProjector.HasActiveBlueprint)
        {
            UpdateBlueprintHologramPosition();
        }
    }

    private void UpdateBlueprintHologramPosition()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || _voxelWorld == null || _hologramProjector == null || !_hologramProjector.HasActiveBlueprint)
            return;

        Vector3 rayOrigin, rayDir;
        if (_cameraController != null && _cameraController.Mode == CameraMode.CommanderOrbit)
        {
            var mousePos = GetViewport().GetMousePosition();
            rayOrigin = camera.ProjectRayOrigin(mousePos);
            rayDir = camera.ProjectRayNormal(mousePos);
        }
        else
        {
            rayOrigin = camera.GlobalPosition;
            rayDir = -camera.GlobalTransform.Basis.Z.Normalized();
        }

        var origin = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
        var dir = new SVector3(rayDir.X, rayDir.Y, rayDir.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 60.0f, out var hit))
        {
            _hologramProjector.UpdateCursorPosition(new Vector3(hit.PlaceX, hit.PlaceY, hit.PlaceZ), _voxelWorld);
        }
    }

    private void UpdateHud()
    {
        if (_telemetryLabel == null || _cameraController == null) return;

        string activeTool = _hotbarHud?.ActiveItem?.Name ?? "Empty Hand";
        _telemetryLabel.Text = $"PROJECT CHIMERA — UNIVERSAL TREE ARBORETUM & GROWTH PROVING GROUND\n" +
                               $"World Seed: {WorldSeed} (22 Species Placed in Grid from Sky) | 60Hz DoD Sim\n" +
                               $"FPS: {Engine.GetFramesPerSecond():F1} | Camera: {_cameraController.Mode} [V toggle]\n" +
                               $"Active Slot: [{_hotbarHud?.ActiveSlotNumber}{(_hotbarHud?.IsActiveSlotTier2 == true ? "B" : "")}] {activeTool} | [I] Inventory | [Esc] Pause | [-/+] Speed";
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_commandChat != null && _commandChat.IsOpen) return;

        // Blueprint Hologram placement input takes precedence
        if (_hologramProjector != null && _hologramProjector.HasActiveBlueprint)
        {
            if (@event is InputEventKey bpKey && bpKey.Pressed && !bpKey.Echo)
            {
                if (bpKey.Keycode == Key.R)
                {
                    _hologramProjector.Rotate(1);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                else if (bpKey.Keycode == Key.Escape)
                {
                    _hologramProjector.CancelPlacement();
                    _commandChat?.AddLogMessage("[color=#ffd54f][Architect][/color] Blueprint placement cancelled.");
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
            else if (@event is InputEventMouseButton bpMb && bpMb.Pressed)
            {
                if (bpMb.ButtonIndex == MouseButton.Left)
                {
                    var bp = _hologramProjector.ActiveBlueprint;
                    var origin = _hologramProjector.CurrentOriginVoxel;
                    if (_hologramProjector.TryPlace(_voxelWorld))
                    {
                        var remeshList = new List<ChunkMeshData>();
                        _voxelWorld.RemeshDirty(_mesher, remeshList);
                        foreach (var meshData in remeshList)
                        {
                            _voxelPresentation.ApplyChunkMesh(meshData);
                        }
                        _commandChat?.AddLogMessage($"[color=#00e5ff][Architect][/color] Successfully constructed [b]{bp?.DisplayName}[/b] at ({origin.X}, {origin.Y}, {origin.Z})!");
                    }
                    _hologramProjector.CancelPlacement();
                    GetViewport().SetInputAsHandled();
                    return;
                }
                else if (bpMb.ButtonIndex == MouseButton.Right)
                {
                    _hologramProjector.CancelPlacement();
                    _commandChat?.AddLogMessage("[color=#ffd54f][Architect][/color] Blueprint placement cancelled.");
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
        }

        if (_galleryModal != null && _galleryModal.IsModalOpen)
        {
            if (@event is InputEventKey modalKey && modalKey.Pressed && !modalKey.Echo)
            {
                if (modalKey.Keycode == Key.I || modalKey.Keycode == Key.Escape)
                {
                    _galleryModal.CloseModal();
                    GetViewport().SetInputAsHandled();
                }
                else if (modalKey.Keycode == Key.V || modalKey.Keycode == Key.F5)
                {
                    _cameraController?.CycleMode();
                    GetViewport().SetInputAsHandled();
                }
            }
            return;
        }

        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            switch (keyEvent.Keycode)
            {
                case Key.Key1:
                case Key.Key2:
                case Key.Key3:
                case Key.Key4:
                case Key.Key5:
                case Key.Key6:
                case Key.Key7:
                case Key.Key8:
                case Key.Key9:
                    int slotIdx = (int)(keyEvent.Keycode - Key.Key1);
                    _hotbarHud?.SelectSlot(slotIdx);
                    break;

                case Key.I:
                    _galleryModal?.ToggleModal();
                    break;

                case Key.Escape:
                    TogglePause();
                    break;

                case Key.Minus:
                    SetSimulationSpeed(MathF.Max(0.1f, _simSpeedMultiplier * 0.5f));
                    break;

                case Key.Equal: // Plus key without shift
                    SetSimulationSpeed(MathF.Min(200f, _simSpeedMultiplier * 2.0f));
                    break;

                case Key.V:
                case Key.F5:
                    _cameraController?.CycleMode();
                    break;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                PerformMineVoxel();
            }
            else if (mb.ButtonIndex == MouseButton.Right)
            {
                PerformPlantSapling();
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

                var remeshList = new List<ChunkMeshData>();
                _voxelWorld.RemeshDirty(_mesher, remeshList);
                foreach (var meshData in remeshList)
                {
                    _voxelPresentation.ApplyChunkMesh(meshData);
                }

                _commandChat?.AddLogMessage($"[color=#81c784][Mine][/color] Fractured {hitVoxel.Material} at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}).");
            }
        }
    }

    private void PerformPlantSapling()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || _voxelWorld == null) return;

        Vector3 camPos = camera.GlobalPosition;
        Vector3 camDir = -camera.GlobalTransform.Basis.Z.Normalized();

        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camDir.X, camDir.Y, camDir.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 8.0f, out var hit))
        {
            // Plant a new living sapling at hit position
            var sapling = ProceduralTreeGrowthEngine.PlantSapling(
                _voxelWorld,
                hit.PlaceX, hit.PlaceY, hit.PlaceZ,
                UniversalTreeSpeciesId.TowerCap,
                _simTickCounter
            );
            _livingSaplings.Add(sapling);

            var remeshList = new List<ChunkMeshData>();
            _voxelWorld.RemeshDirty(_mesher, remeshList);
            foreach (var meshData in remeshList)
            {
                _voxelPresentation.ApplyChunkMesh(meshData);
            }

            _commandChat?.AddLogMessage($"[color=#81c784][Flora][/color] Planted living Tower Cap sapling at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ})! Will grow continuously.");
        }
    }

    private void HandleChatCommand(string cmd)
    {
        string trimmed = cmd.Trim();
        if (trimmed.StartsWith("/")) trimmed = trimmed.Substring(1);

        string[] parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        string verb = parts[0].ToLowerInvariant();
        switch (verb)
        {
            case "speed":
                if (parts.Length > 1 && float.TryParse(parts[1], out float spd))
                {
                    SetSimulationSpeed(spd);
                }
                else
                {
                    _commandChat.AddLogMessage($"[color=#ffd54f]Usage:[/color] /speed <multiplier> (e.g. /speed 5)");
                }
                break;
            case "pause":
                TogglePause();
                break;
            case "help":
                _commandChat.AddLogMessage("[color=#00e5ff]Arboretum Commands:[/color]\n" +
                    "  [b]/speed <val>[/b] - Set simulation speed (0.1 to 100)\n" +
                    "  [b]/pause[/b] - Pause/Resume simulation\n" +
                    "  [b]/clear[/b] - Clear chat history");
                break;
        }
    }
}
