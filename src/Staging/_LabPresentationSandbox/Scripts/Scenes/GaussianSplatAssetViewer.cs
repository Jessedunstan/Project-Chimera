using System;
using System.IO;
using Godot;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.UI;
using Chimera.Staging.AssetStudio.SplattingAvatar;

namespace Chimera.LabSandbox.Scenes;

/// <summary>
/// Dedicated Interactive 3D Turntable & Splat Viewer for Design Lab Scenario 14:
/// 3D Gaussian Splatting & Micro-Voxel Asset Studio (Dynamic Rigging & Visual Synthesis).
/// 
/// Provides 3 distinct view modes:
/// [1] Pure Micro-Voxel Mesh (Classic DF/MC retro voxels with 3:1 contrast edge beveling)
/// [2] Pure 3D Gaussian Splat Cloud (Ultra-smooth 300+ FPS point radiance)
/// [3] Hybrid Splat-On-Voxel (Micro-voxels provide collision/shadows; splats provide photorealistic organic/metallic surface sheen)
/// 
/// Navigation & Kinematics (Law VIII Standard Controls):
/// - Dual Camera Modes toggled via [V]:
///   1. Hero Avatar Navigation: WASD flight, Space up, Ctrl down, Shift sprint, mouse freelook (captured cursor).
///   2. Commander Orbit Mode: 360-degree turntable orbit, pan, zoom, [P] auto-spin.
/// - Live hot-swapping across all catalog items (featuring the Master Dwarven Runic Pickaxe).
/// </summary>
public partial class GaussianSplatAssetViewer : Node3D
{
    public enum ViewMode
    {
        MicroVoxelMesh = 1,
        GaussianSplatCloud = 2,
        HybridSplatOnVoxel = 3
    }

    public enum CameraNavMode
    {
        HeroAvatarNavigation,
        CommanderOrbit
    }

    private ViewMode _currentMode = ViewMode.HybridSplatOnVoxel;
    private CameraNavMode _navMode = CameraNavMode.HeroAvatarNavigation;
    private int _currentItemIndex = 0;
    private bool _autoRotate = false;
    private bool _showSockets = true;

    // Camera Navigation State
    private Node3D _cameraRig = null!;
    private Camera3D _camera = null!;

    // Hero Avatar Locomotion parameters
    private Vector3 _heroPosition = new(0.0f, 0.05f, 0.48f);
    private float _heroYaw = 0.0f;
    private float _heroPitch = -0.15f;
    private const float BaseMoveSpeed = 0.85f;      // m/s walk speed for close inspection
    private const float SprintMultiplier = 2.8f;     // Shift sprint multiplier
    private const float MouseSensitivity = 0.0028f;  // radians per mouse pixel delta
    private bool _mouseCaptured = false;

    // Commander Orbit parameters
    private float _orbitYaw = 40.0f;
    private float _orbitPitch = -20.0f;
    private float _cameraDistance = 0.55f;
    private Vector3 _panOffset = Vector3.Zero;
    private bool _isDraggingOrbit = false;
    private bool _isDraggingPan = false;
    private Vector2 _lastMousePos = Vector2.Zero;

    // Rendering instances
    private Node3D _assetRoot = null!;
    private MeshInstance3D _voxelMeshInstance = null!;
    private MultiMeshInstance3D _splatMultiMeshInstance = null!;
    private ShaderMaterial _splatShaderMat = null!;
    private Node3D _socketGizmoRoot = null!;

    // UI Telemetry
    private CanvasLayer _hudLayer = null!;
    private Label _headerLabel = null!;
    private Label _telemetryLabel = null!;
    private Label _controlsLabel = null!;
    private OptionButton _itemSelector = null!;
    private Button _btnMode1 = null!;
    private Button _btnMode2 = null!;
    private Button _btnMode3 = null!;
    private Button _btnCamToggle = null!;
    private Button _btnAutoRotate = null!;
    private Button _btnSockets = null!;

    private GaussianSplatAnchorTable _splatTable = null!;
    private ulong _frameCount = 0;

    public override void _Ready()
    {
        _splatTable = new GaussianSplatAnchorTable(16384);

        SetupEnvironment();
        SetupCamera();
        SetupAssetContainers();
        SetupHud();

        // Load initial item (Master Dwarven Runic Pickaxe)
        LoadItemByIndex(_currentItemIndex);

        // Check for automated proof capture CLI flag
        string[] cmdArgs = OS.GetCmdlineArgs();
        string[] userArgs = OS.GetCmdlineUserArgs();
        bool captureProof = false;
        foreach (string arg in cmdArgs)
            if (arg == "--capture-proof-and-exit") captureProof = true;
        foreach (string arg in userArgs)
            if (arg == "--capture-proof-and-exit") captureProof = true;

        if (captureProof)
        {
            GD.Print("[DesignLab] --capture-proof-and-exit flag detected, initiating automated harvest...");
            CallDeferred(nameof(RunAutomatedProofHarvestAndQuit));
        }
    }

    private void SetupEnvironment()
    {
        // Directional Sun / Key Light (Warm forge illumination)
        var keyLight = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-38, 48, 0),
            LightColor = new Color(1.0f, 0.96f, 0.90f),
            LightEnergy = 1.65f,
            ShadowEnabled = true
        };
        AddChild(keyLight);

        // Rim / Specular Glint Light (Cold blue cavern backlight catching steel edges)
        var rimLight = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(25, -140, 0),
            LightColor = new Color(0.65f, 0.82f, 1.0f),
            LightEnergy = 0.95f,
            ShadowEnabled = false
        };
        AddChild(rimLight);

        // Bottom Bounce Fill Light (Warm ground reflection)
        var bounceLight = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(70, 0, 0),
            LightColor = new Color(0.85f, 0.70f, 0.55f),
            LightEnergy = 0.40f,
            ShadowEnabled = false
        };
        AddChild(bounceLight);

        // World Environment
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.06f, 0.08f, 0.12f), // Studio dark charcoal cavern backdrop
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.22f, 0.26f, 0.32f),
            AmbientLightEnergy = 1.0f,
            GlowEnabled = true,
            GlowIntensity = 0.40f,
            GlowBloom = 0.15f
        };
        var worldEnv = new WorldEnvironment { Environment = env };
        AddChild(worldEnv);

        // Studio Pedestal Disc
        var pedestal = new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = 0.45f,
                BottomRadius = 0.48f,
                Height = 0.02f
            },
            Position = new Vector3(0, -0.28f, 0)
        };
        var pedMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.10f, 0.12f, 0.16f),
            Roughness = 0.85f,
            Metallic = 0.08f
        };
        pedestal.MaterialOverride = pedMat;
        AddChild(pedestal);
    }

    private void SetupCamera()
    {
        _cameraRig = new Node3D { Name = "CameraRig" };
        AddChild(_cameraRig);

        _camera = new Camera3D
        {
            Name = "MainCamera",
            Current = true,
            Fov = 45f,
            Near = 0.02f, // Close near-plane for up-close micro-voxel inspection
            Far = 50f
        };
        _cameraRig.AddChild(_camera);

        UpdateCameraTransform();
    }

    private void SetupAssetContainers()
    {
        _assetRoot = new Node3D { Name = "AssetRoot" };
        AddChild(_assetRoot);

        _voxelMeshInstance = new MeshInstance3D { Name = "VoxelMeshInstance" };
        _assetRoot.AddChild(_voxelMeshInstance);

        _splatMultiMeshInstance = new MultiMeshInstance3D { Name = "SplatMultiMeshInstance" };
        _splatShaderMat = new ShaderMaterial();
        var shader = GD.Load<Shader>("res://Shaders/gaussian_splat.gdshader");
        if (shader != null)
        {
            _splatShaderMat.Shader = shader;
        }
        _splatShaderMat.SetShaderParameter("u_billboard", false);
        _splatShaderMat.SetShaderParameter("u_splat_size_mult", 1.08f);
        _splatShaderMat.SetShaderParameter("u_falloff_sharpness", 3.2f);
        _splatMultiMeshInstance.MaterialOverride = _splatShaderMat;
        _assetRoot.AddChild(_splatMultiMeshInstance);

        _socketGizmoRoot = new Node3D { Name = "SocketGizmos" };
        _assetRoot.AddChild(_socketGizmoRoot);
    }

    private void SetupHud()
    {
        _hudLayer = new CanvasLayer();
        AddChild(_hudLayer);

        var panel = new Panel
        {
            Position = new Vector2(15, 15),
            Size = new Vector2(430, 480)
        };
        _hudLayer.AddChild(panel);

        _headerLabel = new Label
        {
            Position = new Vector2(25, 20),
            Size = new Vector2(410, 90),
            Text = "Scenario 14: Gaussian Splatting & Micro-Voxel Studio\nInitializing master catalog..."
        };
        _headerLabel.AddThemeColorOverride("font_color", new Color(0.0f, 0.95f, 1.0f));
        _hudLayer.AddChild(_headerLabel);

        // Item selector dropdown
        _itemSelector = new OptionButton
        {
            Position = new Vector2(25, 115),
            Size = new Vector2(410, 32)
        };
        for (int i = 0; i < MasterCatalogSplatGenerator.ItemCount; i++)
        {
            var item = MasterCatalogSplatGenerator.GetItemByIndex(i);
            _itemSelector.AddItem($"[{item.Category}] {item.DisplayName}", i);
        }
        _itemSelector.ItemSelected += (idx) => LoadItemByIndex((int)idx);
        _hudLayer.AddChild(_itemSelector);

        // Telemetry label
        _telemetryLabel = new Label
        {
            Position = new Vector2(25, 155),
            Size = new Vector2(410, 50),
            Text = "Mode: [3] Hybrid Splat-On-Voxel\nSplats: 0 | FPS: --"
        };
        _telemetryLabel.AddThemeColorOverride("font_color", new Color(0.2f, 1.0f, 0.6f));
        _hudLayer.AddChild(_telemetryLabel);

        // View Mode buttons
        _btnMode1 = new Button { Text = "[1] Voxel Mesh", Position = new Vector2(25, 215), Size = new Vector2(125, 30) };
        _btnMode1.Pressed += () => SetViewMode(ViewMode.MicroVoxelMesh);
        _hudLayer.AddChild(_btnMode1);

        _btnMode2 = new Button { Text = "[2] Splat Cloud", Position = new Vector2(158, 215), Size = new Vector2(125, 30) };
        _btnMode2.Pressed += () => SetViewMode(ViewMode.GaussianSplatCloud);
        _hudLayer.AddChild(_btnMode2);

        _btnMode3 = new Button { Text = "[3] Hybrid Splat", Position = new Vector2(291, 215), Size = new Vector2(144, 30) };
        _btnMode3.Pressed += () => SetViewMode(ViewMode.HybridSplatOnVoxel);
        _hudLayer.AddChild(_btnMode3);

        // Camera & Animation Toggles
        _btnCamToggle = new Button { Text = "Cam [V]: Hero Nav", Position = new Vector2(25, 255), Size = new Vector2(125, 28) };
        _btnCamToggle.Pressed += () => ToggleCameraNavMode();
        _hudLayer.AddChild(_btnCamToggle);

        _btnAutoRotate = new Button { Text = "Spin [P]: OFF", Position = new Vector2(158, 255), Size = new Vector2(125, 28) };
        _btnAutoRotate.Pressed += () => ToggleAutoRotate();
        _hudLayer.AddChild(_btnAutoRotate);

        _btnSockets = new Button { Text = "Sockets [S]: ON", Position = new Vector2(291, 255), Size = new Vector2(144, 28) };
        _btnSockets.Pressed += () => ToggleSockets();
        _hudLayer.AddChild(_btnSockets);

        _controlsLabel = new Label
        {
            Position = new Vector2(25, 295),
            Size = new Vector2(410, 175),
            Text = "Law VIII Standard Controls:\n" +
                   " - Click Viewport: Capture Mouse Freelook (ESC to release)\n" +
                   " - WASD: Walk / Fly | Space: Up | Ctrl: Down | Shift: Sprint\n" +
                   " - [V]: Toggle Camera Mode (Hero Avatar Nav <-> Commander Orbit)\n" +
                   " - [1, 2, 3]: Switch View Mode (Voxel / Splats / Hybrid)\n" +
                   " - [P]: Toggle Turntable Auto-Spin | [S]: Toggle Sockets\n" +
                   " - [N / B]: Next / Previous Item"
        };
        _controlsLabel.AddThemeColorOverride("font_color", new Color(0.82f, 0.88f, 0.95f));
        _hudLayer.AddChild(_controlsLabel);
    }

    public void LoadItemByIndex(int index)
    {
        _currentItemIndex = Math.Clamp(index, 0, MasterCatalogSplatGenerator.ItemCount - 1);
        var entry = MasterCatalogSplatGenerator.GetItemByIndex(_currentItemIndex);
        _itemSelector.Select(_currentItemIndex);

        var voxels = entry.VoxelBuilder();

        // 1. Compute Bounding Box and Auto-Center Model at Origin
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        for (int i = 0; i < voxels.Length; i++)
        {
            ref readonly var v = ref voxels[i];
            Vector3 vPos = new Vector3(v.LocalPosition.X, v.LocalPosition.Y, v.LocalPosition.Z);
            Vector3 hs = new Vector3(v.Size.X, v.Size.Y, v.Size.Z) * 0.5f;
            min = new Vector3(MathF.Min(min.X, vPos.X - hs.X), MathF.Min(min.Y, vPos.Y - hs.Y), MathF.Min(min.Z, vPos.Z - hs.Z));
            max = new Vector3(MathF.Max(max.X, vPos.X + hs.X), MathF.Max(max.Y, vPos.Y + hs.Y), MathF.Max(max.Z, vPos.Z + hs.Z));
        }
        Vector3 center = (min + max) * 0.5f;
        _assetRoot.Position = -center;

        // Auto-scale camera framing
        float modelExtent = (max - min).Length();
        _cameraDistance = Math.Clamp(modelExtent * 1.55f, 0.30f, 1.8f);
        _heroPosition = new Vector3(0.0f, 0.05f, _cameraDistance);

        UpdateCameraTransform();

        // 2. Build Micro-Voxel Mesh
        BuildVoxelMesh(voxels);

        // 3. Generate 3D Gaussian Splats Table (Selective Hybrid Synthesis) & MultiMesh
        _splatTable.Clear();
        int splatCount;
        if (entry.Key.Equals("iron_pickaxe", StringComparison.OrdinalIgnoreCase))
        {
            // Master Dwarven Pickaxe is fully 3D sculpted with octagonal bog-oak haft and gold runes
            splatCount = _splatTable.GenerateFromVoxels(voxels, normalOffsetMm: 0.35f);
        }
        else
        {
            // All other items fuse 3D micro-voxel perimeter contours with dense 32x32 pixel-art radiance splats
            uint[,] pixelGrid = PixelArtToolIconGenerator.GetPixelGrid(entry.Key);
            splatCount = _splatTable.GenerateHybridFromVoxelsAndPixelGrid(voxels, pixelGrid, entry.Material, normalOffsetMm: 0.35f);
        }
        BuildSplatCloud(_splatTable);

        // 4. Update Socket Gizmos
        BuildSocketGizmos(entry);

        // 5. Apply View Mode Visibility
        ApplyViewModeVisibility();
        UpdateTelemetry();
    }

    public void SetViewMode(ViewMode mode)
    {
        _currentMode = mode;
        ApplyViewModeVisibility();
        UpdateTelemetry();
    }

    public void ToggleCameraNavMode()
    {
        if (_navMode == CameraNavMode.HeroAvatarNavigation)
        {
            _navMode = CameraNavMode.CommanderOrbit;
            _btnCamToggle.Text = "Cam [V]: Orbit";
            ReleaseMouse();
        }
        else
        {
            _navMode = CameraNavMode.HeroAvatarNavigation;
            _btnCamToggle.Text = "Cam [V]: Hero Nav";
            CaptureMouse();
        }
        UpdateCameraTransform();
    }

    private void CaptureMouse()
    {
        _mouseCaptured = true;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void ReleaseMouse()
    {
        _mouseCaptured = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void BuildVoxelMesh(ToolMicroVoxel[] voxels)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int i = 0; i < voxels.Length; i++)
        {
            ref readonly var v = ref voxels[i];
            Vector3 center = new Vector3(v.LocalPosition.X, v.LocalPosition.Y, v.LocalPosition.Z);
            Vector3 hs = new Vector3(v.Size.X, v.Size.Y, v.Size.Z) * 0.5f;

            // Correct color unpacking (0xAARRGGBB)
            Color col = new Color(
                ((v.ColorRgba >> 16) & 0xFF) / 255f,
                ((v.ColorRgba >> 8) & 0xFF) / 255f,
                (v.ColorRgba & 0xFF) / 255f,
                1.0f
            );

            // 6 Quads with True Full-Face Coverage occlusion culling and strict Godot 4 Clockwise (CW) front-facing winding
            if (!IsFaceOccluded(voxels, i, center + new Vector3(hs.X + 0.0005f, 0, 0), 0, hs.Y, hs.Z))
                AddQuadFace(st, center + new Vector3(hs.X, 0, 0), Vector3.Right, hs.Z, hs.Y, ClampColor(col * 0.90f));   // +X
            if (!IsFaceOccluded(voxels, i, center + new Vector3(-hs.X - 0.0005f, 0, 0), 0, hs.Y, hs.Z))
                AddQuadFace(st, center + new Vector3(-hs.X, 0, 0), Vector3.Left, hs.Z, hs.Y, ClampColor(col * 0.88f));   // -X
            if (!IsFaceOccluded(voxels, i, center + new Vector3(0, hs.Y + 0.0005f, 0), 1, hs.X, hs.Z))
                AddQuadFace(st, center + new Vector3(0, hs.Y, 0), Vector3.Up, hs.X, hs.Z, ClampColor(col * 1.14f));      // +Y
            if (!IsFaceOccluded(voxels, i, center + new Vector3(0, -hs.Y - 0.0005f, 0), 1, hs.X, hs.Z))
                AddQuadFace(st, center + new Vector3(0, -hs.Y, 0), Vector3.Down, hs.X, hs.Z, ClampColor(col * 0.68f));   // -Y
            if (!IsFaceOccluded(voxels, i, center + new Vector3(0, 0, hs.Z + 0.0005f), 2, hs.X, hs.Y))
                AddQuadFace(st, center + new Vector3(0, 0, hs.Z), Vector3.Back, hs.X, hs.Y, ClampColor(col * 1.00f));    // +Z
            if (!IsFaceOccluded(voxels, i, center + new Vector3(0, 0, -hs.Z - 0.0005f), 2, hs.X, hs.Y))
                AddQuadFace(st, center + new Vector3(0, 0, -hs.Z), Vector3.Forward, hs.X, hs.Y, ClampColor(col * 0.85f)); // -Z
        }

        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.55f,
            Metallic = 0.15f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        var mesh = st.Commit();
        if (mesh.GetSurfaceCount() > 0)
        {
            mesh.SurfaceSetMaterial(0, mat);
        }
        _voxelMeshInstance.Mesh = mesh;
    }

    private static bool IsFaceOccluded(ToolMicroVoxel[] voxels, int selfIdx, Vector3 probe, int axis, float halfU, float halfV)
    {
        const float eps = 0.0002f;
        for (int j = 0; j < voxels.Length; j++)
        {
            if (j == selfIdx) continue;
            ref readonly var other = ref voxels[j];
            float hx = other.Size.X * 0.5f + eps;
            float hy = other.Size.Y * 0.5f + eps;
            float hz = other.Size.Z * 0.5f + eps;

            if (probe.X < other.LocalPosition.X - hx || probe.X > other.LocalPosition.X + hx ||
                probe.Y < other.LocalPosition.Y - hy || probe.Y > other.LocalPosition.Y + hy ||
                probe.Z < other.LocalPosition.Z - hz || probe.Z > other.LocalPosition.Z + hz)
            {
                continue;
            }

            // Neighbor must cover the full 2D extent of this face to occlude it completely
            if (axis == 0) // ±X face: check Y (U) and Z (V)
            {
                if (other.LocalPosition.Y - hy <= probe.Y - halfU && other.LocalPosition.Y + hy >= probe.Y + halfU &&
                    other.LocalPosition.Z - hz <= probe.Z - halfV && other.LocalPosition.Z + hz >= probe.Z + halfV)
                    return true;
            }
            else if (axis == 1) // ±Y face: check X (U) and Z (V)
            {
                if (other.LocalPosition.X - hx <= probe.X - halfU && other.LocalPosition.X + hx >= probe.X + halfU &&
                    other.LocalPosition.Z - hz <= probe.Z - halfV && other.LocalPosition.Z + hz >= probe.Z + halfV)
                    return true;
            }
            else // ±Z face: check X (U) and Y (V)
            {
                if (other.LocalPosition.X - hx <= probe.X - halfU && other.LocalPosition.X + hx >= probe.X + halfU &&
                    other.LocalPosition.Y - hy <= probe.Y - halfV && other.LocalPosition.Y + hy >= probe.Y + halfV)
                    return true;
            }
        }
        return false;
    }

    private static Color ClampColor(Color c) =>
        new Color(Mathf.Clamp(c.R, 0f, 1f), Mathf.Clamp(c.G, 0f, 1f), Mathf.Clamp(c.B, 0f, 1f), 1.0f);

    private static void AddQuadFace(SurfaceTool st, Vector3 center, Vector3 normal, float halfExt1, float halfExt2, Color col)
    {
        Vector3 tangent, bitangent;
        if (MathF.Abs(normal.Y) > 0.9f)
        {
            tangent = Vector3.Right;
            bitangent = normal.Cross(tangent).Normalized();
        }
        else
        {
            tangent = Vector3.Up.Cross(normal).Normalized();
            bitangent = normal.Cross(tangent).Normalized();
        }

        Vector3 p0 = center - tangent * halfExt1 - bitangent * halfExt2;
        Vector3 p1 = center + tangent * halfExt1 - bitangent * halfExt2;
        Vector3 p2 = center + tangent * halfExt1 + bitangent * halfExt2;
        Vector3 p3 = center - tangent * halfExt1 + bitangent * halfExt2;

        st.SetNormal(normal);
        st.SetColor(col);

        // Strict Godot 4 Clockwise (CW) front-facing winding: (p0, p2, p1) and (p0, p3, p2)
        st.AddVertex(p0);
        st.AddVertex(p2);
        st.AddVertex(p1);

        st.AddVertex(p0);
        st.AddVertex(p3);
        st.AddVertex(p2);
    }

    private void BuildSplatCloud(GaussianSplatAnchorTable table)
    {
        int count = table.Count;
        if (count == 0) return;

        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh
            {
                Size = new Vector2(1.0f, 1.0f)
            },
            InstanceCount = count
        };

        for (int i = 0; i < count; i++)
        {
            ref readonly var pt = ref table.GetPoint(i);

            Vector3 tangent = new Vector3(pt.Tangent.X, pt.Tangent.Y, pt.Tangent.Z);
            Vector3 bitangent = new Vector3(pt.Bitangent.X, pt.Bitangent.Y, pt.Bitangent.Z);
            Vector3 normal = new Vector3(pt.Normal.X, pt.Normal.Y, pt.Normal.Z);

            // Covariance ellipsoid orientation scaled for smooth 1.12x overlapping Gaussian bell kernels
            Basis basis = new Basis(
                tangent * (pt.CovarianceScale.X * 3.45f),
                bitangent * (pt.CovarianceScale.Y * 3.45f),
                normal * (pt.CovarianceScale.Z * 1.25f)
            );
            Vector3 origin = new Vector3(pt.Position.X, pt.Position.Y, pt.Position.Z);

            mm.SetInstanceTransform(i, new Transform3D(basis, origin));

            // DC diffuse albedo
            Color col = new Color(
                Math.Clamp(pt.ShDcRgb.X / GaussianSplatAnchorTable.SphericalHarmonicsY00, 0f, 1f),
                Math.Clamp(pt.ShDcRgb.Y / GaussianSplatAnchorTable.SphericalHarmonicsY00, 0f, 1f),
                Math.Clamp(pt.ShDcRgb.Z / GaussianSplatAnchorTable.SphericalHarmonicsY00, 0f, 1f),
                pt.Opacity
            );
            mm.SetInstanceColor(i, col);

            // Anisotropic specular sheen in RGB, metallic in Alpha
            Color custom = new Color(pt.ShAnisotropicSheen.X, pt.ShAnisotropicSheen.Y, pt.ShAnisotropicSheen.Z, pt.Metallic);
            mm.SetInstanceCustomData(i, custom);
        }

        _splatMultiMeshInstance.Multimesh = mm;
    }

    private void BuildSocketGizmos(MasterCatalogSplatGenerator.MasterItemEntry item)
    {
        foreach (Node child in _socketGizmoRoot.GetChildren())
            child.QueueFree();

        AddSocketIndicator(item.GripSocket.Name, item.GripSocket.PivotMeters, new Color(0.0f, 1.0f, 0.2f));  // Green
        AddSocketIndicator(item.SheathSocket.Name, item.SheathSocket.PivotMeters, new Color(1.0f, 0.8f, 0.0f)); // Gold
        AddSocketIndicator(item.PocketSocket.Name, item.PocketSocket.PivotMeters, new Color(0.2f, 0.6f, 1.0f)); // Blue
    }

    private void AddSocketIndicator(string name, System.Numerics.Vector3 pivotMeters, Color col)
    {
        var sphere = new MeshInstance3D
        {
            Name = name,
            Mesh = new SphereMesh
            {
                Radius = 0.007f,
                Height = 0.014f
            },
            Position = new Vector3(pivotMeters.X, pivotMeters.Y, pivotMeters.Z),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = col, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }
        };
        _socketGizmoRoot.AddChild(sphere);
    }

    private void ApplyViewModeVisibility()
    {
        switch (_currentMode)
        {
            case ViewMode.MicroVoxelMesh:
                _voxelMeshInstance.Visible = true;
                _splatMultiMeshInstance.Visible = false;
                break;
            case ViewMode.GaussianSplatCloud:
                _voxelMeshInstance.Visible = false;
                _splatMultiMeshInstance.Visible = true;
                _splatShaderMat.SetShaderParameter("u_billboard", true);
                _splatShaderMat.SetShaderParameter("u_splat_size_mult", 1.45f);
                _splatShaderMat.SetShaderParameter("u_falloff_sharpness", 1.65f);
                break;
            case ViewMode.HybridSplatOnVoxel:
                _voxelMeshInstance.Visible = true;
                _splatMultiMeshInstance.Visible = true;
                _splatShaderMat.SetShaderParameter("u_billboard", false);
                _splatShaderMat.SetShaderParameter("u_splat_size_mult", 1.35f);
                _splatShaderMat.SetShaderParameter("u_falloff_sharpness", 1.75f);
                break;
        }

        _socketGizmoRoot.Visible = _showSockets;
    }

    public void ToggleAutoRotate()
    {
        _autoRotate = !_autoRotate;
        _btnAutoRotate.Text = $"Spin [P]: {(_autoRotate ? "ON" : "OFF")}";
    }

    public void ToggleSockets()
    {
        _showSockets = !_showSockets;
        _socketGizmoRoot.Visible = _showSockets;
        _btnSockets.Text = $"Sockets [S]: {(_showSockets ? "ON" : "OFF")}";
    }

    public override void _Process(double delta)
    {
        _frameCount++;

        // Process Hero Locomotion (WASD, Space, Ctrl, Shift)
        if (_navMode == CameraNavMode.HeroAvatarNavigation)
        {
            ProcessHeroLocomotion((float)delta);
        }
        else if (_autoRotate)
        {
            _orbitYaw += (float)(delta * 28.0); // 28 deg/sec smooth spin
            UpdateCameraTransform();
        }

        if (_frameCount % 10 == 0)
        {
            UpdateTelemetry();
        }
    }

    private void ProcessHeroLocomotion(float delta)
    {
        float speed = BaseMoveSpeed * (Input.IsKeyPressed(Key.Shift) ? SprintMultiplier : 1.0f);

        // Derive forward and right vectors from camera yaw and pitch
        Vector3 forward = new Vector3(
            -MathF.Sin(_heroYaw) * MathF.Cos(_heroPitch),
            MathF.Sin(_heroPitch),
            -MathF.Cos(_heroYaw) * MathF.Cos(_heroPitch)
        ).Normalized();

        Vector3 right = new Vector3(
            MathF.Cos(_heroYaw),
            0.0f,
            -MathF.Sin(_heroYaw)
        ).Normalized();

        Vector3 moveDir = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W)) moveDir += forward;
        if (Input.IsKeyPressed(Key.S)) moveDir -= forward;
        if (Input.IsKeyPressed(Key.D)) moveDir += right;
        if (Input.IsKeyPressed(Key.A)) moveDir -= right;
        if (Input.IsKeyPressed(Key.Space)) moveDir += Vector3.Up;
        if (Input.IsKeyPressed(Key.Ctrl)) moveDir += Vector3.Down;

        if (moveDir.LengthSquared() > 0.001f)
        {
            _heroPosition += moveDir.Normalized() * speed * delta;
            UpdateCameraTransform();
        }
    }

    private void UpdateTelemetry()
    {
        var entry = MasterCatalogSplatGenerator.GetItemByIndex(_currentItemIndex);
        double fps = Engine.GetFramesPerSecond();
        double frameTimeMs = 1000.0 / Math.Max(1.0, fps);

        string modeName = _currentMode switch
        {
            ViewMode.MicroVoxelMesh => "[1] Micro-Voxel Mesh (Retro MC/DF)",
            ViewMode.GaussianSplatCloud => "[2] 3D Gaussian Splats (Point Radiance)",
            ViewMode.HybridSplatOnVoxel => "[3] Hybrid Splat-On-Voxel (Photoreal)",
            _ => "Unknown"
        };

        string navName = _navMode == CameraNavMode.HeroAvatarNavigation ? "Hero Avatar Nav" : "Commander Orbit";

        _headerLabel.Text =
            $"Scenario 14: Gaussian Splatting & Micro-Voxel Studio\n" +
            $"Item: {entry.DisplayName} ({entry.Key})\n" +
            $"Category: {entry.Category} | Material: {entry.Material}\n" +
            $"Mass: {entry.MassKg:F2} kg | Sharpness: {entry.Sharpness:F2} | Area: {entry.ContactAreaMm2:F1} mm²";

        _telemetryLabel.Text =
            $"Mode: {modeName} | Cam: {navName}\n" +
            $"Splats: {_splatTable.Count} | FPS: {fps:F0} ({frameTimeMs:F2} ms) [Target: 300+ FPS]";
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            if (mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                if (_navMode == CameraNavMode.HeroAvatarNavigation && !_mouseCaptured)
                {
                    CaptureMouse();
                }
                else if (_navMode == CameraNavMode.CommanderOrbit)
                {
                    _isDraggingOrbit = true;
                    _lastMousePos = mb.Position;
                }
            }
            else if (!mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                _isDraggingOrbit = false;
            }
            else if (mb.ButtonIndex == MouseButton.Right)
            {
                _isDraggingPan = mb.Pressed;
                _lastMousePos = mb.Position;
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                if (_navMode == CameraNavMode.CommanderOrbit)
                {
                    _cameraDistance = Math.Clamp(_cameraDistance - 0.04f, 0.10f, 2.5f);
                    UpdateCameraTransform();
                }
                else
                {
                    _heroPosition += _camera.GlobalTransform.Basis.Z * -0.05f;
                    UpdateCameraTransform();
                }
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                if (_navMode == CameraNavMode.CommanderOrbit)
                {
                    _cameraDistance = Math.Clamp(_cameraDistance + 0.04f, 0.10f, 2.5f);
                    UpdateCameraTransform();
                }
                else
                {
                    _heroPosition += _camera.GlobalTransform.Basis.Z * 0.05f;
                    UpdateCameraTransform();
                }
            }
        }
        else if (@event is InputEventMouseMotion mm)
        {
            if (_navMode == CameraNavMode.HeroAvatarNavigation && _mouseCaptured)
            {
                _heroYaw -= mm.Relative.X * MouseSensitivity;
                _heroPitch = Math.Clamp(_heroPitch - mm.Relative.Y * MouseSensitivity, -1.52f, 1.52f);
                UpdateCameraTransform();
            }
            else if (_navMode == CameraNavMode.CommanderOrbit)
            {
                Vector2 delta = mm.Position - _lastMousePos;
                _lastMousePos = mm.Position;

                if (_isDraggingOrbit)
                {
                    _orbitYaw += delta.X * 0.4f;
                    _orbitPitch = Math.Clamp(_orbitPitch - delta.Y * 0.4f, -85f, 85f);
                    UpdateCameraTransform();
                }
                else if (_isDraggingPan)
                {
                    _panOffset += new Vector3(-delta.X * 0.001f, delta.Y * 0.001f, 0);
                    UpdateCameraTransform();
                }
            }
        }
        else if (@event is InputEventKey key && key.Pressed)
        {
            switch (key.Keycode)
            {
                case Key.Escape:
                    ReleaseMouse();
                    break;
                case Key.V:
                    ToggleCameraNavMode();
                    break;
                case Key.Key1:
                    SetViewMode(ViewMode.MicroVoxelMesh);
                    break;
                case Key.Key2:
                    SetViewMode(ViewMode.GaussianSplatCloud);
                    break;
                case Key.Key3:
                    SetViewMode(ViewMode.HybridSplatOnVoxel);
                    break;
                case Key.P:
                    ToggleAutoRotate();
                    break;
                case Key.S:
                    ToggleSockets();
                    break;
                case Key.N:
                case Key.Right:
                    LoadItemByIndex((_currentItemIndex + 1) % MasterCatalogSplatGenerator.ItemCount);
                    break;
                case Key.B:
                case Key.Left:
                    LoadItemByIndex((_currentItemIndex - 1 + MasterCatalogSplatGenerator.ItemCount) % MasterCatalogSplatGenerator.ItemCount);
                    break;
            }
        }
    }

    private void UpdateCameraTransform()
    {
        if (_navMode == CameraNavMode.HeroAvatarNavigation)
        {
            _cameraRig.Position = _heroPosition;
            _camera.Position = Vector3.Zero;
            _camera.Rotation = new Vector3(_heroPitch, _heroYaw, 0);
        }
        else
        {
            float yawRad = Mathf.DegToRad(_orbitYaw);
            float pitchRad = Mathf.DegToRad(_orbitPitch);

            float x = _cameraDistance * Mathf.Cos(pitchRad) * Mathf.Sin(yawRad);
            float y = -_cameraDistance * Mathf.Sin(pitchRad);
            float z = _cameraDistance * Mathf.Cos(pitchRad) * Mathf.Cos(yawRad);

            Vector3 camPos = new Vector3(x, y, z) + _panOffset;
            _cameraRig.Position = camPos;
            _camera.Position = Vector3.Zero;
            _camera.LookAt(_panOffset, Vector3.Up);
        }
    }

    private async void RunAutomatedProofHarvestAndQuit()
    {
        string targetDir = Path.GetFullPath(Path.Combine(
            ProjectSettings.GlobalizePath("res://"),
            "../../../docs/dashboard/design_lab/testing/14_gaussian_splat_asset_studio"
        ));

        if (!Directory.Exists(targetDir))
            Directory.CreateDirectory(targetDir);

        _navMode = CameraNavMode.CommanderOrbit;
        _autoRotate = false;
        _orbitYaw = 38.0f;
        _orbitPitch = -18.0f;
        UpdateCameraTransform();

        // 1. Capture Mode 1: Pure Micro-Voxel Mesh (Pickaxe)
        LoadItemByIndex(0);
        SetViewMode(ViewMode.MicroVoxelMesh);
        for (int i = 0; i < 15; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveScreenshot(Path.Combine(targetDir, "screenshot_01_micro_voxel_mesh.png"));

        // 2. Capture Mode 2: Pure 3D Gaussian Splats Cloud (Pickaxe)
        SetViewMode(ViewMode.GaussianSplatCloud);
        for (int i = 0; i < 15; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveScreenshot(Path.Combine(targetDir, "screenshot_02_gaussian_splats_cloud.png"));

        // 3. Capture Mode 3: Hybrid Splat-On-Voxel (Pickaxe)
        SetViewMode(ViewMode.HybridSplatOnVoxel);
        for (int i = 0; i < 15; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveScreenshot(Path.Combine(targetDir, "screenshot_03_hybrid_photoreal_splats.png"));
        SaveScreenshot(Path.Combine(targetDir, "screenshot_exit_proof.png"));

        // 4. Capture Multi-Category Showcase Proofs (Battleaxe, Adamantine Blade, Clockwork Core, Dragon Eye, Plump Helmet)
        string[] showcaseKeys = { "steel_battleaxe", "adamantine_blade", "clockwork_core", "dragon_eye_jewel", "plump_helmet", "soul_lantern" };
        for (int k = 0; k < showcaseKeys.Length; k++)
        {
            for (int idx = 0; idx < MasterCatalogSplatGenerator.ItemCount; idx++)
            {
                if (MasterCatalogSplatGenerator.GetItemByIndex(idx).Key.Equals(showcaseKeys[k], StringComparison.OrdinalIgnoreCase))
                {
                    LoadItemByIndex(idx);
                    SetViewMode(ViewMode.HybridSplatOnVoxel);
                    for (int f = 0; f < 10; f++)
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    SaveScreenshot(Path.Combine(targetDir, $"screenshot_showcase_{showcaseKeys[k]}.png"));
                    break;
                }
            }
        }

        GD.Print($"[DesignLab] Proof screenshots harvest complete in: {targetDir}");
        GetTree().Quit(0);
    }

    private void SaveScreenshot(string outPath)
    {
        try
        {
            var img = GetViewport().GetTexture().GetImage();
            if (img != null)
            {
                img.SavePng(outPath);
                GD.Print($"[DesignLab] Saved proof screenshot: {outPath}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DesignLab] Screenshot failed: {ex.Message}");
        }
    }
}
