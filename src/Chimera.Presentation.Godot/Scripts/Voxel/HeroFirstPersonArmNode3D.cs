using System;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Embodied First-Person Avatar Arm & Sculpted Discrete Voxel Tool Presenter for Project Chimera.
/// Enforces Law IX (Embodied Agency) & Law X (Voxel Asset Artistry & Pixel-Theory Standard):
/// - Physically renders the hero's right arm (stepped micro-voxel sleeve, cuff, and articulated knuckle fist)
///   and equipped micro-voxel tool with zero primitive BoxMesh mockups.
/// - Viewmodel perspective: natural 35°-45° canted grip with forward-pointing arched chisel beak.
/// - Law X No-Clip Depth Isolation: material render priority and no-clip depth prevent clipping through nearby blocks.
/// - Dynamic locomotion bobbing: natural stride frequency and bobbing displacement synced to player velocity.
/// - Dynamic simulation feedback: sharpening slider physically erodes tip voxels, sheds tool mass,
///   concentrates tip contact area, and alters applied shear stress in <see cref="UniversalKineticStrikerEngine"/>.
/// </summary>
public partial class HeroFirstPersonArmNode3D : Node3D
{
    public enum WeaponKinematicClass
    {
        ChoppingToolOrAxe,  // Pickaxes, axes, hammers: downward arc & bounce
        ThrustingPolearm,   // Spears, daggers, rapiers: linear piston thrust forward
        SlashingSword,      // Gladius, adamantine blade: horizontal sweeping diagonal slash
        DefensiveShield,    // Round shield: forward-canted bracing punch & block
        EngineeringOrUtility // Lanterns, vials, coils, blocks: subtle forward inspect/use push
    }

    public WeaponKinematicClass ActiveKinematicClass { get; private set; } = WeaponKinematicClass.ChoppingToolOrAxe;

    // Natural first-person viewmodel resting pose (prominently framed in lower-right quadrant)
    private static readonly Vector3 RestPosition = new(0.22f, -0.20f, -0.32f);
    private static readonly Vector3 RestRotationDeg = new(-22.0f, -16.0f, -6.0f);

    // Peak strike impact pose (forward-down thrust towards crosshair contact plane)
    private static readonly Vector3 StrikePosition = new(0.08f, -0.16f, -0.42f);
    private static readonly Vector3 StrikeRotationDeg = new(-52.0f, -24.0f, -4.0f);

    // Windup pose (drawn back and raised)
    private static readonly Vector3 WindupPosition = new(0.26f, -0.14f, -0.26f);
    private static readonly Vector3 WindupRotationDeg = new(12.0f, -8.0f, 14.0f);

    // Dynamic Poses for Weapon Classes:
    // 1. Thrusting (Spear / Boar Pike / Scalpel)
    private static readonly Vector3 ThrustWindupPos = new(0.24f, -0.18f, -0.18f);
    private static readonly Vector3 ThrustWindupRot = new(-5.0f, -12.0f, 0.0f);
    private static readonly Vector3 ThrustStrikePos = new(0.04f, -0.06f, -0.58f);
    private static readonly Vector3 ThrustStrikeRot = new(-2.0f, -8.0f, 0.0f);

    // 2. Slashing (Gladius / Adamantine Blade)
    private static readonly Vector3 SlashWindupPos = new(0.32f, -0.06f, -0.24f);
    private static readonly Vector3 SlashWindupRot = new(20.0f, 35.0f, -15.0f);
    private static readonly Vector3 SlashStrikePos = new(-0.06f, -0.22f, -0.42f);
    private static readonly Vector3 SlashStrikeRot = new(-35.0f, -48.0f, 35.0f);

    // 3. Shield Guard (Round Shield)
    private static readonly Vector3 ShieldRestPos = new(0.14f, -0.16f, -0.28f);
    private static readonly Vector3 ShieldRestRot = new(-8.0f, -22.0f, 5.0f);
    private static readonly Vector3 ShieldBracePos = new(0.00f, -0.08f, -0.36f);
    private static readonly Vector3 ShieldBraceRot = new(0.0f, -5.0f, 0.0f);

    // Active tool striker geometry driving physical damage calculations
    public StrikerGeometry EquippedStriker { get; private set; }
    public string ToolDisplayName { get; private set; } = "Forged Iron Pickaxe (Micro-Voxel)";
    public bool IsBareFists => EquippedStriker.StrikerMaterial == MaterialId.Bone;
    public float SharpeningLevel => _sharpeningLevel;

    // Visual nodes
    private Node3D _armPivot = null!;
    private Node3D _toolRoot = null!;
    private MeshInstance3D _voxelArmMeshInstance = null!;
    private StandardMaterial3D _voxelArmMaterial = null!;
    private MeshInstance3D _voxelToolMeshInstance = null!;
    private StandardMaterial3D _voxelToolMaterial = null!;
    private MultiMeshInstance3D _toolSplatMultiMesh = null!;
    private ShaderMaterial _toolSplatMaterial = null!;
    private GaussianSplatAnchorTable _splatAnchorTable = null!;

    // Procedural swing state + ActiveRagdollLimbEngine PD-torque solver
    private readonly ActiveRagdollLimbEngine _ragdollEngine = new();
    public ActiveRagdollLimbEngine RagdollEngine => _ragdollEngine;
    public ActiveRagdollArmSnapshot LatestRagdollSnapshot { get; private set; }
    public HeldItemPhysicsProfile HeldProfile => _ragdollEngine.HeldItem;

    private Vector3 _latestHeroVelocity;
    private Vector3 _latestHeroForward = Vector3.Forward;
    private bool _latestIsGrounded = true;
    private float _cameraYawRateRadS;
    private float _cameraPitchRateRadS;
    private float _lastCamYaw;
    private float _lastCamPitch;
    private bool _hasLastCamAngles;

    private float _swingProgress = 1.0f; // 1.0 = idle, 0.0..1.0 = actively swinging
    private float _swingDurationSeconds = 0.18f;
    private float _idleTime = 0.0f;
    private float _sharpeningLevel = 1.0f; // 1.0 = razor-honed, 0.0 = blunt/worn

    // Locomotion bobbing
    private float _bobbingPhase = 0.0f;
    private float _currentSpeed = 0.0f;

    public override void _Ready()
    {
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
        // 1. EMBODIED MICRO-VOXEL ARM & ARTICULATED FIST (Law IV & Law X)
        // -------------------------------------------------------------
        _voxelArmMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.85f,
            NoDepthTest = true, // Law X No-Clip Depth Isolation
            RenderPriority = 10
        };

        var armVoxels = VoxelToolModelGenerator.BuildAuthenticVoxelHeroArm();
        _voxelArmMeshInstance = new MeshInstance3D
        {
            Name = "VoxelArmMeshInstance",
            Mesh = VoxelToolMeshBuilder.BuildMesh(armVoxels),
            MaterialOverride = _voxelArmMaterial
        };
        _armPivot.AddChild(_voxelArmMeshInstance);

        // -------------------------------------------------------------
        // 2. TOOL ROOT & AUTHENTIC MICRO-VOXEL MESH
        // -------------------------------------------------------------
        _toolRoot = new Node3D
        {
            Name = "ToolRoot",
            Position = new Vector3(0.0f, -0.02f, -0.04f),
            RotationDegrees = new Vector3(-42.0f, 6.0f, -10.0f)
        };
        _armPivot.AddChild(_toolRoot);

        _voxelToolMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.65f, // Satin wood/metal sheen
            Metallic = 0.20f,
            NoDepthTest = true, // Law X No-Clip Depth Isolation
            RenderPriority = 11
        };

        _voxelToolMeshInstance = new MeshInstance3D
        {
            Name = "VoxelToolMeshInstance",
            MaterialOverride = _voxelToolMaterial
        };
        _toolRoot.AddChild(_voxelToolMeshInstance);

        // -------------------------------------------------------------
        // 3. 3D GAUSSIAN SPLAT RADIANCE SHEEN OVERLAY (Mode [3] Sheen)
        // -------------------------------------------------------------
        var splatShader = GD.Load<Shader>("res://Shaders/gaussian_splat.gdshader");
        _toolSplatMaterial = new ShaderMaterial
        {
            Shader = splatShader
        };
        _toolSplatMaterial.SetShaderParameter("u_billboard", false);
        _toolSplatMaterial.SetShaderParameter("u_splat_size_mult", 1.05f);
        _toolSplatMaterial.SetShaderParameter("u_falloff_sharpness", 3.2f);

        _toolSplatMultiMesh = new MultiMeshInstance3D
        {
            Name = "ToolSplatMultiMesh",
            MaterialOverride = _toolSplatMaterial
        };
        _toolRoot.AddChild(_toolSplatMultiMesh);

        _splatAnchorTable = new GaussianSplatAnchorTable(8192);

        RebuildVoxelToolMesh();
    }

    /// <summary>
    /// Updates player locomotion state for natural viewmodel walking bobbing.
    /// Supports radial tangent velocity when <paramref name="localUp"/> is provided.
    /// </summary>
    public void UpdateLocomotion(Vector3 heroVelocity, bool isGrounded, bool isSprinting, double delta, Vector3? localUp = null)
    {
        float dt = (float)delta;
        _latestHeroVelocity = heroVelocity;
        _latestIsGrounded = isGrounded;
        float horizontalSpeed;
        if (localUp.HasValue && localUp.Value.LengthSquared() > 1e-6f)
        {
            Vector3 up = localUp.Value.Normalized();
            horizontalSpeed = (heroVelocity - (up * heroVelocity.Dot(up))).Length();
        }
        else
        {
            horizontalSpeed = new Vector2(heroVelocity.X, heroVelocity.Z).Length();
        }
        _currentSpeed = Mathf.Lerp(_currentSpeed, horizontalSpeed, Math.Min(1.0f, dt * 8.0f));

        if (isGrounded && _currentSpeed > 0.15f)
        {
            float strideFreq = (isSprinting ? 12.0f : 8.5f) * Math.Clamp(_currentSpeed / 4.3f, 0.4f, 2.0f);
            _bobbingPhase += strideFreq * dt;
        }

        if (GetParent() is Node3D camNode && dt > 0.0005f)
        {
            _latestHeroForward = -camNode.GlobalTransform.Basis.Z;
            Vector3 rot = camNode.GlobalRotation;
            if (_hasLastCamAngles)
            {
                float dYaw = Mathf.Wrap(rot.Y - _lastCamYaw, -MathF.PI, MathF.PI);
                float dPitch = Mathf.Wrap(rot.X - _lastCamPitch, -MathF.PI, MathF.PI);
                _cameraYawRateRadS = Math.Clamp(dYaw / dt, -14.0f, 14.0f);
                _cameraPitchRateRadS = Math.Clamp(dPitch / dt, -14.0f, 14.0f);
            }
            _lastCamYaw = rot.Y;
            _lastCamPitch = rot.X;
            _hasLastCamAngles = true;
        }
    }

    public void ApplyPhysicalImpactRecoil(float materialHardness01, float impactVelocityMs)
    {
        _ragdollEngine.ApplyImpactRecoilImpulse(materialHardness01, impactVelocityMs);
    }

    /// <summary>
    /// Rebuilds the authentic micro-voxel pickaxe or hammer mesh based on current tool and sharpening.
    /// Strictly conserves physical mass and updates authoritative striker parameters.
    /// </summary>
    public void SetSharpeningLevel(float level)
    {
        _sharpeningLevel = Math.Clamp(level, 0.0f, 1.0f);
        if (EquippedStriker.StrikerMaterial == MaterialId.MetalIron || EquippedStriker.StrikerMaterial == MaterialId.MetalSteel)
        {
            EquippedStriker = VoxelToolModelGenerator.GetAuthoritativeStriker(_sharpeningLevel, EquippedStriker.VelocityMs);
        }
        RebuildVoxelToolMesh();
    }

    private void RebuildVoxelToolMesh()
    {
        if (_voxelToolMeshInstance == null) return;

        ToolMicroVoxel[] voxels;
        if (EquippedStriker.StrikerMaterial == MaterialId.MetalBronze)
        {
            // Heavy Bronze Sledgehammer
            voxels = VoxelToolModelGenerator.BuildAuthenticVoxelSledgehammer();
        }
        else
        {
            // Pickaxe (Iron or Steel)
            voxels = VoxelToolModelGenerator.BuildAuthenticVoxelPickaxe(_sharpeningLevel);
        }

        ArrayMesh mesh = VoxelToolMeshBuilder.BuildMesh(voxels);
        _voxelToolMeshInstance.Mesh = mesh;
        UpdateSplatCloud(voxels);
    }

    private void UpdateSplatCloud(ToolMicroVoxel[]? voxels)
    {
        if (_toolSplatMultiMesh == null || _splatAnchorTable == null || voxels == null || voxels.Length == 0)
        {
            if (_toolSplatMultiMesh != null) _toolSplatMultiMesh.Multimesh = null;
            return;
        }

        int count = _splatAnchorTable.GenerateFromVoxels(voxels, 0.35f);
        if (count == 0)
        {
            _toolSplatMultiMesh.Multimesh = null;
            return;
        }

        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(1.0f, 1.0f) },
            InstanceCount = count
        };

        for (int i = 0; i < count; i++)
        {
            ref readonly var pt = ref _splatAnchorTable.GetPoint(i);
            Vector3 tangent = new Vector3(pt.Tangent.X, pt.Tangent.Y, pt.Tangent.Z);
            Vector3 bitangent = new Vector3(pt.Bitangent.X, pt.Bitangent.Y, pt.Bitangent.Z);
            Vector3 normal = new Vector3(pt.Normal.X, pt.Normal.Y, pt.Normal.Z);

            Basis basis = new Basis(
                tangent * (pt.CovarianceScale.X * 1.55f),
                bitangent * (pt.CovarianceScale.Y * 1.55f),
                normal * (pt.CovarianceScale.Z * 1.20f)
            );
            Vector3 origin = new Vector3(pt.Position.X, pt.Position.Y, pt.Position.Z);
            mm.SetInstanceTransform(i, new Transform3D(basis, origin));

            Color col = new Color(
                Math.Clamp(pt.ShDcRgb.X / GaussianSplatAnchorTable.SphericalHarmonicsY00, 0f, 1f),
                Math.Clamp(pt.ShDcRgb.Y / GaussianSplatAnchorTable.SphericalHarmonicsY00, 0f, 1f),
                Math.Clamp(pt.ShDcRgb.Z / GaussianSplatAnchorTable.SphericalHarmonicsY00, 0f, 1f),
                pt.Opacity
            );
            mm.SetInstanceColor(i, col);

            Color custom = new Color(pt.ShAnisotropicSheen.X, pt.ShAnisotropicSheen.Y, pt.ShAnisotropicSheen.Z, pt.Metallic);
            mm.SetInstanceCustomData(i, custom);
        }

        _toolSplatMultiMesh.Multimesh = mm;
    }

    /// <summary>
    /// Equips a new tool into the avatar's hand with authentic physical striker geometry.
    /// </summary>
    public void SetEquippedTool(string displayName, in StrikerGeometry striker, Color headColor)
    {
        ToolDisplayName = displayName;
        EquippedStriker = striker;
        float massKg = striker.StrikerMaterial == MaterialId.Bone ? 0.0f : striker.MassKg;
        _ragdollEngine.SetHeldItem(new HeldItemPhysicsProfile(massKg, 0.55f, 1.0f, striker.SharpnessRatio, ItemQualityTier.Ordinary));

        if (_toolRoot != null)
        {
            _toolRoot.Visible = striker.StrikerMaterial != MaterialId.Bone;
        }

        RebuildVoxelToolMesh();
    }

    /// <summary>
    /// Equips a discrete micro-voxel mesh from the master item catalog directly into the avatar's hand.
    /// </summary>
    public void SetCustomToolMesh(string displayName, ArrayMesh mesh, in StrikerGeometry striker, Material? materialOverride = null)
    {
        ToolDisplayName = displayName;
        EquippedStriker = striker;
        _ragdollEngine.SetHeldItem(new HeldItemPhysicsProfile(striker.MassKg, 0.55f, 1.0f, striker.SharpnessRatio, ItemQualityTier.Ordinary));

        if (_toolRoot != null)
        {
            _toolRoot.Visible = true;
        }

        if (_voxelToolMeshInstance != null)
        {
            _voxelToolMeshInstance.Mesh = mesh;
            _voxelToolMeshInstance.MaterialOverride = materialOverride;
        }
    }

    /// <summary>
    /// Equips an authentic micro-voxel item from the master catalog by key (e.g. "steel_battleaxe", "water_bucket").
    /// Automatically looks up discrete micro-voxel topology, physics parameters, and striker geometry.
    /// </summary>
    public void EquipCatalogItem(string itemKey)
    {
        var def = MicroVoxelItemCatalog.Get(itemKey);
        if (def != null)
        {
            var mesh = MicroVoxelItemCatalog.GetMesh(itemKey);
            var mat = MicroVoxelItemCatalog.GetMaterial(itemKey);
            var striker = new StrikerGeometry(
                def.MassKg,
                14.0f,
                def.ContactAreaMm2,
                def.Sharpness,
                def.Material
            );
            SetCustomToolMesh(def.DisplayName, mesh, striker, mat);

            var voxels = def.VoxelBuilder?.Invoke();
            UpdateSplatCloud(voxels);

            // Dynamically assign weapon kinematic class
            if (itemKey.Contains("spear") || itemKey.Contains("scalpel") || itemKey.Contains("dagger"))
            {
                ActiveKinematicClass = WeaponKinematicClass.ThrustingPolearm;
            }
            else if (itemKey.Contains("sword") || itemKey.Contains("blade"))
            {
                ActiveKinematicClass = WeaponKinematicClass.SlashingSword;
            }
            else if (itemKey.Contains("shield"))
            {
                ActiveKinematicClass = WeaponKinematicClass.DefensiveShield;
            }
            else if (def.Category == MicroVoxelItemCatalog.ItemCategory.Engineering || def.Category == MicroVoxelItemCatalog.ItemCategory.Utility || def.Category == MicroVoxelItemCatalog.ItemCategory.Blocks)
            {
                ActiveKinematicClass = WeaponKinematicClass.EngineeringOrUtility;
            }
            else
            {
                ActiveKinematicClass = WeaponKinematicClass.ChoppingToolOrAxe;
            }
        }
        else
        {
            ActiveKinematicClass = WeaponKinematicClass.ChoppingToolOrAxe;
            RebuildVoxelToolMesh();
        }
    }

    /// <summary>
    /// Triggers an authentic procedural strike swing arc.
    /// </summary>
    public void TriggerSwing(float durationSeconds = 0.18f)
    {
        _swingDurationSeconds = MathF.Max(0.08f, durationSeconds);
        _swingProgress = 0.0f; // start swing
        _ragdollEngine.RequestPhysicalSwing();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _idleTime += dt;

        LatestRagdollSnapshot = _ragdollEngine.Step(
            dt,
            new SVector3(_latestHeroVelocity.X, _latestHeroVelocity.Y, _latestHeroVelocity.Z),
            new SVector3(_latestHeroForward.X, 0f, _latestHeroForward.Z),
            _cameraYawRateRadS,
            _cameraPitchRateRadS,
            _latestIsGrounded,
            swingHeld: false);
        _cameraYawRateRadS = Mathf.Lerp(_cameraYawRateRadS, 0f, MathF.Min(1.0f, dt * 14.0f));
        _cameraPitchRateRadS = Mathf.Lerp(_cameraPitchRateRadS, 0f, MathF.Min(1.0f, dt * 14.0f));

        // Dynamic locomotion bobbing
        float bobX = 0f;
        float bobY = 0f;
        if (_currentSpeed > 0.15f)
        {
            float bobAmount = Math.Clamp(_currentSpeed / 4.5f, 0.0f, 1.0f);
            bobX = MathF.Cos(_bobbingPhase * 0.5f) * (0.010f * bobAmount);
            bobY = MathF.Abs(MathF.Sin(_bobbingPhase)) * (0.014f * bobAmount);
        }

        Vector3 effectiveRestPos = ActiveKinematicClass == WeaponKinematicClass.DefensiveShield ? ShieldRestPos : RestPosition;
        Vector3 effectiveRestRot = ActiveKinematicClass == WeaponKinematicClass.DefensiveShield ? ShieldRestRot : RestRotationDeg;

        Vector3 currentWindupPos, currentWindupRot, currentStrikePos, currentStrikeRot;
        switch (ActiveKinematicClass)
        {
            case WeaponKinematicClass.ThrustingPolearm:
                currentWindupPos = ThrustWindupPos; currentWindupRot = ThrustWindupRot;
                currentStrikePos = ThrustStrikePos; currentStrikeRot = ThrustStrikeRot;
                break;
            case WeaponKinematicClass.SlashingSword:
                currentWindupPos = SlashWindupPos; currentWindupRot = SlashWindupRot;
                currentStrikePos = SlashStrikePos; currentStrikeRot = SlashStrikeRot;
                break;
            case WeaponKinematicClass.DefensiveShield:
                currentWindupPos = ShieldRestPos; currentWindupRot = ShieldRestRot;
                currentStrikePos = ShieldBracePos; currentStrikeRot = ShieldBraceRot;
                break;
            case WeaponKinematicClass.EngineeringOrUtility:
                currentWindupPos = RestPosition + new Vector3(0.02f, 0.02f, 0.04f);
                currentWindupRot = RestRotationDeg + new Vector3(4.0f, -4.0f, 2.0f);
                currentStrikePos = RestPosition + new Vector3(-0.04f, 0.04f, -0.12f);
                currentStrikeRot = RestRotationDeg + new Vector3(-12.0f, -6.0f, 0.0f);
                break;
            default:
                currentWindupPos = WindupPosition; currentWindupRot = WindupRotationDeg;
                currentStrikePos = StrikePosition; currentStrikeRot = StrikeRotationDeg;
                break;
        }

        if (_swingProgress < 1.0f)
        {
            _swingProgress += dt / _swingDurationSeconds;
            if (_swingProgress > 1.0f) _swingProgress = 1.0f;

            // 3-Phase Procedural Swing Arc:
            // Phase 1 (0.0 to 0.20): Snappy windup pull-back & lift
            // Phase 2 (0.20 to 0.58): High-velocity downward strike forward to contact plane
            // Phase 3 (0.58 to 1.0): Elastic recoil bounce & return to rest
            if (_swingProgress < 0.20f)
            {
                float t = _swingProgress / 0.20f;
                float ease = Mathf.Ease(t, -2.0f);
                _armPivot.Position = effectiveRestPos.Lerp(currentWindupPos, ease) + new Vector3(bobX, -bobY, 0.0f);
                _armPivot.RotationDegrees = effectiveRestRot.Lerp(currentWindupRot, ease);
            }
            else if (_swingProgress < 0.58f)
            {
                float t = (_swingProgress - 0.20f) / 0.38f;
                float ease = Mathf.Ease(t, 2.5f);
                _armPivot.Position = currentWindupPos.Lerp(currentStrikePos, ease) + new Vector3(bobX, -bobY, 0.0f);
                _armPivot.RotationDegrees = currentWindupRot.Lerp(currentStrikeRot, ease);
            }
            else
            {
                float t = (_swingProgress - 0.58f) / 0.42f;
                float ease = Mathf.Ease(t, -1.8f);
                _armPivot.Position = currentStrikePos.Lerp(effectiveRestPos, ease) + new Vector3(bobX, -bobY, 0.0f);
                _armPivot.RotationDegrees = currentStrikeRot.Lerp(effectiveRestRot, ease);
            }
        }
        else
        {
            // Subtle idle breathing sway (0.8 Hz) + Locomotion Bobbing
            float swayX = MathF.Sin(_idleTime * 1.6f) * 0.003f + bobX;
            float swayY = MathF.Cos(_idleTime * 3.2f) * 0.004f - bobY;

            _armPivot.Position = effectiveRestPos + new Vector3(swayX, swayY, 0.0f);
            _armPivot.RotationDegrees = effectiveRestRot + new Vector3(swayY * 70.0f, swayX * 50.0f, 0.0f);
        }
    }
}
