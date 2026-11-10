using System;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Embodied First-Person Avatar Arm & Sculpted Discrete Voxel Tool Presenter for Project Chimera.
/// Enforces Law IX (Embodied Agency) & Law X (Voxel Asset Artistry & Pixel-Theory Standard):
/// - Physically renders the hero's right arm (stepped voxel sleeve & knuckle fist) and equipped micro-voxel tool.
/// - Replaces primitive BoxMesh mockups with authentic discrete micro-voxel geometry generated from
///   classical pixel-art color theory (warm sun highlights, cool slate shadows, stepped curvature).
/// - Dynamic simulation feedback: sharpening slider physically erodes tip voxels, sheds tool mass,
///   concentrates tip contact area, and alters applied shear stress in <see cref="UniversalKineticStrikerEngine"/>.
/// - Viewmodel perspective: natural 35°-45° canted grip with forward-pointing arched chisel beak.
/// </summary>
public partial class HeroFirstPersonArmNode3D : Node3D
{
    // Natural first-person viewmodel resting pose (lower-right quadrant, canted inward toward crosshair)
    private static readonly Vector3 RestPosition = new(0.24f, -0.20f, -0.38f);
    private static readonly Vector3 RestRotationDeg = new(-18.0f, 14.0f, -8.0f);

    // Peak strike impact pose (forward-down thrust towards crosshair contact plane)
    private static readonly Vector3 StrikePosition = new(0.08f, -0.14f, -0.52f);
    private static readonly Vector3 StrikeRotationDeg = new(-50.0f, -18.0f, -12.0f);

    // Windup pose (drawn back and raised)
    private static readonly Vector3 WindupPosition = new(0.28f, -0.10f, -0.30f);
    private static readonly Vector3 WindupRotationDeg = new(22.0f, 16.0f, 25.0f);

    // Active tool striker geometry driving physical damage calculations
    public StrikerGeometry EquippedStriker { get; private set; }
    public string ToolDisplayName { get; private set; } = "Forged Iron Pickaxe (Micro-Voxel)";
    public bool IsBareFists => EquippedStriker.StrikerMaterial == MaterialId.Bone;
    public float SharpeningLevel => _sharpeningLevel;

    // Visual nodes
    private Node3D _armPivot = null!;
    private Node3D _toolRoot = null!;
    private MeshInstance3D _voxelToolMeshInstance = null!;
    private StandardMaterial3D _voxelToolMaterial = null!;

    // Procedural swing state
    private float _swingProgress = 1.0f; // 1.0 = idle, 0.0..1.0 = actively swinging
    private float _swingDurationSeconds = 0.20f;
    private float _idleTime = 0.0f;
    private float _sharpeningLevel = 1.0f; // 1.0 = razor-honed, 0.0 = blunt/worn

    public override void _Ready()
    {
        // Rebuild striker from authentic discrete micro-voxel mass integration
        EquippedStriker = VoxelToolModelGenerator.GetAuthoritativeStriker(_sharpeningLevel, 12.0f);
        BuildVisualArmAndToolRig();
    }

    private void BuildVisualArmAndToolRig()
    {
        _armPivot = new Node3D { Name = "ArmPivot" };
        AddChild(_armPivot);
        _armPivot.Position = RestPosition;
        _armPivot.RotationDegrees = RestRotationDeg;

        // -------------------------------------------------------------
        // 1. TUNIC SLEEVE (Stepped Voxel Navy Fabric)
        // -------------------------------------------------------------
        var sleeveMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.18f, 0.28f, 0.42f),
            Roughness = 0.90f
        };
        var sleeveMesh = new MeshInstance3D
        {
            Name = "SleeveMesh",
            Mesh = new BoxMesh { Size = new Vector3(0.11f, 0.11f, 0.22f) },
            MaterialOverride = sleeveMaterial,
            Position = new Vector3(0.0f, 0.0f, 0.11f)
        };
        _armPivot.AddChild(sleeveMesh);

        // Stepped Cuff Ring
        var cuffMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.12f, 0.20f, 0.32f),
            Roughness = 0.92f
        };
        var cuffMesh = new MeshInstance3D
        {
            Name = "CuffMesh",
            Mesh = new BoxMesh { Size = new Vector3(0.118f, 0.118f, 0.035f) },
            MaterialOverride = cuffMaterial,
            Position = new Vector3(0.0f, 0.0f, 0.015f)
        };
        _armPivot.AddChild(cuffMesh);

        // -------------------------------------------------------------
        // 2. EMBODIED KNUCKLE FIST (Sculpted Voxel Hand Gripping Haft)
        // -------------------------------------------------------------
        var skinMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.78f, 0.58f, 0.45f),
            Roughness = 0.75f
        };

        // Main Hand Body
        var handMesh = new MeshInstance3D
        {
            Name = "HandMesh",
            Mesh = new BoxMesh { Size = new Vector3(0.092f, 0.088f, 0.10f) },
            MaterialOverride = skinMaterial,
            Position = new Vector3(0.0f, 0.0f, -0.05f)
        };
        _armPivot.AddChild(handMesh);

        // Gripped Thumb Voxel
        var thumbMesh = new MeshInstance3D
        {
            Name = "ThumbMesh",
            Mesh = new BoxMesh { Size = new Vector3(0.035f, 0.045f, 0.055f) },
            MaterialOverride = skinMaterial,
            Position = new Vector3(-0.045f, 0.035f, -0.04f)
        };
        _armPivot.AddChild(thumbMesh);

        // -------------------------------------------------------------
        // 3. TOOL ROOT & AUTHENTIC MICRO-VOXEL MESH
        // -------------------------------------------------------------
        // Gripped firmly in palm: haft extends upward and forward at natural 40° angle
        _toolRoot = new Node3D
        {
            Name = "ToolRoot",
            Position = new Vector3(0.0f, 0.03f, -0.06f),
            RotationDegrees = new Vector3(32.0f, 15.0f, -8.0f)
        };
        _armPivot.AddChild(_toolRoot);

        _voxelToolMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.40f,
            Metallic = 0.70f
        };

        _voxelToolMeshInstance = new MeshInstance3D
        {
            Name = "VoxelToolMeshInstance",
            MaterialOverride = _voxelToolMaterial
        };
        _toolRoot.AddChild(_voxelToolMeshInstance);

        RebuildVoxelToolMesh();
    }

    /// <summary>
    /// Rebuilds the authentic micro-voxel pickaxe mesh based on current sharpening wear level.
    /// Strictly conserves physical mass and updates authoritative striker parameters.
    /// </summary>
    public void SetSharpeningLevel(float level)
    {
        _sharpeningLevel = Math.Clamp(level, 0.0f, 1.0f);
        EquippedStriker = VoxelToolModelGenerator.GetAuthoritativeStriker(_sharpeningLevel, 12.0f);
        RebuildVoxelToolMesh();
    }

    private void RebuildVoxelToolMesh()
    {
        if (_voxelToolMeshInstance == null) return;

        var voxels = VoxelToolModelGenerator.BuildAuthenticVoxelPickaxe(_sharpeningLevel);
        ArrayMesh mesh = VoxelToolMeshBuilder.BuildMesh(voxels);
        _voxelToolMeshInstance.Mesh = mesh;
    }

    /// <summary>
    /// Equips a new tool into the avatar's hand with authentic physical striker geometry.
    /// </summary>
    public void SetEquippedTool(string displayName, in StrikerGeometry striker, Color headColor)
    {
        ToolDisplayName = displayName;
        EquippedStriker = striker;

        if (_toolRoot != null)
        {
            _toolRoot.Visible = striker.StrikerMaterial != MaterialId.Bone;
        }

        if (striker.StrikerMaterial == MaterialId.MetalIron || striker.StrikerMaterial == MaterialId.MetalSteel)
        {
            RebuildVoxelToolMesh();
        }
    }

    /// <summary>
    /// Triggers an authentic procedural strike swing arc.
    /// </summary>
    public void TriggerSwing(float durationSeconds = 0.20f)
    {
        _swingDurationSeconds = MathF.Max(0.08f, durationSeconds);
        _swingProgress = 0.0f; // start swing
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _idleTime += dt;

        if (_swingProgress < 1.0f)
        {
            _swingProgress += dt / _swingDurationSeconds;
            if (_swingProgress > 1.0f) _swingProgress = 1.0f;

            // 3-Phase Procedural Swing Arc:
            // Phase 1 (0.0 to 0.22): Fast windup pull-back & lift
            // Phase 2 (0.22 to 0.62): High-velocity downward strike forward to contact plane
            // Phase 3 (0.62 to 1.0): Elastic recoil bounce & return to rest
            if (_swingProgress < 0.22f)
            {
                float t = _swingProgress / 0.22f;
                float ease = Mathf.Ease(t, -2.0f);
                _armPivot.Position = RestPosition.Lerp(WindupPosition, ease);
                _armPivot.RotationDegrees = RestRotationDeg.Lerp(WindupRotationDeg, ease);
            }
            else if (_swingProgress < 0.62f)
            {
                float t = (_swingProgress - 0.22f) / 0.40f;
                float ease = Mathf.Ease(t, 2.5f);
                _armPivot.Position = WindupPosition.Lerp(StrikePosition, ease);
                _armPivot.RotationDegrees = WindupRotationDeg.Lerp(StrikeRotationDeg, ease);
            }
            else
            {
                float t = (_swingProgress - 0.62f) / 0.38f;
                float ease = Mathf.Ease(t, -1.8f);
                _armPivot.Position = StrikePosition.Lerp(RestPosition, ease);
                _armPivot.RotationDegrees = StrikeRotationDeg.Lerp(RestRotationDeg, ease);
            }
        }
        else
        {
            // Subtle idle breathing sway (0.8 Hz)
            float swayX = MathF.Sin(_idleTime * 1.6f) * 0.003f;
            float swayY = MathF.Cos(_idleTime * 3.2f) * 0.004f;

            _armPivot.Position = RestPosition + new Vector3(swayX, swayY, 0.0f);
            _armPivot.RotationDegrees = RestRotationDeg + new Vector3(swayY * 100.0f, swayX * 70.0f, 0.0f);
        }
    }
}
