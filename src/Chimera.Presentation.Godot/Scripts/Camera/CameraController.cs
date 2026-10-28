using System;
using Godot;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using SVector3 = System.Numerics.Vector3;
using SVector2 = System.Numerics.Vector2;

namespace Chimera.Presentation.Godot.Camera;

public enum CameraMode
{
    CommanderOrbit,
    HeroThirdPerson,
    HeroFirstPerson
}

/// <summary>
/// Dual-mode camera controller supporting:
/// 1. Dwarf Fortress Commander Orbit / RTS Mode (WASD planar pan, Q/E elevation, mouse wheel zoom, orbit drag).
/// 2. 1st / 3rd Person Hero Mode (Tab toggle, mouse look, WASD avatar walk, Space jump).
/// </summary>
public partial class CameraController : Node3D
{
    [Export] public CameraMode Mode { get; set; } = CameraMode.CommanderOrbit;

    // --- Commander Orbit Parameters ---
    [Export] public float PanSpeed { get; set; } = 25.0f;
    [Export] public float ElevationSpeed { get; set; } = 15.0f;
    [Export] public float ZoomSpeed { get; set; } = 4.0f;
    [Export] public float MinZoom { get; set; } = 5.0f;
    [Export] public float MaxZoom { get; set; } = 160.0f;
    [Export] public float OrbitSensitivity { get; set; } = 0.005f;

    // --- Hero Controller Parameters ---
    [Export] public float HeroMoveSpeed { get; set; } = 7.0f;
    [Export] public float HeroJumpVelocity { get; set; } = 6.5f;
    [Export] public float MouseSensitivity { get; set; } = 0.003f;

    // Child components
    public Camera3D Camera { get; private set; } = null!;
    public CharacterBody3D HeroAvatar { get; private set; } = null!;
    public IVoxelVolume? VoxelWorld { get; set; }

    public KinematicBodyState KinematicBody => _kinematicBody;
    public bool IsGrounded => _kinematicBody.IsGrounded;
    public Vector3 HeroPosition => HeroAvatar.GlobalPosition;
    public Vector3 HeroVelocity => new(_kinematicBody.Velocity.X, _kinematicBody.Velocity.Y, _kinematicBody.Velocity.Z);

    private MeshInstance3D _avatarMesh = null!;
    private KinematicBodyState _kinematicBody;
    private bool _hasInitializedKinematicBody;

    private Vector3 _commanderTarget = new(8.0f, 65.0f, 8.0f);
    private float _orbitYaw = Mathf.DegToRad(45.0f);
    private float _orbitPitch = Mathf.DegToRad(-50.0f);
    private float _orbitDistance = 45.0f;

    private float _heroYaw;
    private float _heroPitch;
    private Vector3 _heroVelocity;
    private const float Gravity = 18.0f;

    private bool _isMiddleMouseDown;
    private bool _isRightMouseDown;

    public override void _Ready()
    {
        Camera = new Camera3D();
        AddChild(Camera);

        // Build Hero Avatar CharacterBody3D
        HeroAvatar = new CharacterBody3D();
        HeroAvatar.Name = "HeroAvatar";
        HeroAvatar.Position = new Vector3(8.0f, 70.0f, 8.0f);

        // Visual representation of hero
        _avatarMesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.8f, 1.8f, 0.8f) }
        };
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.15f, 0.7f, 0.9f) // Bright hero cyan
        };
        _avatarMesh.MaterialOverride = mat;
        _avatarMesh.Position = new Vector3(0.0f, 0.9f, 0.0f);
        HeroAvatar.AddChild(_avatarMesh);

        var colShape = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(0.8f, 1.8f, 0.8f) },
            Position = new Vector3(0.0f, 0.9f, 0.0f)
        };
        HeroAvatar.AddChild(colShape);

        AddChild(HeroAvatar);

        UpdateCameraTransform();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // Toggle camera modes with Tab or H key
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.Tab || keyEvent.Keycode == Key.H)
            {
                CycleMode();
                return;
            }
            if (keyEvent.Keycode == Key.Escape)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
                return;
            }
        }

        if (Mode == CameraMode.CommanderOrbit)
        {
            HandleCommanderInput(@event);
        }
        else
        {
            HandleHeroInput(@event);
        }
    }

    private void CycleMode()
    {
        Mode = Mode switch
        {
            CameraMode.CommanderOrbit => CameraMode.HeroThirdPerson,
            CameraMode.HeroThirdPerson => CameraMode.HeroFirstPerson,
            CameraMode.HeroFirstPerson => CameraMode.CommanderOrbit,
            _ => CameraMode.CommanderOrbit
        };

        if (Mode == CameraMode.CommanderOrbit)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _commanderTarget = HeroAvatar.Position;
        }
        else
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }

        if (_avatarMesh != null)
        {
            _avatarMesh.Visible = Mode != CameraMode.HeroFirstPerson;
        }

        GD.Print($"Camera Mode switched to: {Mode}");
    }

    private void HandleCommanderInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Middle)
            {
                _isMiddleMouseDown = mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.Right)
            {
                _isRightMouseDown = mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                _orbitDistance = Mathf.Clamp(_orbitDistance - ZoomSpeed, MinZoom, MaxZoom);
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                _orbitDistance = Mathf.Clamp(_orbitDistance + ZoomSpeed, MinZoom, MaxZoom);
            }
        }
        else if (@event is InputEventMouseMotion mm && (_isMiddleMouseDown || _isRightMouseDown))
        {
            _orbitYaw -= mm.Relative.X * OrbitSensitivity;
            _orbitPitch = Mathf.Clamp(_orbitPitch - (mm.Relative.Y * OrbitSensitivity), Mathf.DegToRad(-85.0f), Mathf.DegToRad(-10.0f));
        }
    }

    private void HandleHeroInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _heroYaw -= mm.Relative.X * MouseSensitivity;
            _heroPitch = Mathf.Clamp(_heroPitch - (mm.Relative.Y * MouseSensitivity), Mathf.DegToRad(-89.0f), Mathf.DegToRad(89.0f));
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (Mode == CameraMode.CommanderOrbit)
        {
            ProcessCommanderMovement(dt);

            // Step hero with idle input so it falls to ground with discrete gravity
            if (VoxelWorld != null)
            {
                if (!_hasInitializedKinematicBody)
                {
                    _kinematicBody = new KinematicBodyState(
                        feetPosition: new SVector3(HeroAvatar.GlobalPosition.X, HeroAvatar.GlobalPosition.Y, HeroAvatar.GlobalPosition.Z),
                        halfExtents: new SVector3(0.35f, 0.9f, 0.35f)
                    );
                    _hasInitializedKinematicBody = true;
                }

                var idleInput = new KinematicInput(
                    moveDirection: SVector2.Zero,
                    jump: false,
                    moveSpeed: HeroMoveSpeed,
                    jumpVelocity: HeroJumpVelocity,
                    gravity: 28.0f
                );

                AabbVoxelCollider.Step(VoxelWorld, ref _kinematicBody, in idleInput);

                HeroAvatar.GlobalPosition = new Vector3(
                    _kinematicBody.Position.X,
                    _kinematicBody.Position.Y,
                    _kinematicBody.Position.Z
                );
            }
        }
        else
        {
            ProcessHeroMovement(dt);
        }

        UpdateCameraTransform();
    }

    private void ProcessCommanderMovement(float dt)
    {
        Vector3 forward = new Vector3(-Mathf.Sin(_orbitYaw), 0f, -Mathf.Cos(_orbitYaw)).Normalized();
        Vector3 right = new Vector3(Mathf.Cos(_orbitYaw), 0f, -Mathf.Sin(_orbitYaw)).Normalized();

        Vector3 move = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) move += forward;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) move -= forward;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) move += right;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) move -= right;
        if (Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Pageup)) move += Vector3.Up;
        if (Input.IsKeyPressed(Key.Q) || Input.IsKeyPressed(Key.Pagedown)) move -= Vector3.Up;

        if (move != Vector3.Zero)
        {
            _commanderTarget += move.Normalized() * PanSpeed * dt;
        }
    }

    public void SetHeroPosition(Vector3 position)
    {
        HeroAvatar.GlobalPosition = position;
        _commanderTarget = position;
        _kinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(position.X, position.Y, position.Z),
            halfExtents: new SVector3(0.35f, 0.9f, 0.35f)
        );
        _hasInitializedKinematicBody = true;
    }

    private void ProcessHeroMovement(float dt)
    {
        // 1. Swept AABB discrete kinematics over pure C# VoxelWorld
        if (VoxelWorld != null)
        {
            Vector3 forward = new Vector3(-Mathf.Sin(_heroYaw), 0f, -Mathf.Cos(_heroYaw)).Normalized();
            Vector3 right = new Vector3(Mathf.Cos(_heroYaw), 0f, -Mathf.Sin(_heroYaw)).Normalized();

            Vector3 inputDir = Vector3.Zero;
            if (Input.IsKeyPressed(Key.W)) inputDir += forward;
            if (Input.IsKeyPressed(Key.S)) inputDir -= forward;
            if (Input.IsKeyPressed(Key.D)) inputDir += right;
            if (Input.IsKeyPressed(Key.A)) inputDir -= right;

            SVector2 moveDir = SVector2.Zero;
            if (inputDir != Vector3.Zero)
            {
                inputDir = inputDir.Normalized();
                moveDir = new SVector2(inputDir.X, inputDir.Z);
            }

            bool jump = Input.IsKeyPressed(Key.Space);

            if (!_hasInitializedKinematicBody)
            {
                _kinematicBody = new KinematicBodyState(
                    feetPosition: new SVector3(HeroAvatar.GlobalPosition.X, HeroAvatar.GlobalPosition.Y, HeroAvatar.GlobalPosition.Z),
                    halfExtents: new SVector3(0.35f, 0.9f, 0.35f)
                );
                _hasInitializedKinematicBody = true;
            }

            var input = new KinematicInput(
                moveDirection: moveDir,
                jump: jump,
                moveSpeed: HeroMoveSpeed,
                jumpVelocity: HeroJumpVelocity,
                gravity: 28.0f
            );

            AabbVoxelCollider.Step(VoxelWorld, ref _kinematicBody, in input);

            HeroAvatar.GlobalPosition = new Vector3(
                _kinematicBody.Position.X,
                _kinematicBody.Position.Y,
                _kinematicBody.Position.Z
            );
            return;
        }

        // 2. Fallback basic controller if VoxelWorld is unassigned
        if (!HeroAvatar.IsOnFloor())
        {
            _heroVelocity.Y -= Gravity * dt;
        }
        else
        {
            if (Input.IsKeyPressed(Key.Space))
            {
                _heroVelocity.Y = HeroJumpVelocity;
            }
            else
            {
                _heroVelocity.Y = 0f;
            }
        }

        Vector3 fwd = new Vector3(-Mathf.Sin(_heroYaw), 0f, -Mathf.Cos(_heroYaw)).Normalized();
        Vector3 rgt = new Vector3(Mathf.Cos(_heroYaw), 0f, -Mathf.Sin(_heroYaw)).Normalized();

        Vector3 fallbackDir = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W)) fallbackDir += fwd;
        if (Input.IsKeyPressed(Key.S)) fallbackDir -= fwd;
        if (Input.IsKeyPressed(Key.D)) fallbackDir += rgt;
        if (Input.IsKeyPressed(Key.A)) fallbackDir -= rgt;

        if (fallbackDir != Vector3.Zero)
        {
            fallbackDir = fallbackDir.Normalized() * HeroMoveSpeed;
            _heroVelocity.X = fallbackDir.X;
            _heroVelocity.Z = fallbackDir.Z;
        }
        else
        {
            _heroVelocity.X = Mathf.MoveToward(_heroVelocity.X, 0f, HeroMoveSpeed * dt * 4f);
            _heroVelocity.Z = Mathf.MoveToward(_heroVelocity.Z, 0f, HeroMoveSpeed * dt * 4f);
        }

        HeroAvatar.Velocity = _heroVelocity;
        HeroAvatar.MoveAndSlide();
        _heroVelocity = HeroAvatar.Velocity;
    }

    private void UpdateCameraTransform()
    {
        if (Mode == CameraMode.CommanderOrbit)
        {
            // Position camera on sphere around _commanderTarget
            float cosPitch = Mathf.Cos(_orbitPitch);
            float sinPitch = Mathf.Sin(_orbitPitch);
            float cosYaw = Mathf.Cos(_orbitYaw);
            float sinYaw = Mathf.Sin(_orbitYaw);

            Vector3 offset = new Vector3(
                _orbitDistance * cosPitch * sinYaw,
                -_orbitDistance * sinPitch,
                _orbitDistance * cosPitch * cosYaw
            );

            Camera.GlobalPosition = _commanderTarget + offset;
            Camera.LookAt(_commanderTarget, Vector3.Up);
        }
        else if (Mode == CameraMode.HeroFirstPerson)
        {
            // First Person: Camera placed at avatar eye height
            Vector3 eyePos = HeroAvatar.GlobalPosition + new Vector3(0f, 1.7f, 0f);
            Camera.GlobalPosition = eyePos;

            Camera.Rotation = new Vector3(_heroPitch, _heroYaw, 0f);
        }
        else if (Mode == CameraMode.HeroThirdPerson)
        {
            // Third Person: Camera behind avatar looking over shoulder
            Vector3 target = HeroAvatar.GlobalPosition + new Vector3(0f, 1.5f, 0f);
            float dist = 4.5f;

            float cosPitch = Mathf.Cos(_heroPitch);
            float sinPitch = Mathf.Sin(_heroPitch);
            float cosYaw = Mathf.Cos(_heroYaw);
            float sinYaw = Mathf.Sin(_heroYaw);

            Vector3 offset = new Vector3(
                dist * cosPitch * sinYaw,
                dist * sinPitch,
                dist * cosPitch * cosYaw
            );

            Camera.GlobalPosition = target + offset;
            Camera.LookAt(target, Vector3.Up);
        }
    }
}
