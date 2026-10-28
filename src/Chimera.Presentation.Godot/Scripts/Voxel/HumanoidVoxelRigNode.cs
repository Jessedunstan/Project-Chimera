using System;
using Godot;
using Chimera.Core.Presentation;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// 3D Compound Voxel Rig for humanoid pawns adhering to the Minecraft / Blockbench box model.
/// Composed of discrete box meshes for Head, Torso, LeftArm, RightArm, LeftLeg, and RightLeg.
/// Procedurally articulates limbs from shoulder and hip pivots based on simulation leg/arm swing angles.
/// Dynamically updates facial/body color and emission based on pawn mood, stress, and mental breaks.
/// </summary>
public partial class HumanoidVoxelRigNode : Node3D
{
    private MeshInstance3D _torsoMesh = null!;
    private Node3D _headPivot = null!;
    private MeshInstance3D _headMesh = null!;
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
    }

    /// <summary>
    /// Updates compound rig spatial position, procedural limb swings, and psychological mood/break visuals.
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

        if (_leftArmPivot != null && _rightArmPivot != null)
        {
            _leftArmPivot.Rotation = new GVector3(state.ArmSwingAngleRad, 0.0f, 0.0f);
            _rightArmPivot.Rotation = new GVector3(-state.ArmSwingAngleRad, 0.0f, 0.0f);
        }

        // 3. Clothing tint from BaseColor
        if (_clothingMaterial != null)
        {
            _clothingMaterial.AlbedoColor = new GColor(state.BaseColor.X, state.BaseColor.Y, state.BaseColor.Z);
        }

        // 4. Psychological mood, stress, and mental break emotional rendering
        if (_headMaterial != null)
        {
            if (state.IsInMentalBreak)
            {
                // Mental break: pulsing crimson/warning aura
                _headMaterial.AlbedoColor = new GColor(0.95f, 0.2f, 0.2f);
                _headMaterial.EmissionEnabled = true;
                _headMaterial.Emission = new GColor(1.0f, 0.15f, 0.15f);
                _headMaterial.EmissionEnergyMultiplier = 3.0f;
            }
            else if (state.StressLevel > 0.65f)
            {
                // Severe stress: agitated amber warning
                _headMaterial.AlbedoColor = new GColor(0.95f, 0.6f, 0.2f);
                _headMaterial.EmissionEnabled = true;
                _headMaterial.Emission = new GColor(1.0f, 0.5f, 0.1f);
                _headMaterial.EmissionEnergyMultiplier = 1.0f;
            }
            else
            {
                // Calm / content mood: natural skin tone, no warning emission
                _headMaterial.AlbedoColor = new GColor(0.92f, 0.76f, 0.62f);
                _headMaterial.EmissionEnabled = false;
            }
        }
    }
}
