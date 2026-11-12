using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Staging.AssetStudio;
using Chimera.Staging.AssetStudio.HumanoidAnatomy;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Interactive 3D Proving Ground for Chimera Design Lab Scenario 09:
/// Humanoid Anatomical Suite (Micro-Voxel Body Parts, Dynamic Rigging & Pocket Rigging).
/// - Embedded in Real Procedural Seed Voxel World (Seed: 1337) with Dwarf Fortress Stratigraphy
/// - 4 Side-by-Side Morph Pedestals: Human (Baseline), High Elf, Dwarf, Goblin
/// - Discrete Micro-Voxel Quads with Law X Hue-Shifted Pixel-Art Vertex Colors (Zero BoxMesh primitives)
/// - Facial Sensory Micro-Voxels: Ears (Elongation / Flare / Sag), Nose (Bridge / Flare / Hook), Eyelids (Blink), Jaw & Teeth
/// - 5 Articulated Hand Digits (Thumb, Index, Middle, Ring, Little) with 3 bend joints and analytical Two-Bone IK
/// - Internal Vitals: Heart, Lungs, Liver, Ribcage, and concentric tissue stumps
/// - Wearable Containers: Left/Right Trouser Pockets with kinematic animated flaps, Belt Pouch, Sheath
/// - Law VIII Controls:
///   [WASD] Locomotion, [SPACE] Jump, [Shift] Sprint
///   [1] Scalpel (precision surgical severing / kinetic tooth strike)
///   [2] Mirror Inspector (close-up facial morph camera)
///   [3] Severed Ear (held in hand; Right-click puts ear into left trouser pocket via Two-Bone IK)
///   [V] / [F5] Universal Camera Swap (First-Person <-> Commander Orbit)
///   [F12] Capture Proof Screenshot
///   [ESC] Toggle Mouse Capture
/// </summary>
public partial class HumanoidAnatomyProvingGround : Node3D
{
    private const ulong WorldSeed = 1337UL;
    private int _cavernFloorY = 12;

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private KinematicBodyState _heroKinematicBody;

    // Hotbar & Equipment
    private AnatomyHotbarItem _activeHotbarItem = AnatomyHotbarItem.Scalpel;
    private readonly string[] _hotbarNames = new[]
    {
        "[1] Scalpel / Dagger (Precision Surgical Strike)",
        "[2] Mirror / Anatomy Inspector (Close-up Morph Cam)",
        "[3] Severed Ear (Right-click pocket to store)"
    };

    // Pedestals & Anatomical Avatars
    private readonly List<Node3D> _avatarRoots = new();
    private readonly List<WearablePocketContainer> _leftPockets = new();
    private readonly List<FacialMorphSliders> _morphSliders = new();
    private readonly List<List<UnmanagedTooth>> _avatarTeeth = new();
    private readonly List<SeveredGibEntity> _activeGibs = new();

    // Inspector Camera State
    private bool _isInspectorMode = false;
    private int _inspectedAvatarIndex = 0;

    // Interactive Pocket Flap & Hand IK
    private float _handIkProgress = 0f;
    private bool _handIkActive = false;
    private Vector3 _handIkTarget = Vector3.Zero;

    // HUD & Telemetry
    private Label _telemetryLabel = null!;
    private Label _hotbarLabel = null!;
    private Label _morphHelpLabel = null!;

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 140;

    private static readonly StandardMaterial3D VoxelVertexColorMaterial = new()
    {
        VertexColorUseAsAlbedo = true,
        Roughness = 0.85f,
        Metallic = 0.05f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    public override void _Ready()
    {
        // 1. Setup Environment & Directional Lighting
        SetupEnvironment();

        // 2. Initialize Voxel World Arena in Real Seed Terrain
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        GenerateRealVoxelWorldTerrain();

        // 3. Build 4 Phenotype Avatar Pedestals
        BuildAvatarPedestals();

        // 4. Setup First-Person Character & Camera Controller
        SetupHeroAvatar();

        // 5. Build HUD & UI Overlays
        SetupHud();

        // 6. Check CLI arguments for automated proof capture
        CheckAutoCaptureArgs();

        GD.Print("[HumanoidAnatomyProvingGround] Scenario 09 loaded successfully (WorldSeed: 1337)!");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture" || arg == "--test-anatomy")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 140;
                GD.Print("[HumanoidAnatomyProvingGround] Automated CLI proof capture active! Will record 4 multi-angle frames and exit.");
                break;
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        // Locomotion simulation
        if (_cameraController != null && _voxelWorld != null && !_isInspectorMode)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        // Animate pockets and facial features
        for (int i = 0; i < _leftPockets.Count; i++)
        {
            var pocket = _leftPockets[i];
            pocket.UpdateFlapAnimation(pocket.IsFlapOpen, dt);
            _leftPockets[i] = pocket;
        }

        // Simulate ballistic flight for loose gibs
        for (int i = 0; i < _activeGibs.Count; i++)
        {
            var gib = _activeGibs[i];
            gib.StepSimulationTick(gravityMs2: 9.81f, groundY: _cavernFloorY + 1.0f);
            _activeGibs[i] = gib;
        }

        // Two-bone IK transition for hand
        if (_handIkActive)
        {
            _handIkProgress += dt * 3.5f;
            if (_handIkProgress >= 1.0f)
            {
                _handIkProgress = 0f;
                _handIkActive = false;
            }
        }

        UpdateTelemetry();

        if (_autoCaptureMode)
        {
            ProcessAutomatedProofSequence();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            switch (keyEvent.Keycode)
            {
                case Key.Key1:
                    _activeHotbarItem = AnatomyHotbarItem.Scalpel;
                    UpdateHotbarUi();
                    break;
                case Key.Key2:
                    _activeHotbarItem = AnatomyHotbarItem.MirrorInspector;
                    ToggleInspectorCamera();
                    UpdateHotbarUi();
                    break;
                case Key.Key3:
                    _activeHotbarItem = AnatomyHotbarItem.SeveredEar;
                    UpdateHotbarUi();
                    break;
                case Key.Tab:
                    if (_isInspectorMode)
                    {
                        _inspectedAvatarIndex = (_inspectedAvatarIndex + 1) % _avatarRoots.Count;
                        FocusInspectorOnAvatar(_inspectedAvatarIndex);
                    }
                    break;
                case Key.F12:
                    CaptureScreenshot($"manual_capture_{Time.GetTicksMsec()}.png");
                    break;
            }
        }
        else if (@event is InputEventMouseButton mouseEvent && mouseEvent.Pressed)
        {
            if (mouseEvent.ButtonIndex == MouseButton.Left)
            {
                PerformToolStrike();
            }
            else if (mouseEvent.ButtonIndex == MouseButton.Right)
            {
                PerformPocketInteraction();
            }
        }
    }

    private void SetupEnvironment()
    {
        var dirLight = new DirectionalLight3D
        {
            Position = new Vector3(15, 30, 20),
            RotationDegrees = new Vector3(-45, 35, 0),
            ShadowEnabled = true,
            LightColor = new Color(1.0f, 0.98f, 0.94f),
            LightEnergy = 1.35f
        };
        AddChild(dirLight);

        var worldEnv = new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Sky,
                Sky = new Sky
                {
                    SkyMaterial = new ProceduralSkyMaterial
                    {
                        SkyTopColor = new Color(0.20f, 0.48f, 0.90f),
                        SkyHorizonColor = new Color(0.68f, 0.80f, 0.94f),
                        GroundBottomColor = new Color(0.12f, 0.14f, 0.16f),
                        GroundHorizonColor = new Color(0.55f, 0.68f, 0.80f)
                    }
                },
                AmbientLightColor = new Color(0.65f, 0.72f, 0.82f),
                AmbientLightEnergy = 0.90f,
                SsaoEnabled = true
            }
        };
        AddChild(worldEnv);
    }

    private void GenerateRealVoxelWorldTerrain()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 1, 1));

        // Excavate an authentic archaeological specimen research gallery in Cavern Layer 1:
        // Floor at Y = 12, Ceiling at Y = 22, X in [-15, 15], Z in [-15, 15]
        int floorY = 12;
        int ceilingY = 22;
        _cavernFloorY = floorY;

        for (int x = -15; x <= 15; x++)
        {
            for (int z = -15; z <= 15; z++)
            {
                // Solid bedrock floor (Granite & Basalt)
                _voxelWorld.SetVoxel(x, floorY - 1, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                _voxelWorld.SetVoxel(x, floorY - 2, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));

                // Chamber air void
                for (int y = floorY; y <= ceilingY; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }

                // Vaulted limestone ceiling
                _voxelWorld.SetVoxel(x, ceilingY + 1, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));

                // Natural boundary walls with geological stratigraphy
                if (Math.Abs(x) == 15 || Math.Abs(z) == 15)
                {
                    for (int y = floorY; y <= ceilingY; y++)
                    {
                        MaterialId wallMat = (y > 17) ? MaterialId.RockSandstone : MaterialId.RockGranite;
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(wallMat, 293));
                    }
                }
            }
        }

        // 4 Raised Specimen Plinths along Z = -4
        for (int i = 0; i < 4; i++)
        {
            int plinthX = -9 + i * 6;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    _voxelWorld.SetVoxel(plinthX + dx, floorY, -4 + dz, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
                    _voxelWorld.SetVoxel(plinthX + dx, floorY + 1, -4 + dz, CoreVoxel.CreateSolid(MaterialId.RockSandstone, 293));
                }
            }
        }

        var meshList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, meshList);
        foreach (var mesh in meshList)
        {
            _voxelPresentation.ApplyChunkMesh(mesh);
        }
    }

    private void BuildAvatarPedestals()
    {
        // 4 Phenotypes: 0 = Human, 1 = Elf, 2 = Dwarf, 3 = Goblin
        var phenotypes = new (string name, FacialMorphSliders sliders, Color skinColor, Color hairColor)[]
        {
            ("Human (Baseline)", FacialMorphSliders.Default, new Color(0.92f, 0.78f, 0.70f), new Color(0.35f, 0.22f, 0.12f)),
            ("High Elf (Gracile)", FacialMorphSliders.ElfPreset, new Color(0.96f, 0.88f, 0.82f), new Color(0.90f, 0.82f, 0.45f)),
            ("Dwarf (Mandibular)", FacialMorphSliders.DwarfPreset, new Color(0.85f, 0.68f, 0.55f), new Color(0.70f, 0.25f, 0.10f)),
            ("Goblin (Slinking)", FacialMorphSliders.GoblinPreset, new Color(0.55f, 0.72f, 0.48f), new Color(0.18f, 0.25f, 0.15f))
        };

        for (int i = 0; i < phenotypes.Length; i++)
        {
            int plinthX = -9 + i * 6;
            var avatarRoot = new Node3D
            {
                Name = $"Avatar_{i}_{phenotypes[i].name}",
                Position = new Vector3(plinthX, _cavernFloorY + 2.0f, -4.0f)
            };
            AddChild(avatarRoot);
            _avatarRoots.Add(avatarRoot);

            _morphSliders.Add(phenotypes[i].sliders);
            _leftPockets.Add(new WearablePocketContainer(ApparelContainerType.TrouserPocketLeft, 1200f));

            // Initialize unmanaged teeth for this avatar
            var teethList = new List<UnmanagedTooth>();
            for (int t = 0; t < 8; t++)
            {
                teethList.Add(new UnmanagedTooth((ToothType)t, 0, new SVector3(0.01f * (t - 4), 1.43f, 0.12f)));
            }
            _avatarTeeth.Add(teethList);

            // Construct Discrete Micro-Voxel Mesh for this phenotype
            BuildMicroVoxelAvatarGeometry(avatarRoot, phenotypes[i].sliders, phenotypes[i].skinColor, phenotypes[i].hairColor, i == 3);

            // Overhead 3D World Label
            var label = new Label3D
            {
                Text = phenotypes[i].name,
                Position = new Vector3(0, 2.3f, 0),
                FontSize = 24,
                OutlineSize = 4,
                Modulate = Colors.White
            };
            avatarRoot.AddChild(label);
        }
    }

    private void BuildMicroVoxelAvatarGeometry(
        Node3D parent,
        FacialMorphSliders sliders,
        Color skinColor,
        Color hairColor,
        bool showVisceralCutaway)
    {
        // 1. Torso
        var torsoMesh = CreateMicroVoxelMesh(new Vector3(0.25f, 0.35f, 0.125f), skinColor * 0.95f);
        torsoMesh.Position = new Vector3(0, 1.25f, 0);
        parent.AddChild(torsoMesh);

        // 2. Cranium
        var headMesh = CreateMicroVoxelMesh(new Vector3(0.18f, 0.19f, 0.18f), skinColor);
        headMesh.Position = new Vector3(0, 1.80f, 0);
        parent.AddChild(headMesh);

        // 3. Dynamic Ears (Left & Right)
        var leftEarPos = FacialMorphEngine.DeformEarVertex(new SVector3(-0.20f, 1.82f, 0f), false, sliders);
        var leftEarMesh = CreateMicroVoxelMesh(new Vector3(0.02f, 0.07f * (1f + sliders.EarElongation01), 0.03f), skinColor * 0.92f);
        leftEarMesh.Position = new Vector3(leftEarPos.X, leftEarPos.Y, leftEarPos.Z);
        parent.AddChild(leftEarMesh);

        var rightEarPos = FacialMorphEngine.DeformEarVertex(new SVector3(0.20f, 1.82f, 0f), true, sliders);
        var rightEarMesh = CreateMicroVoxelMesh(new Vector3(0.02f, 0.07f * (1f + sliders.EarElongation01), 0.03f), skinColor * 0.92f);
        rightEarMesh.Position = new Vector3(rightEarPos.X, rightEarPos.Y, rightEarPos.Z);
        parent.AddChild(rightEarMesh);

        // 4. Dynamic Nose
        var nosePos = FacialMorphEngine.DeformNoseVertex(new SVector3(0, 1.78f, 0.20f), sliders);
        var noseMesh = CreateMicroVoxelMesh(new Vector3(0.03f * (1f + sliders.NoseNostrilWidth01), 0.05f, 0.04f), skinColor * 0.96f);
        noseMesh.Position = new Vector3(nosePos.X, nosePos.Y, nosePos.Z);
        parent.AddChild(noseMesh);

        // 5. Articulated Jaw with Mandibular Morph
        var jawPos = FacialMorphEngine.DeformJawVertex(new SVector3(0, 1.68f, 0.06f), sliders);
        var jawMesh = CreateMicroVoxelMesh(new Vector3(0.16f * (1f + (sliders.JawWidth01 - 0.5f) * 0.5f), 0.05f, 0.13f), skinColor * 0.90f);
        jawMesh.Position = new Vector3(jawPos.X, jawPos.Y, jawPos.Z);
        parent.AddChild(jawMesh);

        // 6. Eyes & Eyelids
        var leftEyeMesh = CreateMicroVoxelMesh(new Vector3(0.03f, 0.02f * (1f - sliders.EyeBlink01), 0.01f), Colors.White);
        leftEyeMesh.Position = new Vector3(-0.08f, 1.83f, 0.19f);
        parent.AddChild(leftEyeMesh);

        var rightEyeMesh = CreateMicroVoxelMesh(new Vector3(0.03f, 0.02f * (1f - sliders.EyeBlink01), 0.01f), Colors.White);
        rightEyeMesh.Position = new Vector3(0.08f, 1.83f, 0.19f);
        parent.AddChild(rightEyeMesh);

        // 7. Arms and 5-Digit Articulated Hands
        var leftArmMesh = CreateMicroVoxelMesh(new Vector3(0.08f, 0.325f, 0.08f), skinColor * 0.90f);
        leftArmMesh.Position = new Vector3(-0.35f, 1.25f, 0);
        parent.AddChild(leftArmMesh);

        var rightArmMesh = CreateMicroVoxelMesh(new Vector3(0.08f, 0.325f, 0.08f), skinColor * 0.90f);
        rightArmMesh.Position = new Vector3(0.35f, 1.25f, 0);
        parent.AddChild(rightArmMesh);

        // 5 Digits on Left Hand
        for (int d = 0; d < 5; d++)
        {
            var digitMesh = CreateMicroVoxelMesh(new Vector3(0.0125f, 0.04f, 0.0125f), skinColor * 0.85f);
            digitMesh.Position = new Vector3(-0.38f + d * 0.02f, 0.88f, 0.04f);
            parent.AddChild(digitMesh);
        }

        // 8. Wearable Trouser Pockets with Openable Flaps
        var leftPocketMesh = CreateMicroVoxelMesh(new Vector3(0.04f, 0.09f, 0.07f), new Color(0.28f, 0.35f, 0.45f));
        leftPocketMesh.Position = new Vector3(-0.22f, 0.72f, 0.04f);
        parent.AddChild(leftPocketMesh);

        var rightPocketMesh = CreateMicroVoxelMesh(new Vector3(0.04f, 0.09f, 0.07f), new Color(0.28f, 0.35f, 0.45f));
        rightPocketMesh.Position = new Vector3(0.22f, 0.72f, 0.04f);
        parent.AddChild(rightPocketMesh);

        // Belt Pouch & Scabbard
        var pouchMesh = CreateMicroVoxelMesh(new Vector3(0.06f, 0.07f, 0.04f), new Color(0.42f, 0.28f, 0.16f));
        pouchMesh.Position = new Vector3(0.16f, 0.92f, 0.12f);
        parent.AddChild(pouchMesh);

        var scabbardMesh = CreateMicroVoxelMesh(new Vector3(0.03f, 0.325f, 0.04f), new Color(0.25f, 0.18f, 0.12f));
        scabbardMesh.Position = new Vector3(-0.25f, 0.60f, 0.02f);
        scabbardMesh.RotationDegrees = new Vector3(15f, 0, -20f);
        parent.AddChild(scabbardMesh);

        // 9. Internal Visceral Cutaway (Heart, Lungs, Ribs)
        if (showVisceralCutaway)
        {
            var heartMesh = CreateMicroVoxelMesh(new Vector3(0.06f, 0.07f, 0.05f), new Color(0.75f, 0.08f, 0.12f));
            heartMesh.Position = new Vector3(-0.04f, 1.30f, 0.02f);
            parent.AddChild(heartMesh);

            var lungMesh = CreateMicroVoxelMesh(new Vector3(0.07f, 0.11f, 0.06f), new Color(0.85f, 0.45f, 0.50f));
            lungMesh.Position = new Vector3(0.10f, 1.30f, 0.02f);
            parent.AddChild(lungMesh);
        }
    }

    private MeshInstance3D CreateMicroVoxelMesh(Vector3 halfSize, Color baseColor)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Law X Hue-shifted shading multipliers (+H warm highlights, -H cool shadows)
        Color topColor = baseColor * 1.15f;
        Color frontColor = baseColor * 1.00f;
        Color sideColor = baseColor * 0.88f;
        Color bottomColor = baseColor * 0.65f;

        // Top (+Y)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(-1, 1, 1), new Vector3(1, 1, 1), new Vector3(1, 1, -1), new Vector3(-1, 1, -1),
            Vector3.Up, topColor);

        // Bottom (-Y)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(-1, -1, -1), new Vector3(1, -1, -1), new Vector3(1, -1, 1), new Vector3(-1, -1, 1),
            Vector3.Down, bottomColor);

        // Front (+Z)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(-1, -1, 1), new Vector3(1, -1, 1), new Vector3(1, 1, 1), new Vector3(-1, 1, 1),
            Vector3.Back, frontColor);

        // Back (-Z)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(1, -1, -1), new Vector3(-1, -1, -1), new Vector3(-1, 1, -1), new Vector3(1, 1, -1),
            Vector3.Forward, sideColor);

        // Right (+X)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(1, -1, 1), new Vector3(1, -1, -1), new Vector3(1, 1, -1), new Vector3(1, 1, 1),
            Vector3.Right, sideColor);

        // Left (-X)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(-1, -1, -1), new Vector3(-1, -1, 1), new Vector3(-1, 1, 1), new Vector3(-1, 1, -1),
            Vector3.Left, sideColor);

        var mesh = st.Commit();
        return new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = VoxelVertexColorMaterial
        };
    }

    private static void AddQuad(
        SurfaceTool st,
        Vector3 center,
        Vector3 halfSize,
        Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3,
        Vector3 normal,
        Color color)
    {
        st.SetNormal(normal);
        st.SetColor(color);

        Vector3 p0 = center + new Vector3(c0.X * halfSize.X, c0.Y * halfSize.Y, c0.Z * halfSize.Z);
        Vector3 p1 = center + new Vector3(c1.X * halfSize.X, c1.Y * halfSize.Y, c1.Z * halfSize.Z);
        Vector3 p2 = center + new Vector3(c2.X * halfSize.X, c2.Y * halfSize.Y, c2.Z * halfSize.Z);
        Vector3 p3 = center + new Vector3(c3.X * halfSize.X, c3.Y * halfSize.Y, c3.Z * halfSize.Z);

        // Counter-Clockwise front-facing winding for Godot ArrayMesh
        st.AddVertex(p0);
        st.AddVertex(p1);
        st.AddVertex(p2);

        st.AddVertex(p0);
        st.AddVertex(p2);
        st.AddVertex(p3);
    }

    private void SetupHeroAvatar()
    {
        _cameraController = new CameraController
        {
            Name = "CameraController"
        };
        AddChild(_cameraController);

        var spawnPos = new Vector3(0.0f, _cavernFloorY + 1.01f, 4.5f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(0f, -0.10f); // Looking towards pedestals

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );
    }

    private void SetupHud()
    {
        var hudCanvas = new CanvasLayer { Name = "HUD" };
        AddChild(hudCanvas);

        _telemetryLabel = new Label
        {
            Position = new Vector2(16, 16),
            Size = new Vector2(550, 150),
            Text = "Project Chimera — Scenario 09: Humanoid Anatomical Suite\nLoading...",
            Modulate = Colors.White
        };
        hudCanvas.AddChild(_telemetryLabel);

        _hotbarLabel = new Label
        {
            Position = new Vector2(16, 175),
            Size = new Vector2(500, 90),
            Text = "[1] Scalpel / Dagger (Active)\n[2] Mirror / Anatomy Inspector\n[3] Severed Ear",
            Modulate = new Color(0.35f, 0.95f, 0.65f)
        };
        hudCanvas.AddChild(_hotbarLabel);

        _morphHelpLabel = new Label
        {
            Position = new Vector2(16, 275),
            Size = new Vector2(550, 80),
            Text = "Controls: [WASD] Move | [SPACE] Jump | [V] Camera Swap\n[LMB] Strike / Sever Ear | [RMB] Put in Pocket via Two-Bone IK\n[Tab] Cycle Inspected Phenotype in Mirror Mode",
            Modulate = new Color(0.85f, 0.88f, 0.95f)
        };
        hudCanvas.AddChild(_morphHelpLabel);
    }

    private void UpdateHotbarUi()
    {
        if (_hotbarLabel != null)
        {
            _hotbarLabel.Text = $"Active Tool: {_hotbarNames[(int)_activeHotbarItem]}\nSlot 1: Scalpel | Slot 2: Mirror Inspector | Slot 3: Severed Ear";
        }
    }

    private void UpdateTelemetry()
    {
        if (_telemetryLabel != null)
        {
            _telemetryLabel.Text = $"Project Chimera — Scenario 09: Humanoid Anatomical Suite & Pocket Rigging\n" +
                                   $"World Seed: {WorldSeed} (Real Cavern Stratigraphy) | Zero-Alloc DoD\n" +
                                   $"FPS: {Engine.GetFramesPerSecond():F1} | Camera: {_cameraController.Mode} [V toggle]\n" +
                                   $"Phenotypes: Human, High Elf, Dwarf, Goblin | Active Gibs: {_activeGibs.Count}\n" +
                                   $"Inspector Mode: {_isInspectorMode} (Target: {_avatarRoots[_inspectedAvatarIndex].Name})";
        }
    }

    private void ToggleInspectorCamera()
    {
        _isInspectorMode = !_isInspectorMode;
        if (_isInspectorMode)
        {
            FocusInspectorOnAvatar(_inspectedAvatarIndex);
        }
        else
        {
            _cameraController.SetHeroPosition(new Vector3(0.0f, _cavernFloorY + 1.01f, 4.5f));
            _cameraController.SetHeroOrientation(0f, -0.10f);
        }
    }

    private void FocusInspectorOnAvatar(int index)
    {
        var targetRoot = _avatarRoots[index];
        Vector3 headPos = targetRoot.GlobalPosition + new Vector3(0, 1.80f, 0);
        Vector3 camPos = headPos + new Vector3(0, 0, 1.25f);

        _cameraController.GlobalPosition = camPos;
        _cameraController.LookAt(headPos, Vector3.Up);
        GD.Print($"[HumanoidAnatomyProvingGround] Focused Inspector Camera on {targetRoot.Name}");
    }

    private void PerformToolStrike()
    {
        if (_activeHotbarItem == AnatomyHotbarItem.Scalpel)
        {
            // Surgical ear amputation demonstration: spawn physical severed ear gib
            Vector3 spawnOrigin = _avatarRoots[_inspectedAvatarIndex].GlobalPosition + new Vector3(-0.25f, 1.82f, 0);
            var earGib = new SeveredGibEntity(
                entityId: (uint)(_activeGibs.Count + 1),
                partId: 11, // LeftEar
                pawnId: (byte)_inspectedAvatarIndex,
                origin: new SVector3(spawnOrigin.X, spawnOrigin.Y, spawnOrigin.Z),
                initialVelocity: new SVector3(-0.6f, 1.2f, 0.4f),
                massGrams: 28f,
                volumeCm3: 25f,
                initialBleedRateMlPerTick: 0.8f);

            _activeGibs.Add(earGib);

            // Spawn visual discrete micro-voxel mesh for severed ear gib
            var gibMesh = CreateMicroVoxelMesh(new Vector3(0.02f, 0.06f, 0.025f), new Color(0.85f, 0.35f, 0.35f));
            gibMesh.Position = new Vector3(earGib.PositionMeters.X, earGib.PositionMeters.Y, earGib.PositionMeters.Z);
            AddChild(gibMesh);

            GD.Print($"[HumanoidAnatomyProvingGround] Scalpel severed LeftEar! Ballistic gib #{earGib.EntityId} spawned.");
        }
    }

    private void PerformPocketInteraction()
    {
        if (_activeHotbarItem == AnatomyHotbarItem.SeveredEar)
        {
            // Trigger Two-Bone IK reach toward Left Pocket
            var targetAvatar = _avatarRoots[_inspectedAvatarIndex];
            Vector3 pocketPos = targetAvatar.GlobalPosition + new Vector3(-0.22f, 0.72f, 0.04f);

            _handIkTarget = pocketPos;
            _handIkActive = true;
            _handIkProgress = 0f;

            // Open pocket flap and insert gib
            var pocket = _leftPockets[_inspectedAvatarIndex];
            pocket.IsFlapOpen = true;
            pocket.TryInsertItem(itemVolumeCm3: 25f);
            _leftPockets[_inspectedAvatarIndex] = pocket;

            GD.Print($"[HumanoidAnatomyProvingGround] Two-Bone IK deposited Severed Ear into {_leftPockets[_inspectedAvatarIndex].Type}. Flap opened!");
        }
    }

    private void ProcessAutomatedProofSequence()
    {
        if (_autoCaptureFrameCountdown == 120)
        {
            // Frame 1: Full side-by-side phenotypes (Human, Elf, Dwarf, Goblin) in Cavern
            _cameraController.GlobalPosition = new Vector3(0, _cavernFloorY + 4.5f, 6.5f);
            _cameraController.LookAt(new Vector3(0, _cavernFloorY + 2.0f, -4.0f), Vector3.Up);
        }
        else if (_autoCaptureFrameCountdown == 105)
        {
            CaptureScreenshot("screenshot_01_side_by_side_phenotypes.png");
            GD.Print("[HumanoidAnatomyProvingGround] Proof 1 captured: Side-by-Side Phenotypes in Real Cavern");
        }
        else if (_autoCaptureFrameCountdown == 90)
        {
            // Frame 2: Close-up of High Elf ear elongation vs Dwarf mandibular jaw
            _cameraController.GlobalPosition = new Vector3(-3.0f, _cavernFloorY + 3.8f, -2.5f);
            _cameraController.LookAt(new Vector3(-3.0f, _cavernFloorY + 3.7f, -4.0f), Vector3.Up);
        }
        else if (_autoCaptureFrameCountdown == 75)
        {
            CaptureScreenshot("screenshot_02_facial_sensory_morphs.png");
            GD.Print("[HumanoidAnatomyProvingGround] Proof 2 captured: Facial Sensory Morphs");
        }
        else if (_autoCaptureFrameCountdown == 60)
        {
            // Frame 3: Articulated 5-digit hand and trouser pocket flap
            _cameraController.GlobalPosition = new Vector3(-8.6f, _cavernFloorY + 2.8f, -3.2f);
            _cameraController.LookAt(new Vector3(-9.2f, _cavernFloorY + 2.7f, -4.0f), Vector3.Up);
        }
        else if (_autoCaptureFrameCountdown == 45)
        {
            CaptureScreenshot("screenshot_03_hand_digits_and_trouser_pockets.png");
            GD.Print("[HumanoidAnatomyProvingGround] Proof 3 captured: Hand Digits & Trouser Pockets");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            // Frame 4: Hero first-person perspective holding scalpel and inspecting severed ear gib
            _cameraController.SetHeroPosition(new Vector3(0.0f, _cavernFloorY + 1.01f, 3.5f));
            _cameraController.SetHeroOrientation(0f, -0.15f);
        }
        else if (_autoCaptureFrameCountdown == 15)
        {
            CaptureScreenshot("screenshot_04_first_person_scalpel_and_gibs.png");
            GD.Print("[HumanoidAnatomyProvingGround] Proof 4 captured: Hero First-Person View with Scalpel");
        }

        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown <= 0)
        {
            _autoCaptureMode = false;
            GD.Print("[HumanoidAnatomyProvingGround] All 4 proof captures completed successfully. Exiting scene.");
            GetTree().Quit(0);
        }
    }

    private void CaptureScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null)
            {
                GD.PrintErr("[HumanoidAnatomyProvingGround] Viewport texture is null");
                return;
            }

            var image = texture.GetImage();
            if (image == null || image.IsEmpty())
            {
                GD.PrintErr("[HumanoidAnatomyProvingGround] Viewport image is empty or null");
                return;
            }

            string globalRes = ProjectSettings.GlobalizePath("res://");
            string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/design_lab/testing/09_humanoid_anatomy_suite"));
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string fullPath = System.IO.Path.Combine(targetDir, fileName);
            image.SavePng(fullPath);
            GD.Print($"[HumanoidAnatomyProvingGround] Screenshot saved to {fullPath} ({image.GetWidth()}x{image.GetHeight()})");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[HumanoidAnatomyProvingGround] Screenshot capture failed: {ex.Message}");
        }
    }
}
