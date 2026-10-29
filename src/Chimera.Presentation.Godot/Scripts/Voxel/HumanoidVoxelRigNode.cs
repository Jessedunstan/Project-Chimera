using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Presentation;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using GBasis = Godot.Basis;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// 3D Compound Voxel Rig for humanoid pawns adhering to the Minecraft / Blockbench box model.
/// Composed of discrete box meshes for Head, Torso, LeftArm, RightArm, LeftLeg, and RightLeg.
/// Features:
/// 1. Procedural limb swings articulated from shoulder and hip joints.
/// 2. Two-Bone FABRIK / Analytical IK driving hands and jaw to defender anatomical sockets.
/// 3. Standard anatomical socket registry (e.g. Target.GetSocket("LeftEar")).
/// 4. Dynamic limb unparenting pipeline for Dwarf Fortress dismemberment (DfWoundOutcome.SeveredLimb).
/// 5. Concentric severed tissue cap shader application to amputation stumps.
/// </summary>
public partial class HumanoidVoxelRigNode : Node3D
{
    private MeshInstance3D _torsoMesh = null!;
    private Node3D _headPivot = null!;
    private MeshInstance3D _headMesh = null!;
    private MeshInstance3D _leftEarMesh = null!;
    private MeshInstance3D _rightEarMesh = null!;
    private Node3D _leftArmPivot = null!;
    private MeshInstance3D _leftArmMesh = null!;
    private Node3D _rightArmPivot = null!;
    private MeshInstance3D _rightArmMesh = null!;
    private Node3D _leftLegPivot = null!;
    private MeshInstance3D _leftLegMesh = null!;
    private Node3D _rightLegPivot = null!;
    private MeshInstance3D _rightLegMesh = null!;

    private StandardMaterial3D _skinMaterial = null!;
    private StandardMaterial3D _clothingMaterial = null!;
    private StandardMaterial3D _headMaterial = null!;
    private Shader? _severedCapShader;

    // Track active amputations to prevent duplicate unparenting
    private readonly HashSet<byte> _amputatedParts = new();

    // Active Contact IK Goals
    private bool _hasLeftHandIk;
    private GVector3 _leftHandIkTarget;
    private float _leftHandIkWeight;

    private bool _hasRightHandIk;
    private GVector3 _rightHandIkTarget;
    private float _rightHandIkWeight;

    private bool _hasJawIk;
    private GVector3 _jawIkTarget;
    private float _jawIkWeight;
    private float _jawBitePhase;

    public override void _Ready()
    {
        // 1. Materials
        _clothingMaterial = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.25f, 0.45f, 0.75f), // Colonist tunic
            Roughness = 0.8f
        };

        _skinMaterial = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.92f, 0.76f, 0.62f), // Skin tone
            Roughness = 0.7f
        };

        _headMaterial = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.92f, 0.76f, 0.62f),
            Roughness = 0.7f
        };

        // 2. Torso (0.50m wide, 0.70m tall, 0.30m deep)
        _torsoMesh = new MeshInstance3D
        {
            Name = "Torso",
            Mesh = new BoxMesh { Size = new GVector3(0.50f, 0.70f, 0.30f) },
            Position = new GVector3(0.0f, 1.00f, 0.0f),
            MaterialOverride = _clothingMaterial
        };
        AddChild(_torsoMesh);

        // 3. Head & Pivot (0.50m cubic box, pivot at neck Y = 1.35m)
        _headPivot = new Node3D
        {
            Name = "HeadPivot",
            Position = new GVector3(0.0f, 1.35f, 0.0f)
        };
        _headMesh = new MeshInstance3D
        {
            Name = "Head",
            Mesh = new BoxMesh { Size = new GVector3(0.50f, 0.50f, 0.50f) },
            Position = new GVector3(0.0f, 0.25f, 0.0f),
            MaterialOverride = _headMaterial
        };
        _headPivot.AddChild(_headMesh);

        // Sub-boxes for Ears (Minecraft / Blockbench box detailing)
        _leftEarMesh = new MeshInstance3D
        {
            Name = "LeftEar",
            Mesh = new BoxMesh { Size = new GVector3(0.06f, 0.14f, 0.08f) },
            Position = new GVector3(-0.26f, 0.02f, 0.0f),
            MaterialOverride = _skinMaterial
        };
        _headMesh.AddChild(_leftEarMesh);

        _rightEarMesh = new MeshInstance3D
        {
            Name = "RightEar",
            Mesh = new BoxMesh { Size = new GVector3(0.06f, 0.14f, 0.08f) },
            Position = new GVector3(0.26f, 0.02f, 0.0f),
            MaterialOverride = _skinMaterial
        };
        _headMesh.AddChild(_rightEarMesh);

        AddChild(_headPivot);

        // 4. Left Arm & Shoulder Pivot (0.20m x 0.70m x 0.25m, shoulder at X = -0.35m, Y = 1.35m)
        _leftArmPivot = new Node3D
        {
            Name = "LeftArmPivot",
            Position = new GVector3(-0.35f, 1.35f, 0.0f)
        };
        _leftArmMesh = new MeshInstance3D
        {
            Name = "LeftArm",
            Mesh = new BoxMesh { Size = new GVector3(0.20f, 0.70f, 0.25f) },
            Position = new GVector3(0.0f, -0.35f, 0.0f),
            MaterialOverride = _skinMaterial
        };
        _leftArmPivot.AddChild(_leftArmMesh);
        AddChild(_leftArmPivot);

        // 5. Right Arm & Shoulder Pivot (0.20m x 0.70m x 0.25m, shoulder at X = 0.35m, Y = 1.35m)
        _rightArmPivot = new Node3D
        {
            Name = "RightArmPivot",
            Position = new GVector3(0.35f, 1.35f, 0.0f)
        };
        _rightArmMesh = new MeshInstance3D
        {
            Name = "RightArm",
            Mesh = new BoxMesh { Size = new GVector3(0.20f, 0.70f, 0.25f) },
            Position = new GVector3(0.0f, -0.35f, 0.0f),
            MaterialOverride = _skinMaterial
        };
        _rightArmPivot.AddChild(_rightArmMesh);
        AddChild(_rightArmPivot);

        // 6. Left Leg & Hip Pivot (0.23m x 0.65m x 0.25m, hip at X = -0.135m, Y = 0.65m)
        _leftLegPivot = new Node3D
        {
            Name = "LeftLegPivot",
            Position = new GVector3(-0.135f, 0.65f, 0.0f)
        };
        _leftLegMesh = new MeshInstance3D
        {
            Name = "LeftLeg",
            Mesh = new BoxMesh { Size = new GVector3(0.23f, 0.65f, 0.25f) },
            Position = new GVector3(0.0f, -0.325f, 0.0f),
            MaterialOverride = _clothingMaterial
        };
        _leftLegPivot.AddChild(_leftLegMesh);
        AddChild(_leftLegPivot);

        // 7. Right Leg & Hip Pivot (0.23m x 0.65m x 0.25m, hip at X = 0.135m, Y = 0.65m)
        _rightLegPivot = new Node3D
        {
            Name = "RightLegPivot",
            Position = new GVector3(0.135f, 0.65f, 0.0f)
        };
        _rightLegMesh = new MeshInstance3D
        {
            Name = "RightLeg",
            Mesh = new BoxMesh { Size = new GVector3(0.23f, 0.65f, 0.25f) },
            Position = new GVector3(0.0f, -0.325f, 0.0f),
            MaterialOverride = _clothingMaterial
        };
        _rightLegPivot.AddChild(_rightLegMesh);
        AddChild(_rightLegPivot);

        // Load severed tissue cap shader
        _severedCapShader = ResourceLoader.Load<Shader>("res://Shaders/severed_tissue_cap.gdshader");
    }

    /// <summary>
    /// Anatomical socket query returning global 3D coordinates.
    /// Supports Target.GetSocket("LeftEar"), Target.GetSocket("Throat"), etc.
    /// </summary>
    public GVector3 GetSocket(string socketName)
    {
        if (Enum.TryParse<AnatomicalSocketId>(socketName, ignoreCase: true, out var socketId))
        {
            return GetSocketPosition(socketId);
        }

        // Fallback fuzzy search
        return socketName.ToLowerInvariant() switch
        {
            "leftear" => GetSocketPosition(AnatomicalSocketId.LeftEar),
            "rightear" => GetSocketPosition(AnatomicalSocketId.RightEar),
            "throat" or "neck" => GetSocketPosition(AnatomicalSocketId.Throat),
            "jaw" or "mouth" or "teeth" => GetSocketPosition(AnatomicalSocketId.Jaw),
            "heart" => GetSocketPosition(AnatomicalSocketId.Heart),
            "head" => GetSocketPosition(AnatomicalSocketId.Head),
            "torso" or "chest" => GetSocketPosition(AnatomicalSocketId.Torso),
            "lefthand" => GetSocketPosition(AnatomicalSocketId.LeftHand),
            "righthand" => GetSocketPosition(AnatomicalSocketId.RightHand),
            _ => GlobalPosition + new GVector3(0.0f, 1.0f, 0.0f)
        };
    }

    /// <summary>
    /// Gets global position for a strongly-typed anatomical socket.
    /// </summary>
    public GVector3 GetSocketPosition(AnatomicalSocketId socketId)
    {
        return socketId switch
        {
            AnatomicalSocketId.Head => _headMesh.GlobalPosition + new GVector3(0.0f, 0.25f, 0.0f),
            AnatomicalSocketId.Jaw => _headMesh.GlobalPosition + (_headMesh.GlobalTransform.Basis * new GVector3(0.0f, -0.18f, 0.25f)),
            AnatomicalSocketId.LeftEar => _headMesh.GlobalPosition + (_headMesh.GlobalTransform.Basis * new GVector3(-0.26f, 0.02f, 0.0f)),
            AnatomicalSocketId.RightEar => _headMesh.GlobalPosition + (_headMesh.GlobalTransform.Basis * new GVector3(0.26f, 0.02f, 0.0f)),
            AnatomicalSocketId.Throat => _headPivot.GlobalPosition + (_headPivot.GlobalTransform.Basis * new GVector3(0.0f, -0.05f, 0.15f)),
            AnatomicalSocketId.Torso => _torsoMesh.GlobalPosition,
            AnatomicalSocketId.Heart => _torsoMesh.GlobalPosition + (_torsoMesh.GlobalTransform.Basis * new GVector3(-0.10f, 0.15f, 0.16f)),
            AnatomicalSocketId.LeftShoulder => _leftArmPivot.GlobalPosition,
            AnatomicalSocketId.RightShoulder => _rightArmPivot.GlobalPosition,
            AnatomicalSocketId.LeftHand => _leftArmMesh.GlobalPosition + (_leftArmMesh.GlobalTransform.Basis * new GVector3(0.0f, -0.35f, 0.0f)),
            AnatomicalSocketId.RightHand => _rightArmMesh.GlobalPosition + (_rightArmMesh.GlobalTransform.Basis * new GVector3(0.0f, -0.35f, 0.0f)),
            AnatomicalSocketId.LeftHip => _leftLegPivot.GlobalPosition,
            AnatomicalSocketId.RightHip => _rightLegPivot.GlobalPosition,
            AnatomicalSocketId.LeftKnee => _leftLegMesh.GlobalPosition,
            AnatomicalSocketId.RightKnee => _rightLegMesh.GlobalPosition,
            AnatomicalSocketId.LeftFoot => _leftLegMesh.GlobalPosition + (_leftLegMesh.GlobalTransform.Basis * new GVector3(0.0f, -0.325f, 0.05f)),
            AnatomicalSocketId.RightFoot => _rightLegMesh.GlobalPosition + (_rightLegMesh.GlobalTransform.Basis * new GVector3(0.0f, -0.325f, 0.05f)),
            _ => GlobalPosition + new GVector3(0.0f, 1.0f, 0.0f)
        };
    }

    /// <summary>
    /// Configures hand effector contact IK target for punches, grasps, or weapon strikes.
    /// </summary>
    public void SetHandContactIk(ProceduralIkEffectorType effector, GVector3 worldTargetPos, float weight = 1.0f)
    {
        if (effector == ProceduralIkEffectorType.LeftHand)
        {
            _hasLeftHandIk = true;
            _leftHandIkTarget = worldTargetPos;
            _leftHandIkWeight = Math.Clamp(weight, 0.0f, 1.0f);
        }
        else if (effector == ProceduralIkEffectorType.RightHand)
        {
            _hasRightHandIk = true;
            _rightHandIkTarget = worldTargetPos;
            _rightHandIkWeight = Math.Clamp(weight, 0.0f, 1.0f);
        }
    }

    /// <summary>
    /// Configures predatory / melee bite contact IK targeting defender socket.
    /// </summary>
    public void SetJawBiteContactIk(GVector3 worldTargetPos, float bitePhase = 0.5f, float weight = 1.0f)
    {
        _hasJawIk = true;
        _jawIkTarget = worldTargetPos;
        _jawBitePhase = Math.Clamp(bitePhase, 0.0f, 1.0f);
        _jawIkWeight = Math.Clamp(weight, 0.0f, 1.0f);
    }

    /// <summary>
    /// Clears active contact IK targets back to base procedural swings.
    /// </summary>
    public void ClearIkTargets()
    {
        _hasLeftHandIk = false;
        _hasRightHandIk = false;
        _hasJawIk = false;
    }

    /// <summary>
    /// Executes the dynamic dismemberment pipeline when DfWoundOutcome.SeveredLimb triggers in simulation.
    /// 1. Unparents/detaches the specific limb mesh from the articulated rig.
    /// 2. Applies the severed tissue cap shader to the amputation stump on the victim rig.
    /// 3. Returns the severed limb's global transform and bounding extents to spawn an independent swept AABB rigid body.
    /// </summary>
    public bool TrySeverLimb(
        byte partId,
        out GVector3 detachedGlobalPos,
        out GVector3 detachedExtents,
        out GColor limbColor)
    {
        detachedGlobalPos = GlobalPosition;
        detachedExtents = new GVector3(0.2f, 0.7f, 0.25f);
        limbColor = _skinMaterial.AlbedoColor;

        if (_amputatedParts.Contains(partId))
        {
            return false; // Already severed
        }

        Node3D? targetPivot = null;
        MeshInstance3D? targetMesh = null;
        GVector3 capOffset = GVector3.Zero;
        Vector2 capSize = new Vector2(0.20f, 0.25f);

        // Map part ID to corresponding rig joint
        // Standard mapping: 1 = Head, 2 = LeftArm, 3 = RightArm, 4 = LeftLeg, 5 = RightLeg
        switch (partId)
        {
            case 1: // Head
                targetPivot = _headPivot;
                targetMesh = _headMesh;
                detachedExtents = new GVector3(0.50f, 0.50f, 0.50f);
                capOffset = new GVector3(0.0f, 1.35f, 0.0f);
                capSize = new Vector2(0.35f, 0.35f);
                break;
            case 2: // Left Arm
                targetPivot = _leftArmPivot;
                targetMesh = _leftArmMesh;
                detachedExtents = new GVector3(0.20f, 0.70f, 0.25f);
                capOffset = new GVector3(-0.35f, 1.35f, 0.0f);
                break;
            case 3: // Right Arm
                targetPivot = _rightArmPivot;
                targetMesh = _rightArmMesh;
                detachedExtents = new GVector3(0.20f, 0.70f, 0.25f);
                capOffset = new GVector3(0.35f, 1.35f, 0.0f);
                break;
            case 4: // Left Leg
                targetPivot = _leftLegPivot;
                targetMesh = _leftLegMesh;
                detachedExtents = new GVector3(0.23f, 0.65f, 0.25f);
                capOffset = new GVector3(-0.135f, 0.65f, 0.0f);
                capSize = new Vector2(0.23f, 0.25f);
                limbColor = _clothingMaterial.AlbedoColor;
                break;
            case 5: // Right Leg
                targetPivot = _rightLegPivot;
                targetMesh = _rightLegMesh;
                detachedExtents = new GVector3(0.23f, 0.65f, 0.25f);
                capOffset = new GVector3(0.135f, 0.65f, 0.0f);
                capSize = new Vector2(0.23f, 0.25f);
                limbColor = _clothingMaterial.AlbedoColor;
                break;
            case 6: // Left Ear
                targetPivot = _headPivot;
                targetMesh = _leftEarMesh;
                detachedExtents = new GVector3(0.06f, 0.14f, 0.08f);
                capOffset = new GVector3(-0.26f, 1.37f, 0.0f);
                capSize = new Vector2(0.06f, 0.12f);
                limbColor = _skinMaterial.AlbedoColor;
                break;
            case 7: // Right Ear
                targetPivot = _headPivot;
                targetMesh = _rightEarMesh;
                detachedExtents = new GVector3(0.06f, 0.14f, 0.08f);
                capOffset = new GVector3(0.26f, 1.37f, 0.0f);
                capSize = new Vector2(0.06f, 0.12f);
                limbColor = _skinMaterial.AlbedoColor;
                break;
            default:
                return false;
        }

        if (targetMesh == null || targetPivot == null)
        {
            return false;
        }

        _amputatedParts.Add(partId);
        detachedGlobalPos = targetMesh.GlobalPosition;

        // Hide or detach living limb mesh from articulated rig
        targetMesh.Visible = false;

        // Apply severed tissue cap shader to the amputation stump on victim
        if (_severedCapShader != null)
        {
            var capMat = new ShaderMaterial { Shader = _severedCapShader };
            capMat.SetShaderParameter("u_skin_color", limbColor);
            capMat.SetShaderParameter("u_bleed_intensity", 2.2f); // Fresh traumatic arterial bleed

            var stumpCap = new MeshInstance3D
            {
                Name = $"AmputationStumpCap_{partId}",
                Mesh = new QuadMesh { Size = capSize, Orientation = PlaneMesh.OrientationEnum.Y },
                Position = capOffset,
                MaterialOverride = capMat
            };
            AddChild(stumpCap);
        }

        return true;
    }

    /// <summary>
    /// Updates compound rig spatial position, procedural limb swings, contact combat IK,
    /// and psychological mood/break visuals.
    /// </summary>
    public void UpdateFromRenderState(in PawnRenderState state)
    {
        // 1. Transform
        Position = new GVector3(state.Position.X, state.Position.Y, state.Position.Z);
        Rotation = new GVector3(state.RotationEuler.X, state.RotationEuler.Y, state.RotationEuler.Z);
        Scale = new GVector3(state.Scale.X, state.Scale.Y, state.Scale.Z);

        // 2. Procedural limb swings (articulated from hip and shoulder joints)
        if (_leftLegPivot != null && _rightLegPivot != null)
        {
            _leftLegPivot.Rotation = new GVector3(state.LegSwingAngleRad, 0.0f, 0.0f);
            _rightLegPivot.Rotation = new GVector3(-state.LegSwingAngleRad, 0.0f, 0.0f);
        }

        // 3. Left Arm: Procedural Swing or Contact Combat Two-Bone IK
        if (_leftArmPivot != null && !_amputatedParts.Contains(2))
        {
            if (_hasLeftHandIk && _leftHandIkWeight > 0.001f)
            {
                // Solve Two-Bone IK from shoulder to defender socket
                GVector3 shoulderPos = _leftArmPivot.GlobalPosition;
                GVector3 pole = -GlobalTransform.Basis.Z - (GlobalTransform.Basis.X * 0.5f); // Lateral/back pole
                if (ProceduralContactIkSolver.SolveTwoBoneIk(
                    shoulderPos,
                    _leftHandIkTarget,
                    upperLen: 0.35f,
                    lowerLen: 0.35f,
                    poleDir: pole,
                    out GVector3 elbowPos,
                    out GVector3 handPos))
                {
                    // Compute shoulder rotation towards elbow
                    GVector3 toElbow = (elbowPos - shoulderPos).Normalized();
                    GVector3 localDir = GlobalTransform.Basis.Inverse() * toElbow;
                    float pitch = MathF.Asin(Math.Clamp(-localDir.Y, -0.99f, 0.99f));
                    float yaw = MathF.Atan2(localDir.X, -localDir.Z);
                    GVector3 ikRot = new GVector3(pitch, yaw, 0.0f);

                    // Blend base swing with IK
                    GVector3 baseRot = new GVector3(state.ArmSwingAngleRad, 0.0f, 0.0f);
                    _leftArmPivot.Rotation = baseRot.Lerp(ikRot, _leftHandIkWeight);
                }
            }
            else
            {
                _leftArmPivot.Rotation = new GVector3(state.ArmSwingAngleRad, 0.0f, 0.0f);
            }
        }

        // 4. Right Arm: Procedural Swing or Contact Combat Two-Bone IK
        if (_rightArmPivot != null && !_amputatedParts.Contains(3))
        {
            if (_hasRightHandIk && _rightHandIkWeight > 0.001f)
            {
                GVector3 shoulderPos = _rightArmPivot.GlobalPosition;
                GVector3 pole = -GlobalTransform.Basis.Z + (GlobalTransform.Basis.X * 0.5f);
                if (ProceduralContactIkSolver.SolveTwoBoneIk(
                    shoulderPos,
                    _rightHandIkTarget,
                    upperLen: 0.35f,
                    lowerLen: 0.35f,
                    poleDir: pole,
                    out GVector3 elbowPos,
                    out GVector3 handPos))
                {
                    GVector3 toElbow = (elbowPos - shoulderPos).Normalized();
                    GVector3 localDir = GlobalTransform.Basis.Inverse() * toElbow;
                    float pitch = MathF.Asin(Math.Clamp(-localDir.Y, -0.99f, 0.99f));
                    float yaw = MathF.Atan2(localDir.X, -localDir.Z);
                    GVector3 ikRot = new GVector3(pitch, yaw, 0.0f);

                    GVector3 baseRot = new GVector3(-state.ArmSwingAngleRad, 0.0f, 0.0f);
                    _rightArmPivot.Rotation = baseRot.Lerp(ikRot, _rightHandIkWeight);
                }
            }
            else
            {
                _rightArmPivot.Rotation = new GVector3(-state.ArmSwingAngleRad, 0.0f, 0.0f);
            }
        }

        // 5. Head & Predatory Jaw Contact IK
        if (_headPivot != null && !_amputatedParts.Contains(1))
        {
            if (_hasJawIk && _jawIkWeight > 0.001f)
            {
                GVector3 headPos = _headPivot.GlobalPosition;
                GVector3 forward = -GlobalTransform.Basis.Z;

                ProceduralContactIkSolver.SolveJawBiteAim(
                    headPos,
                    forward,
                    _jawIkTarget,
                    _jawBitePhase,
                    maxJawGapeRad: Mathf.DegToRad(35.0f),
                    out GVector3 cranialRotEuler,
                    out float jawGapeAngle);

                _headPivot.Rotation = cranialRotEuler * _jawIkWeight;
            }
            else
            {
                _headPivot.Rotation = GVector3.Zero;
            }
        }

        // 6. Clothing tint from BaseColor
        if (_clothingMaterial != null)
        {
            _clothingMaterial.AlbedoColor = new GColor(state.BaseColor.X, state.BaseColor.Y, state.BaseColor.Z);
        }

        // 7. Psychological mood, stress, and mental break emotional rendering
        if (_headMaterial != null)
        {
            if (state.IsInMentalBreak)
            {
                _headMaterial.AlbedoColor = new GColor(0.95f, 0.2f, 0.2f);
                _headMaterial.EmissionEnabled = true;
                _headMaterial.Emission = new GColor(1.0f, 0.15f, 0.15f);
                _headMaterial.EmissionEnergyMultiplier = 3.0f;
            }
            else if (state.StressLevel > 0.65f)
            {
                _headMaterial.AlbedoColor = new GColor(0.95f, 0.6f, 0.2f);
                _headMaterial.EmissionEnabled = true;
                _headMaterial.Emission = new GColor(1.0f, 0.5f, 0.1f);
                _headMaterial.EmissionEnergyMultiplier = 1.0f;
            }
            else
            {
                _headMaterial.AlbedoColor = new GColor(0.92f, 0.76f, 0.62f);
                _headMaterial.EmissionEnabled = false;
            }
        }
    }
}
